"""Model backends.

HFModel loads a Hugging Face model locally with transformers and measures, for every call:
prompt tokens, new tokens, time to first token (TTFT), total time and tokens per second.
MockModel answers instantly; it is used by the tests and to check the pipeline without a GPU.
"""
from __future__ import annotations

import hashlib
import threading
import time


class GenResult(dict):
    """text, prompt_tokens, new_tokens, ttft_s, total_s, tok_per_s"""


class MockModel:
    name = "mock"
    hf_id = "mock"
    max_context = 32768

    def __init__(self, reply=None):
        self.reply = reply

    def generate(self, messages, seed=0, images=None, **gen):
        last = messages[-1]["content"] if isinstance(messages[-1]["content"], str) else str(messages[-1]["content"])
        if self.reply:
            text = self.reply(messages) if callable(self.reply) else self.reply
        else:
            h = int(hashlib.md5(f"{seed}{last}".encode()).hexdigest(), 16) % 1000
            text = '{"line": "Mock line %d, call 118 if it gets worse.", "emotion": "calm"}' % h if "JSON" in last \
                else f"Mock line {h}, call 118 if it gets worse."
        return GenResult(text=text, prompt_tokens=len(str(messages)) // 4, new_tokens=len(text) // 4,
                         ttft_s=0.0, total_s=0.0, tok_per_s=0.0)

    def count_tokens(self, text):
        return len(text) // 4

    def generate_batch(self, batch, seed=0, n=1, **gen):
        return [[self.generate(m, seed=seed + j, **gen) for j in range(n)] for m in batch]

    def stats(self):
        return {"load_s": 0, "peak_vram_gb": 0, "params_b": 0, "disk_gb": 0}

    def unload(self):
        pass


