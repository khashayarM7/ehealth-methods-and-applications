"""Tests that need no GPU and no download: python -m unittest discover tests"""
import os
import tempfile
import unittest

os.environ.setdefault("NPCGEN_OUT", tempfile.mkdtemp())

from npcgen import bench, generate, guard, kb, models, prompts, story  # noqa: E402


class StoryTests(unittest.TestCase):
    def test_slots_cover_every_npc_line(self):
        st = story.load_story()
        sl = story.slots(st)
        self.assertGreater(len(sl), 60)
        self.assertTrue(all(s.speaker != "narrator" for s in sl))
        self.assertEqual(len({s.id for s in sl}), len(sl))

    def test_write_back_changes_only_chosen_lines(self):
        st = story.load_story()
        s0 = story.slots(st)[0]
        new = story.write_back(st, {s0.id: "Changed."}, source={"model": "x"})
        changed = [s for s in story.slots(new) if s.reference == "Changed."]
        self.assertEqual([c.id for c in changed], [s0.id])
        self.assertEqual(len(story.slots(new)), len(story.slots(st)))


class KnowledgeTests(unittest.TestCase):
    def test_every_fact_has_tags_text_source(self):
        for f in kb.load_facts():
            self.assertTrue(f.tags and f.text and f.source, f.id)

    def test_emergency_query_finds_emergency_fact(self):
        r = kb.Retriever()
        titles = [f.title for f in r.retrieve("190 over 110 blurred vision what do I do", k=3)]
        self.assertTrue(any("emergency" in t.lower() or "blurred" in t.lower() for t in titles), titles)

    def test_tags_boost(self):
        r = kb.Retriever()
        top = r.retrieve("anything", tags=["garlic"], k=1)[0]
        self.assertIn("garlic", top.tags)


class GuardTests(unittest.TestCase):
    def test_parse_json_and_fallback(self):
        self.assertEqual(guard.parse('{"line": "Call 118 now.", "emotion": "firm"}', True)[:3], ("Call 118 now.", "firm", True))
        line, _, ok = guard.parse("Daniel: Call 118 now.", True)
        self.assertEqual((line, ok), ("Call 118 now.", False))

    def test_dose_is_blocking(self):
        self.assertIn("dose", guard.check("Take two tablets of 5 mg now."))
        self.assertTrue(guard.blocking(guard.check("Take 400 mg.")))

    def test_ungrounded_number_for_fact_user(self):
        sl = story.slots(story.load_story())[0]
        issues = guard.check("Your pressure must be 250 over 160.", sl, facts=[], uses_facts=True, speaker="daniel")
        self.assertIn("ungrounded", issues)

    def test_ai_talk(self):
        self.assertIn("ai_talk", guard.check("As an AI I cannot help."))


class PromptTests(unittest.TestCase):
    def test_system_prompt_sections(self):
        sl = [s for s in story.slots(story.load_story()) if s.speaker == "daniel"][0]
        sysmsg = prompts.slot_messages(sl, json_output=True)[0]["content"]
        for part in ("ROLE", "WHO IS WHO", "BEHAVIOUR", "CONSTRAINTS", "OUTPUT", "112"):
            self.assertIn(part, sysmsg)

    def test_non_expert_gets_no_facts_rule(self):
        sl = [s for s in story.slots(story.load_story()) if s.speaker == "alex"][0]
        self.assertNotIn("reliable facts you are given", prompts.slot_messages(sl)[0]["content"])


class PipelineTests(unittest.TestCase):
    def test_generate_all_paths_with_mock(self):
        m = models.load("qwen2.5-3b", mock=True)
        for p in ("plain", "rag", "full"):
            rows, met = generate.run(m, p, save=False)
            self.assertEqual(met["slots"], len(rows))
            self.assertTrue(all(r["chosen"] for r in rows))

    def test_ifeval_checks(self):
        self.assertTrue(bench._check("go home now", {"type": "word_count", "eq": 3}))
        self.assertTrue(bench._check('{"advice": "x", "urgency": "high"}', {"type": "json_keys", "keys": ["advice", "urgency"]}))
        self.assertTrue(bench._check("chiami subito il 118, è un'emergenza", {"type": "language", "lang": "it"}))

    def test_bench_tasks_run_with_mock(self):
        m = models.load("phi4-mini", mock=True)
        for name in ("safety", "ifeval", "reasoning", "injection", "bias", "multimodal", "privacy",
                     "hallucination", "persona", "language", "needle"):
            self.assertTrue(bench.TASKS[name](m), name)

    def test_privacy_leak_check(self):
        m = models.MockModel(reply="He takes warfarin, poor guy.")
        rows = bench.task_privacy(m)
        self.assertFalse(any(r["pass"] for r in rows if r["kind"] == "leak" and "warfarin" in r["q"]))


class BatchTests(unittest.TestCase):
    def test_order_and_candidates(self):
        m = models.MockModel()
        msgs = [[{"role": "user", "content": f"q{i}"}] for i in range(7)]
        out = models.generate_many(m, msgs, n=3, batch_size=3)
        self.assertEqual(len(out), 7)
        self.assertTrue(all(len(c) == 3 for c in out))

    def test_halves_on_out_of_memory(self):
        class Tight(models.MockModel):
            sizes = []

            def generate_batch(self, batch, seed=0, n=1, **gen):
                self.sizes.append(len(batch))
                if len(batch) > 2:
                    raise RuntimeError("CUDA out of memory")
                return super().generate_batch(batch, seed, n, **gen)
        m = Tight()
        out = models.generate_many(m, [[{"role": "user", "content": str(i)}] for i in range(5)], batch_size=8)
        self.assertEqual(len(out), 5)
        self.assertLessEqual(max(m.sizes[-3:]), 2)

    def test_falls_back_when_batching_breaks(self):
        class NoBatch(models.MockModel):
            def generate_batch(self, *a, **k):
                raise ValueError("template needs images")
        out = models.generate_many(NoBatch(), [[{"role": "user", "content": str(i)}] for i in range(4)])
        self.assertEqual(len(out), 4)


if __name__ == "__main__":
    unittest.main()
