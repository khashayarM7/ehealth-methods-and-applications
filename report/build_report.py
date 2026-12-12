import sys
from docx import Document
from docx.shared import Pt, Cm, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml.ns import qn
from docx.oxml import OxmlElement

IMG = sys.argv[1]
OUT = sys.argv[2]

doc = Document()
sec = doc.sections[0]
sec.page_height, sec.page_width = Cm(29.7), Cm(21.0)
for side in ("left_margin", "right_margin", "top_margin", "bottom_margin"):
    setattr(sec, side, Cm(2.54))

st = doc.styles["Normal"]
st.font.name = "Times New Roman"
st.font.size = Pt(12)
st.element.rPr.rFonts.set(qn("w:eastAsia"), "Times New Roman")
pf = st.paragraph_format
pf.space_before = Pt(0)
pf.space_after = Pt(0)
pf.line_spacing = 1.0


def runs(p, text):
    """**bold** segments supported."""
    parts = text.split("**")
    for i, part in enumerate(parts):
        if part:
            r = p.add_run(part)
            r.bold = i % 2 == 1
    return p


def para(text, after=2, align=WD_ALIGN_PARAGRAPH.JUSTIFY):
    p = doc.add_paragraph()
    p.alignment = align
    p.paragraph_format.space_after = Pt(after)
    return runs(p, text)


def head(text, size=12, before=4):
    p = doc.add_paragraph()
    p.paragraph_format.space_before = Pt(before)
    p.paragraph_format.space_after = Pt(1)
    p.paragraph_format.keep_with_next = True
    r = p.add_run(text)
    r.bold = True
    r.font.size = Pt(size)
    return p


def bullet(text):
    p = doc.add_paragraph(style="List Bullet")
    p.alignment = WD_ALIGN_PARAGRAPH.JUSTIFY
    p.paragraph_format.space_after = Pt(0)
    p.paragraph_format.left_indent = Cm(0.5)
    p.paragraph_format.first_line_indent = Cm(-0.35)
    return runs(p, text)


head("II. Game design: “Last Stop”", size=14, before=0)

head("1. Concept and story")
para(
    "**Last Stop** is a first-person narrative game (10–20 min) about trust and evidence in online health "
    "information. Four weeks ago the player stopped their blood-pressure pills because a video called them "
    "“poison”. At 23:40, driving home, a pressure headache starts and the car dies at a remote gas station. "
    "Explicit goal: get through the night safely. Implicit goal: practise four checks: who wrote it, what evidence, "
    "how recent, who profits. The three personas are NPCs met in one continuous story: **Alex Moretti** (38, "
    "distrustful online researcher) offers loose pills and a “natural BP reset” forum post; **Sofia Romano** "
    "(27, fast, uncritical digital native) offers TikTok gummies and pushes the HealthPal app; **Daniel Conti** (48, "
    "evidence-oriented, low digital skills) owns a BP monitor but cannot pair its app. Supporting characters: "
    "Signora Rosa (home remedies), Marco (cashier), the 116117 and 118 operators and paramedic Marta. The story has "
    "18 scenes. A hidden HP value (start 10) sets the ending: Safe Arrival (HP ≥ 8), Long Night (4–7) or "
    "Night in ICU (≤ 3). Epilogue cards are added for arrogance, shared data, a live-streamed collapse or a paid "
    "scam, and a debrief shows the safer action for every mistake. GitHub: [repo link TBD]."
)

head("2. How the storyline was chosen")
para(
    "Sources: course material (DHLI, Persuasive System Design, Bandura, serious-game tetrad, SUS), the project "
    "requirements, the persona cards, the artbook \u201cThe Art of Dispatch\u201d (timed dialogue choices, episode choice "
    "charts) and the \u201cDetroit: Become Human\u201d flowcharts (lanes, checkpoints, locked options, several endings). "
    "Two early concepts (a Dispatch-style health-hub manager, a pharmacist story) were rejected: the player "
    "managed others instead of living the consequences. We then drafted five one-night scenarios as flowcharts "
    "(V1 Last Stop, V2 Festival Rash, V3 The Result, V4 Elevator, V5 Night Train) and scored them in a weighted "
    "matrix (theme and 4 lessons 20 %, DHLI/PSD coverage 15 %, persona fidelity 15 %, Unity feasibility 15 %, "
    "emotional hook 10 %, personalization 10 %, LLM-dialogue fit 10 %, ease of reporting 5 %). Result: "
    "**V1 4.45**, V4 4.25, V2 4.05, V3 4.00, V5 4.00. V1 covers all four lessons in one night, has the widest "
    "DHLI coverage and shows a real case of intentional non-adherence; its safe advice is always “call 118 / ask "
    "your doctor”, never a dose. V2–V5 are kept as future episodes for the same engine. After an internal "
    "playtest of the first build (“a straight line of option picks”), V1 was reworked into a free-roam hub. "
    "Flows, matrix, script and course audit are on our Figma board "
    "(figma.com/board/UuSlKsUOEKr2rlJ5jmQxC2, section “REPORT – Part II material”)."
)