class HFModel:
    def __init__(self, key: str, cfg: dict, generation: dict):
        import torch
        from transformers import AutoTokenizer

        self.name, self.cfg, self.generation = key, cfg, dict(generation)
        self.hf_id = cfg["hf_id"]
        self.max_context = cfg.get("context", 8192)
        self.torch = torch
        t0 = time.time()
        dtype = getattr(torch, cfg.get("dtype", "float16")) if torch.cuda.is_available() else torch.float32
        kw = dict(dtype=dtype, device_map="auto")
        if cfg.get("attn"):
            kw["attn_implementation"] = cfg["attn"]
        if cfg.get("quantize") == "4bit":
            from transformers import BitsAndBytesConfig
            kw["quantization_config"] = BitsAndBytesConfig(load_in_4bit=True, bnb_4bit_compute_dtype=torch.float16,
                                                           bnb_4bit_quant_type="nf4")
        if torch.cuda.is_available():
            torch.cuda.reset_peak_memory_stats()
        self.processor = None
        if cfg.get("multimodal_class"):
            from transformers import AutoProcessor, AutoModelForImageTextToText
            self.processor = AutoProcessor.from_pretrained(self.hf_id)
            self.tok = self.processor.tokenizer
            self.model = self._load(AutoModelForImageTextToText, kw)
        else:
            from transformers import AutoModelForCausalLM
            self.tok = AutoTokenizer.from_pretrained(self.hf_id)
            self.model = self._load(AutoModelForCausalLM, kw)
        self.model.eval()
        self.load_s = time.time() - t0

    def _load(self, cls, kw):
        try:
            return cls.from_pretrained(self.hf_id, **kw)
        except TypeError:                       # older transformers call it torch_dtype
            kw["torch_dtype"] = kw.pop("dtype")
            return self._load(cls, kw)
        except ValueError as e:                 # a sub-model (e.g. an audio tower) lacks this attention kernel
            if "attention implementation" in str(e) and kw.get("attn_implementation") != "eager":
                print(f"  {self.name}: attention '{kw.get('attn_implementation')}' not supported, using 'eager'")
                kw["attn_implementation"] = "eager"
                self.cfg = {**self.cfg, "attn": "eager"}
                return self._load(cls, kw)
            raise

    def count_tokens(self, text):
        return len(self.tok(text, add_special_tokens=False)["input_ids"])

    def _inputs(self, messages, images=None):
        if self.processor is not None:
            msgs = []
            for m in messages:
                content = m["content"]
                if isinstance(content, str):
                    content = [{"type": "text", "text": content}]
                msgs.append({"role": m["role"], "content": content})
            if images:
                for im in images:
                    msgs[-1]["content"].insert(0, {"type": "image", "image": im})
            return self.processor.apply_chat_template(msgs, add_generation_prompt=True, tokenize=True,
                                                      return_dict=True, return_tensors="pt").to(self.model.device)
        if images:
            raise ValueError(f"{self.name} has no image input")
        try:
            ids = self.tok.apply_chat_template(messages, add_generation_prompt=True, return_tensors="pt", return_dict=True)
        except Exception:                        # template without a system role: merge it into the first user turn
            sys = "\n\n".join(m["content"] for m in messages if m["role"] == "system")
            rest = [dict(m) for m in messages if m["role"] != "system"]
            rest[0]["content"] = f"{sys}\n\n{rest[0]['content']}"
            ids = self.tok.apply_chat_template(rest, add_generation_prompt=True, return_tensors="pt", return_dict=True)
        return ids.to(self.model.device)

    def _prompt_text(self, messages):
        """The chat-formatted prompt as a string (for batched calls)."""
        if self.processor is not None:
            msgs = [{"role": m["role"], "content": [{"type": "text", "text": m["content"]}]} for m in messages]
            return self.processor.apply_chat_template(msgs, add_generation_prompt=True, tokenize=False)
        try:
            return self.tok.apply_chat_template(messages, add_generation_prompt=True, tokenize=False)
        except Exception:                        # template without a system role
            sys = "\n\n".join(m["content"] for m in messages if m["role"] == "system")
            rest = [dict(m) for m in messages if m["role"] != "system"]
            rest[0]["content"] = f"{sys}\n\n{rest[0]['content']}"
            return self.tok.apply_chat_template(rest, add_generation_prompt=True, tokenize=False)

    def _gen_kwargs(self, overrides):
        gen = {**self.generation, **overrides}
        gen.pop("batch_size", None)
        if not gen.get("do_sample", True):
            for k in ("temperature", "top_p", "top_k"):
                gen.pop(k, None)
        return gen

    def generate_batch(self, batch, seed=0, n=1, **overrides):
        """Generate for several prompts at once (left padding). Returns one list of n results per prompt.
        Times are per batch: total_s is the batch time shared out, tok_per_s the batch throughput."""
        from transformers import set_seed
        set_seed(seed)
        tok = self.tok
        if tok.pad_token_id is None:
            tok.pad_token = tok.eos_token
        side, tok.padding_side = tok.padding_side, "left"
        enc = tok([self._prompt_text(m) for m in batch], return_tensors="pt", padding=True,
                  add_special_tokens=False).to(self.model.device)
        tok.padding_side = side
        gen = self._gen_kwargs(overrides)
        if n > 1:
            gen["num_return_sequences"] = n
        t0 = time.time()
        with self.torch.inference_mode():
            out = self.model.generate(**enc, **gen, pad_token_id=tok.pad_token_id)
        total = time.time() - t0
        new = out[:, enc["input_ids"].shape[1]:]
        texts = tok.batch_decode(new, skip_special_tokens=True)
        stop = {tok.pad_token_id, tok.eos_token_id}
        counts = [int(sum(1 for t in row.tolist() if t not in stop)) for row in new]
        rate = round(sum(counts) / max(total, 1e-6), 2)
        per = round(total / max(len(texts), 1), 4)
        prompt_len = enc["attention_mask"].sum(dim=1).tolist()
        return [[GenResult(text=texts[i * n + j], prompt_tokens=int(prompt_len[i]), new_tokens=counts[i * n + j],
                           ttft_s=None, total_s=per, tok_per_s=rate) for j in range(n)] for i in range(len(batch))]

    def generate(self, messages, seed=0, images=None, **overrides):
        from transformers import TextIteratorStreamer, set_seed
        set_seed(seed)
        inputs = self._inputs(messages, images)
        n_prompt = int(inputs["input_ids"].shape[-1])
        gen = self._gen_kwargs(overrides)
        tok = self.processor.tokenizer if self.processor is not None else self.tok
        streamer = TextIteratorStreamer(tok, skip_prompt=True, skip_special_tokens=True)
        pad = tok.pad_token_id if tok.pad_token_id is not None else tok.eos_token_id
        th = threading.Thread(target=self.model.generate,
                              kwargs=dict(**inputs, **gen, streamer=streamer, pad_token_id=pad))
        t0 = time.time()
        th.start()
        first, chunks = None, []
        for piece in streamer:
            if first is None and piece:
                first = time.time()
            chunks.append(piece)
        th.join()
        total = time.time() - t0
        text = "".join(chunks)
        n_new = self.count_tokens(text)
        ttft = (first - t0) if first else total
        rate = n_new / max(total - ttft, 1e-6) if n_new > 1 else 0.0
        return GenResult(text=text, prompt_tokens=n_prompt, new_tokens=n_new, ttft_s=round(ttft, 4),
                         total_s=round(total, 4), tok_per_s=round(rate, 2))

    def stats(self):
        t = self.torch
        params = sum(p.numel() for p in self.model.parameters()) / 1e9
        vram = t.cuda.max_memory_allocated() / 1e9 if t.cuda.is_available() else 0.0
        return {"load_s": round(self.load_s, 1), "peak_vram_gb": round(vram, 2), "params_b": round(params, 2),
                "gpu": t.cuda.get_device_name(0) if t.cuda.is_available() else "cpu"}

    def unload(self):
        import gc
        del self.model
        gc.collect()
        if self.torch.cuda.is_available():
            self.torch.cuda.empty_cache()


