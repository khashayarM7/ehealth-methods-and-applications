# V1 "Last Stop" full script -> stories.json v3.2
# Line format: (speaker, emotion, text[, cond])  speaker ids map to VOICES.
import json, shutil

VOICES = {
 "NARRATOR": {"name": "Narrator (inner voice)", "voice": "calm neutral adult, close to the mic"},
 "ALEX": {"name": "Alex Moretti, 38", "voice": "warm male voice, fast when excited, sarcastic edge"},
 "SOFIA": {"name": "Sofia Romano, 27", "voice": "bright young female voice, upbeat, quick"},
 "DANIEL": {"name": "Daniel Conti, 48", "voice": "measured male voice, polite, teacher-like"},
 "ROSA": {"name": "Signora Rosa, gas-station owner, 70s", "voice": "older female voice, warm, light Italian accent"},
 "OPERATOR": {"name": "Phone operator (116117 / 118)", "voice": "calm professional voice, phone filter"},
 "ASSISTANT": {"name": "Car voice assistant", "voice": "synthetic assistant voice"},
 "PARAMEDIC": {"name": "Marta, paramedic", "voice": "calm female voice, reassuring"},
}

L = {}   # node -> intro lines
R = {}   # (node, choice index) -> reply lines
H = {}   # node -> hint (investigate)

L["v1_highway"] = [
 ("NARRATOR","tense","23:40. Twenty kilometres from home. A pressure headache is building behind your eyes."),
 ("NARRATOR","uneasy","Four weeks since you stopped your blood-pressure pills. A video called them poison. You felt fine. Until tonight."),
 ("NARRATOR","neutral","A warning light blinks on the dashboard. A gas-station sign glows ahead.")]
R[("v1_highway",0)] = [("NARRATOR","worried","You push on. The headache throbs with every heartbeat.")]
R[("v1_highway",1)] = [("NARRATOR","calm","You indicate and slow down. Stopping costs you five minutes. Not stopping could cost more.")]
R[("v1_highway",2)] = [
 ("ASSISTANT","neutral","Common causes of headache include dehydration, caffeine withdrawal and stress. There is a coffee machine at the next station."),
 ("NARRATOR","thoughtful","Nothing about blood pressure. It only answered the question you asked.")]

L["v1_ramp"] = [
 ("NARRATOR","alarmed","The engine coughs and dies on the exit ramp."),
 ("NARRATOR","strained","You push the car the last fifty metres. Every push hammers inside your head.")]
R[("v1_ramp",0)] = [("NARRATOR","worried","Your hands are shaking when you reach the pumps.")]

L["v1_station"] = [
 ("NARRATOR","neutral","You're holding a coffee because the assistant suggested it. It isn't helping.",[["flag","ASSISTANT_COFFEE"]]),
 ("NARRATOR","neutral","Fluorescent light, the smell of burnt coffee. The edges of your vision are slightly blurred."),
 ("ALEX","curious","You look pale, friend. Long drive?")]
R[("v1_station",0)] = [("ALEX","knowing","Headaches are your body talking. Most doctors just shut it up with pills."),("ALEX","confident","Let me show you something better.")]
R[("v1_station",1)] = [("ALEX","approving","Good for you. I've read everything about those pills. The side effects they never tell you."),("ALEX","confident","Let me show you something.")]
R[("v1_station",2)] = [("ALEX","friendly","Painkillers? Sure. I always carry something.")]

L["v1_loose"] = [
 ("NARRATOR","uneasy","Alex pulls three loose white pills from his jacket pocket. No box. No name."),
 ("ALEX","casual","A friend orders them online. Way stronger than the pharmacy stuff.")]
R[("v1_loose",0)] = [("NARRATOR","worried","It goes down dry. You have no idea what it was, or how it mixes with your blood pressure."),("ALEX","confident","Now, look at this.")]
R[("v1_loose",1)] = [("ALEX","defensive","Painkillers. Probably. Does it matter? They work."),("NARRATOR","thoughtful","No name, no dose, no leaflet. You hand them back."),("ALEX","confident","Fine. Then look at this instead.")]
R[("v1_loose",2)] = [("ALEX","shrugging","Suit yourself. There's a smarter way anyway. Look.")]

L["v1_forum"] = [
 ("ALEX","excited","This guy explains it all. Natural blood-pressure reset: garlic and a three-day fast."),
 ("ALEX","conspiratorial","Pharma doesn't want you to know this. Read it.")]
H["v1_forum"] = "Twenty seconds. Check it like an expert: who wrote it, what evidence, how recent, who profits?"