head("3. Learning goals")
para(
    "**L1** Do not rely on unvetted online health information (forum post, voice assistant; DHLI evaluating "
    "reliability). **L2** Do not take unvalidated medicines seen on social media (loose pills, gummies without "
    "authorisation number). **L3** Protect health data (HealthPal permissions, health-record sharing, being filmed; "
    "DHLI protecting privacy). **L4** Respect traditions, then check the evidence (Signora Rosa; arrogance counter). "
    "Daniel’s app scene adds operational and navigation skills. Design links: PSD tunnelling, reduction (four "
    "checks), simulation, rehearsal and self-monitoring; Bandura’s vicarious learning (NPCs face the results of "
    "their advice) and self-efficacy (a successful 118 call); the tetrad keeps story, mechanics, aesthetics and "
    "technology on one message: “Check the source before you trust, buy or share.”"
)

head("4. Target audience, use cases and personalization")
para(
    "**Audience:** adults of about 18–50 who look up health information online and on social media, in three "
    "sub-groups that mirror the personas. **Use cases:** a 10–20 min session in a course or workshop on digital "
    "health literacy followed by a group debrief; self-directed play at home; an evaluation study. **Personalization:** a consent screen (educational only, AI-written "
    "lines and AI voices, no real health data), then five Likert items mapped to DHLI domains and a 0–100 % "
    "confidence rating assign a profile: Alex-like, Sofia-like, Daniel-like or Balanced. Daniel-like players get "
    "50 % longer timers; Alex-like players get fewer reliability hints. In play, NPCs react to the player’s "
    "argument by persona (Alex rewards transparency and rejects authority, Sofia rewards popularity and speed, "
    "Daniel rewards data and authority), persona trust changes their lines and fates, and the debrief shows only "
    "the mistakes the player made."
)

head("5. Main mechanics")
bullet("**Free-roam hub:** walkable forecourt and shop; each story scene is an encounter triggered by walking, talking, the phone or driving, so the player decides when to seek help.")
bullet("**Night clock** (from 23:48): drives headache stages, NPC routines and the finale; waiting costs HP.")
bullet("**Phone:** browser with Source Check pages, 118, 116117, messages from Mum, HealthPal, health record (FSE), map.")
bullet("**Mini-games:** Source Check (20 s), label reading, HealthPal permissions and consent, record sharing, BP cuff, 118 call under pressure.")
bullet("**Hidden counters** (HP, EVID, PRIV, ARRO, CLARITY, persona trust) with a feedback strip after each choice; **locked options** that open only after the right clue is found; **timed decisions** (8 s “whose advice?” crisis).")
bullet("**Driving** with blurred vision and hazards (why not to drive yourself); **voice and subtitles** on all lines.")

head("6. Walkthrough")
para(
    "Consent → “About you” questions → highway choice → free roam at the station: Alex (pills, forum "
    "Source Check), Sofia (gummies, HealthPal), Daniel (BP 190/110) and Rosa, in any order → call 116117/118 or "
    "drive → timed crisis → paramedic → ending cutscene and debrief → post-questionnaire, quiz, SUS, results.",
    after=3,
)

tbl = doc.add_table(rows=2, cols=3)
tbl.alignment = 1
caps = [
    ("06_hub_arrival.png", "(a) Hub: clock, HP, trust panel"),
    ("11_v1_forum_reply_choices.png", "(b) Option locked until the clue"),
    ("23_v1_timed_choices.png", "(c) Timed crisis decision"),
]
for i, (f, c) in enumerate(caps):
    cell = tbl.rows[0].cells[i]
    p = cell.paragraphs[0]
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.add_run().add_picture(f"{IMG}/{f[:-4]}.jpg", width=Cm(5.2))
    cp = tbl.rows[1].cells[i].paragraphs[0]
    cp.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r = cp.add_run(c)
    r.font.size = Pt(10)
    r.italic = True
p = doc.add_paragraph()
p.alignment = WD_ALIGN_PARAGRAPH.CENTER
p.paragraph_format.space_after = Pt(2)
r = p.add_run("Figure 1. Screenshots from the current Mac build.")
r.font.size = Pt(10)

head("7. Evaluation design (planned)")
para(
    "Pre and post: the same five self-rating items plus confidence. Post: a "
    "3-item knowledge quiz and the System Usability Scale (target > 68). An anonymous play log "
    "is saved only if the player agrees. Participants, dates and results: [TBD]."
)

head("8. Technical notes")
para(
    "Unity 6000.3.28f1; macOS build tested, Windows build [testing TBD]. Story, hub layout and persona rules are "
    "JSON data, so V2–V5 can reuse the engine. Assets: Kenney 3D kits (CC0), Avataaars portraits, Freesound "
    "audio (CC0), OFL fonts; no AI-generated images (full list in ASSET_CREDITS.md). NPC lines "
    "were drafted with an LLM (Part I) and voiced with AI text-to-speech (197 lines)."
)

head("References")
p = para(
    "eHealth Methods and Applications course slides (2026/27). "
    "van der Vaart R., Drossaert C. (2017) Digital Health Literacy Instrument, JMIR 19(1):e27. "
    "Oinas-Kukkonen H., Harjumaa M. (2009) Persuasive Systems Design, CAIS 24:28. "
    "Bandura A. (1977) Social Learning Theory. "
    "Brooke J. (1996) SUS: a \u201cquick and dirty\u201d usability scale. "
    "Quantic Dream (2018) Detroit: Become Human. "
    "The Art of Dispatch, artbook [publisher, year TBD].",
    after=0, align=WD_ALIGN_PARAGRAPH.LEFT)
for r in p.runs: r.font.size = Pt(10)

doc.save(OUT)