def _is_oom(e):
    return "out of memory" in str(e).lower() or type(e).__name__ == "OutOfMemoryError"


def generate_many(model, msgs_list, seed=0, n=1, batch_size=None, **gen):
    """Run many independent prompts in batches. Halves the batch on out-of-memory; falls back to one prompt at a
    time if a model does not support batching. Returns one list of n results per prompt, in input order."""
    use_batch = hasattr(model, "generate_batch") and not getattr(model, "no_batch", False)
    bs = (batch_size or getattr(model, "generation", {}).get("batch_size", 16)) if use_batch else 1
    out, i = [], 0
    while i < len(msgs_list):
        chunk = msgs_list[i:i + bs]
        try:
            if use_batch:
                res = model.generate_batch(chunk, seed=seed + i, n=n, **gen)
            else:
                res = [[model.generate(chunk[0], seed=seed + i + j, **gen) for j in range(n)]]
        except Exception as e:
            if _is_oom(e) and bs > 1:
                bs = max(1, bs // 2)
                _free(model)
                print(f"    out of memory: batch size -> {bs}")
                continue
            if use_batch and not _is_oom(e):
                print(f"    batching failed ({type(e).__name__}: {str(e)[:80]}); continuing one prompt at a time")
                model.no_batch, use_batch, bs = True, False, 1
                continue
            raise
        out.extend(res)
        i += len(chunk)
    return out


def _free(model):
    try:
        import gc
        gc.collect()
        model.torch.cuda.empty_cache()
    except Exception:
        pass


def load(key: str, mock: bool = False):
    from .config import models_config
    if mock:
        m = MockModel()
        m.name = key
        return m
    cfg = models_config()
    if key == "judge":
        return HFModel("judge", cfg["judge"], {**cfg["generation"], "do_sample": False, "max_new_tokens": 120})
    return HFModel(key, cfg["models"][key], cfg["generation"])