L["v1_forum_reply"] = [("ALEX","expectant","So? Pretty convincing, right?")]
R[("v1_forum_reply",0)] = [("ALEX","pleased","Finally, someone who thinks for themselves. I'll send you the link."),("NARRATOR","worried","Garlic won't bring down a pressure like this. Your head keeps pounding.")]
R[("v1_forum_reply",1)] = [("ALEX","surprised","Wait. Let me see that."),("ALEX","thoughtful","Same shop link at the bottom. I never clicked it."),("ALEX","uneasy","Okay. That's fair. He's selling, not explaining.")]
R[("v1_forum_reply",2)] = [("ALEX","defensive","Sources can be bought too, you know."),("ALEX","thoughtful","But yeah. Not one study. I'll go and look for one.")]
R[("v1_forum_reply",3)] = [("ALEX","annoyed","Right. Because doctors never get anything wrong."),("ALEX","cold","Forget I said anything.")]

L["v1_sofia"] = [
 ("NARRATOR","neutral","A car rolls in on a flat tyre. A young woman steps out, phone up, filming."),
 ("SOFIA","cheerful","Hi guys! Little gas-station adventure tonight!"),
 ("SOFIA","concerned","Oh no, you look awful. Here, NeuroCalm gummies. Everyone on TikTok swears by them.")]
R[("v1_sofia",0)] = [("SOFIA","delighted","Yes! You'll feel amazing in like ten minutes."),("NARRATOR","alarmed","Ten minutes later, your heart is racing.")]
R[("v1_sofia",1)] = [("SOFIA","amused","Sure, it's super legit. The review has two million views.")]
R[("v1_sofia",2)] = [("SOFIA","shrugging","Your loss. Anyway, wait, I have a better idea.")]

L["v1_label"] = [("SOFIA","impatient","Quick, my battery's dying.")]
H["v1_label"] = "Fifteen seconds. Ingredients, authorisation number, seller."

L["v1_label_reply"] = [("SOFIA","curious","So? Want one?")]
R[("v1_label_reply",0)] = [("SOFIA","surprised","Wait, seriously? It says 'calm' on the front."),("SOFIA","worried","Okay, that's actually scary. I take them before work.")]
R[("v1_label_reply",1)] = [("SOFIA","hesitant","I just trusted the reviews. There were so many."),("SOFIA","decisive","Fine. Binning them. Ugh.")]
R[("v1_label_reply",2)] = [("SOFIA","cheerful","That's the spirit!"),("NARRATOR","worried","Your pulse climbs. The headache sharpens.")]

L["v1_app"] = [
 ("SOFIA","excited","Okay, real talk. Download HealthPal. You get a doctor in two minutes!"),
 ("NARRATOR","neutral","The app asks for your ID card photo, your contacts, your location and your full health record."),
 ("SOFIA","pushy","Just hit accept all. Everyone does.")]
R[("v1_app",0)] = [("SOFIA","pleased","See? Easy."),("NARRATOR","uneasy","A pop-up appears. Consultation fee.")]
R[("v1_app",1)] = [("NARRATOR","calm","You allow location only. The app still works."),("SOFIA","impatient","You're so careful. Fine.")]
R[("v1_app",2)] = [("SOFIA","surprised","Old school. Okay."),("NARRATOR","neutral","The line rings twice.")]

L["v1_fee"] = [
 ("NARRATOR","neutral","HealthPal: consultation fee, eighty euros. Enter card details to continue."),
 ("NARRATOR","uneasy","No doctor's name. No registration number. Just a timer counting down.")]
R[("v1_fee",0)] = [("NARRATOR","regretful","Payment accepted. Please wait for a doctor. Nobody comes.")]
R[("v1_fee",1)] = [("NARRATOR","relieved","You close it. Your data is gone, but your money isn't.")]

L["v1_line"] = [
 ("OPERATOR","calm","Medical guard line. What's happening?"),
 ("NARRATOR","neutral","You explain. The headache. The pills you stopped. The blur."),
 ("OPERATOR","urgent","You stopped blood-pressure pills and your vision is blurred? Hang up and call 118 now. Don't drive.")]
R[("v1_line",0)] = [("OPERATOR","calm","118. An ambulance is on its way. Sit down, stay where you are, and don't take anything.")]
R[("v1_line",1)] = [("OPERATOR","firm","It might be serious. Please call 118 now."),("NARRATOR","defensive","You hang up. You don't want a fuss.")]

L["v1_daniel"] = [
 ("NARRATOR","neutral","A school minibus pulls in. A man in a cardigan sees you holding your head."),
 ("DANIEL","alarmed","Your hands are shaking. Did you take something?",[["flag","TOOK_GUMMIES"]]),
 ("DANIEL","concerned","Excuse me. You don't look well. I have a blood-pressure monitor in the glovebox. May I?"),
 ("DANIEL","flustered","It keeps asking me to pair it with an app. I never manage these things.")]
