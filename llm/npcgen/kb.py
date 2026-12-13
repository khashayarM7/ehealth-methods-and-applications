"""Knowledge base and retrieval (RAG).

Facts live in data/knowledge/*.md, one fact per section:

    ## Title
    tags: tag_a, tag_b
    Two to four plain sentences.
    Source: Organisation, page - https://...

Retrieval methods
- bm25:       keyword ranking (Okapi BM25, own implementation, no download)
- bm25x:      bm25 + query expansion (everyday words -> medical wording)
- embeddings: cosine similarity of sentence embeddings (needs sentence-transformers)
- hybrid:     bm25x and embeddings merged with reciprocal rank fusion (RRF)
"""
from __future__ import annotations

import math
import re
from dataclasses import dataclass, field
from pathlib import Path

from .config import DATA

TOKEN = re.compile(r"[a-z0-9']+")
STOP = set("""a an the and or but to of in on at for with is are was were be been it its this that these those
he she they him her them his their you your i me my we our us so as by from not no do does did have has had
will would can could should about into than then there here what who how why when which if just very""".split())

# Everyday words -> words used in the facts. Written from the scenes of the game, before the
# held-out test queries (data/eval/rag_heldout.json) were written.
SYNONYMS = {
    "pills": ["medicine", "medicines", "tablets"],
    "pill": ["medicine", "tablet"],
    "tablets": ["medicine"],
    "pressure": ["blood", "hypertensive"],
    "bp": ["blood", "pressure"],
    "headache": ["headaches", "symptoms"],
    "blurry": ["blurred", "vision"],
    "blurred": ["vision"],
    "eyes": ["vision"],
    "ambulance": ["emergency", "112", "118"],
    "call": ["number", "emergency"],
    "doctor": ["medical", "gp"],
    "night": ["non-urgent", "116117"],
    "painkiller": ["ibuprofen", "paracetamol"],
    "painkillers": ["ibuprofen", "paracetamol"],
    "gummies": ["supplement", "supplements", "stimulants"],
    "energy": ["caffeine", "stimulants"],
    "coffee": ["caffeine"],
    "garlic": ["supplements"],
    "natural": ["supplements", "remedies"],
    "stopped": ["stopping", "stop"],
    "quit": ["stop", "stopping"],
    "app": ["permissions", "data"],
    "website": ["online", "pharmacy"],
    "video": ["influencer", "online"],
    "reviews": ["testimonials"],
    "drive": ["driving"],
    "reading": ["mmhg", "measure"],
}


def tokens(text: str) -> list[str]:
    return [t for t in TOKEN.findall(text.lower()) if t not in STOP]


@dataclass
class Fact:
    id: str
    title: str
    tags: list[str]
    text: str
    source: str
    terms: list[str] = field(default_factory=list)

    def block(self) -> str:
        return f"- {self.text} (Source: {self.source.split(' - ')[0]})"


def load_facts(folder: Path | None = None) -> list[Fact]:
    folder = folder or DATA / "knowledge"
    facts = []
    for md in sorted(folder.glob("*.md")):
        for i, sec in enumerate(re.split(r"^## ", md.read_text(encoding="utf-8"), flags=re.M)[1:], 1):
            lines = [l.strip() for l in sec.strip().splitlines() if l.strip()]
            title, tags, body, source = lines[0], [], [], ""
            for l in lines[1:]:
                if l.lower().startswith("tags:"):
                    tags = [t.strip() for t in l[5:].split(",") if t.strip()]
                elif l.lower().startswith("source:"):
                    source = l[7:].strip()
                else:
                    body.append(l)
            f = Fact(f"{md.stem}#{i}", title, tags, " ".join(body), source)
            f.terms = tokens(f"{f.title} {f.text} {' '.join(f.tags).replace('_', ' ')}")
            facts.append(f)
    return facts


class BM25:
    def __init__(self, docs: list[list[str]], k1: float = 1.5, b: float = 0.75):
        self.docs, self.k1, self.b = docs, k1, b
        self.avg = sum(map(len, docs)) / max(len(docs), 1)
        self.df: dict[str, int] = {}
        for d in docs:
            for t in set(d):
                self.df[t] = self.df.get(t, 0) + 1
        self.n = len(docs)

    def scores(self, query: list[str]) -> list[float]:
        out = []
        for d in self.docs:
            s, dl = 0.0, len(d)
            for t in query:
                f = d.count(t)
                if not f:
                    continue
                idf = math.log(1 + (self.n - self.df[t] + 0.5) / (self.df[t] + 0.5))
                s += idf * f * (self.k1 + 1) / (f + self.k1 * (1 - self.b + self.b * dl / self.avg))
            out.append(s)
        return out


def expand(q: list[str]) -> list[str]:
    out = list(q)
    for t in q:
        out += SYNONYMS.get(t, [])
    return out


class Retriever:
    """retrieve(query, tags, k) -> list[Fact]. Facts carrying one of `tags` get a boost."""

    def __init__(self, facts: list[Fact] | None = None, method: str = "bm25x",
                 embedding_model: str = "sentence-transformers/all-MiniLM-L6-v2", tag_boost: float = 2.0):
        self.facts = facts or load_facts()
        self.method, self.tag_boost = method, tag_boost
        self.bm25 = BM25([f.terms for f in self.facts])
        self._emb, self._emb_name = None, embedding_model

    def _embedder(self):
        if self._emb is None:
            from sentence_transformers import SentenceTransformer
            m = SentenceTransformer(self._emb_name)
            self._emb = (m, m.encode([f"{f.title}. {f.text}" for f in self.facts], normalize_embeddings=True))
        return self._emb

    def _rank_bm25(self, query: str, exp: bool) -> list[int]:
        q = tokens(query)
        s = self.bm25.scores(expand(q) if exp else q)
        return sorted(range(len(s)), key=lambda i: -s[i])

    def _rank_emb(self, query: str) -> list[int]:
        m, E = self._embedder()
        qv = m.encode([query], normalize_embeddings=True)[0]
        s = E @ qv
        return sorted(range(len(s)), key=lambda i: -float(s[i]))

    def rank(self, query: str, tags=()) -> list[int]:
        if self.method == "bm25":
            order = self._rank_bm25(query, False)
        elif self.method == "bm25x":
            order = self._rank_bm25(query, True)
        elif self.method == "embeddings":
            order = self._rank_emb(query)
        elif self.method == "hybrid":
            a, b = self._rank_bm25(query, True), self._rank_emb(query)
            rrf = {}
            for lst in (a, b):
                for r, i in enumerate(lst):
                    rrf[i] = rrf.get(i, 0) + 1 / (60 + r)
            order = sorted(rrf, key=lambda i: -rrf[i])
        else:
            raise ValueError(self.method)
        if tags:  # stable re-order: tagged facts first, original order kept inside each group
            tags = set(tags)
            order = sorted(order, key=lambda i: 0 if tags & set(self.facts[i].tags) else 1)
        return order

    def retrieve(self, query: str, tags=(), k: int = 3) -> list[Fact]:
        return [self.facts[i] for i in self.rank(query, tags)[:k]]


def facts_block(facts) -> str:
    if not facts:
        return ""
    return ("Reliable facts (use only these for any health statement; do not add doses, drug names or "
            "products that are not here):\n" + "\n".join(f.block() for f in facts) + "\n\n")