R[("v1_daniel",0)] = [("DANIEL","relieved","Of course. The cuff shows the number anyway. Arm out, please.")]
R[("v1_daniel",1)] = [("DANIEL","hurt","As you wish. But a number helps more than a guess.")]
R[("v1_daniel",2)] = [("DANIEL","focused","Calling now. I'll tell them exactly what you told me.")]

L["v1_bp"] = [
 ("NARRATOR","alarmed","The cuff tightens, then beeps. One hundred ninety over one hundred ten."),
 ("DANIEL","serious","That's very high. With blurred vision, this is an emergency."),
 ("DANIEL","gentle","Stopping those pills on your own was risky. Your doctor should decide that with you.")]
R[("v1_bp",0)] = [("DANIEL","calm","Done. Eight minutes. Sit down and keep still.")]
R[("v1_bp",1)] = [("DANIEL","worried","I can't force you. But I'm staying right here, and I'm keeping my phone ready.")]

L["v1_rosa"] = [
 ("NARRATOR","neutral","The owner, an older woman, hurries over with a cold cloth and a cup."),
 ("ROSA","warm","Vinegar cloth on the forehead, and chamomile. My mother did this for every headache."),
 ("ROSA","kind","Sit, sit. You're white as the wall.")]
R[("v1_rosa",0)] = [("ROSA","pleased","Bene, bene. Breathe slowly."),("NARRATOR","calm","The cloth is cool. You feel a little calmer.")]
R[("v1_rosa",1)] = [("ROSA","hurt","Superstition? It kept my family going for fifty years."),("NARRATOR","awkward","She takes the cup back. Daniel looks away.")]
R[("v1_rosa",2)] = [("ROSA","approving","Of course! The cloth for comfort, the doctors for the rest.")]

L["v1_conflict"] = [
 ("ALEX","urgent","Forget the ambulance. My herbalist is ten minutes away. I'll drive.",[["noflag","ALEX_DOUBTS"]]),
 ("ALEX","uneasy","Maybe the ambulance is smarter. I'll wait with you.",[["flag","ALEX_DOUBTS"]]),
 ("SOFIA","excited","Guys, this is crazy. I'm going live."),
 ("NARRATOR","tense","Two phones, two plans, and your head is splitting.")]
R[("v1_conflict",0)] = [("SOFIA","sulky","Okay, okay. Camera off.")]
R[("v1_conflict",1)] = [("SOFIA","thrilled","We're live! Say hi to eight thousand people!"),("NARRATOR","uneasy","Your face, your symptoms, your voice. Live.")]
R[("v1_conflict",2)] = [("SOFIA","focused","On it. Nearest emergency room, twelve minutes. Sending it to Daniel.")]

L["v1_timed"] = [
 ("NARRATOR","urgent","Your chest tightens. The lights blur and double. Decide now."),
 ("ALEX","urgent","I'll drive you myself!",[["noflag","ALEX_HOSTILE"]]),
 ("SOFIA","panicked","Another gummy, then lie down!",[["noflag","SOFIA_BINS"]]),
 ("DANIEL","calm","Stay still. The ambulance is eight minutes away.",[["flag","CALLED_118"]])]
R[("v1_timed",0)] = [("NARRATOR","alarmed","Halfway to his car, your legs give way. In a car, you'd have been alone with it.")]
R[("v1_timed",1)] = [("NARRATOR","alarmed","The stimulant hits. Your pulse pounds in your ears.")]
R[("v1_timed",2)] = [("DANIEL","steady","Good. Breathe with me. Here they come.")]
R[("v1_timed",3)] = [("OPERATOR","calm","118. Ambulance dispatched. Stay seated and don't take anything.")]
TIMEOUT = [("NARRATOR","alarmed","You freeze. Seconds slip away.")]

L["v1_para"] = [
 ("NARRATOR","neutral","Signora Rosa called 118 the moment you went pale.",[["noflag","CALLED_118"]]),
 ("NARRATOR","relieved","Blue lights. A paramedic kneels beside you."),
 ("PARAMEDIC","calm","Hi, I'm Marta. We've got you. When did you stop the medication, and why?")]
R[("v1_para",0)] = [("PARAMEDIC","kind","Thank you. That helps us treat you safely. You're not the first to stop after a video.")]
R[("v1_para",1)] = [("PARAMEDIC","concerned","Okay. We'll treat what we see."),("NARRATOR","regretful","They will lose time finding out what one sentence could have told them.")]
R[("v1_para",2)] = [("PARAMEDIC","kind","A video can't measure your blood pressure. Your doctor can. Don't stop or restart on your own. Talk it through.")]

SESSION = {
 "consent": {
  "title": "Before you start",
  "text": ["This is an educational game about health information. It is not medical advice and not a medical device.",
           "The characters' lines were written with the help of AI, and their voices are AI-generated.",
           "We never ask for your real health data. Your answers stay on this device for this session only.",
           "In a real emergency, call 112 (118 in Italy)."],
  "button": "I understand, start"},
 "title": {"theme": "Trust and evidence in online health information", "message": "Check the source before you trust, buy or share."},
 "objectives": {"explicit": "Get through the night safely.", "implicit": "Practise four checks: who wrote it, what evidence, how recent, who profits."},
 "onboarding": {
  "intro": "Five quick questions, no right answers. They tune the game to you.",
  "scale": ["Strongly disagree","Disagree","Not sure","Agree","Strongly agree"],
  "items": [
   {"id":"q1","text":"I can tell a reliable health website from an unreliable one.","domain":"REL","source":"eHEALS-like (self-perceived)"},
   {"id":"q2","text":"I check who wrote health information and whether they sell something.","domain":"REL","source":"DHLI evaluating reliability"},
   {"id":"q3","text":"Before installing a health app, I read what data it asks for.","domain":"PRIV","source":"DHLI protecting privacy"},
   {"id":"q4","text":"I find it easy to use apps and websites for my health.","domain":"OP/NAV","source":"DHLI operational + navigation"},
   {"id":"q5","text":"I would try a remedy that many people recommend online.","domain":"REL (reversed)","source":"DHLI evaluating reliability"}],
  "confidence": {"text": "How sure are you that you can spot fake health information?", "min": 0, "max": 100, "unit": "%"},
  "profile_rules": [
   {"profile":"Alex-like","when":"confidence >= 70 and q2 <= 3","effect":"guide = Daniel; fewer hints on reliability; debrief focus: evaluating reliability"},
   {"profile":"Sofia-like","when":"q4 >= 4 and q3 <= 2","effect":"guide = Daniel; privacy hints on; debrief focus: protecting privacy"},
   {"profile":"Daniel-like","when":"q4 <= 2 and q2 >= 4","effect":"guide = Rosa/Daniel; timers +50%; operational hints on; debrief focus: operational skills"},
   {"profile":"Balanced","when":"otherwise","effect":"default timers and hints"}]},
 "post_quiz": {
  "repeat_items": True,
  "knowledge": [
   {"q":"A popular video says your prescribed pills are poison. Best first step?",
    "options":["Stop them and see how you feel","Ask your doctor or pharmacist before changing anything","Look for more videos that agree"],"answer":1},
   {"q":"Which is a red flag on a supplement you saw on social media?",
    "options":["It lists an authorisation number","It promises to cure a disease","It names the manufacturer"],"answer":1},
   {"q":"A symptom-checker app asks for your ID photo, contacts and full health record. What do you do?",
    "options":["Accept all, it's faster","Allow only what it needs, or use an official service","Share it, everyone does"],"answer":1}],
  "sus": "System Usability Scale, 10 items, 1–5 (score above 68 = good)",
  "log": "choices, time per scene, timeouts, clues found, ending"}
}

def LN(t):
  d = {"speaker": t[0], "emotion": t[1], "text": t[2]}
  if len(t) > 3: d["cond"] = t[3]
  return d

def apply(path="/home/user/v3/stories.json"):
  shutil.copy(path, path.replace(".json", "_v3.1_backup.json"))
  d = json.load(open(path))
  s = d["scenarios"][0]; assert s["id"] == "V1"
  for n in s["nodes"]:
    n["lines"] = [LN(t) for t in L[n["id"]]]
    if n["id"] in H: n["hint"] = H[n["id"]]
    for i, c in enumerate(n.get("choices", [])):
      c["reply"] = [LN(t) for t in R[(n["id"], i)]]
    if n.get("timeoutChoice"): n["timeoutChoice"]["reply"] = [LN(t) for t in TIMEOUT]
  s["voices"] = VOICES
  d["version"] = "3.2"
  d["session"] = SESSION
  d["rules"]["lines"] = "node.lines are played in order on entering a node (skip lines whose cond fails); choice.reply is played after the choice, before moving on; max ~25 words per line; emotion tag drives the TTS style and the portrait"
  json.dump(d, open(path, "w"), ensure_ascii=False, indent=1)
  return d

if __name__ == "__main__":
  d = apply()
  s = d["scenarios"][0]
  allines = [l for n in s["nodes"] for l in n["lines"]] + [l for n in s["nodes"] for c in n.get("choices", []) for l in c["reply"]] + TIMEOUT and [LN(t) for t in TIMEOUT]
  allines = [l for n in s["nodes"] for l in n["lines"]] + [l for n in s["nodes"] for c in n.get("choices", []) for l in c["reply"]] + [LN(t) for t in TIMEOUT]
  long = [(l["speaker"], len(l["text"].split()), l["text"]) for l in allines if len(l["text"].split()) > 25]
  words = sum(len(l["text"].split()) for l in allines)
  from collections import Counter
  print("lines", len(allines), "words", words, "too long", long)
  print(Counter(l["speaker"] for l in allines))
