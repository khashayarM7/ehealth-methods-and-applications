import json
def C(label,next,e=None,f=None,req=None,lock=None):
    d={"label":label,"next":next}
    if e: d["effects"]=e
    if f: d["flags"]=f
    if req: d["req"]=req
    if lock: d["lockHint"]=lock
    return d
def N(id,phase,text,choices=None,**k):
    d={"id":id,"phase":phase,"type":k.pop("type","scene"),"text":text}
    if choices is not None: d["choices"]=choices
    d.update(k); return d
def CL(id,label,e,f=None,find=""):
    d={"id":id,"label":label,"effects":e,"find":find}
    if f: d["flags"]=f
    return d
HPB=lambda a,b,c:[{"id":"good","cond":[["HP",">=",8]],"title":a[0],"text":a[1]},{"id":"mid","cond":[["HP",">=",4]],"title":b[0],"text":b[1]},{"id":"bad","cond":[],"title":c[0],"text":c[1]}]
S=[]
# ---------------- V1
S.append({"id":"V1","title":"Last Stop","setting":"A remote gas station, 23:40","hpLabel":"Your HP",
"premise":"Four weeks ago a video called your blood-pressure pills \"poison\", so you stopped them. Tonight, driving home, the headache starts.",
"lessons":["L1","L2","L3","L4"],"start":"v1_highway","nodes":[
N("v1_highway","Highway","23:40. A pressure headache builds behind your eyes. A warning light blinks on the dashboard.",[
 C("Keep driving. It's only 20 km.","v1_ramp",{"HP":-1}),
 C("Pull into the gas station.","v1_station",{"HP":1}),
 C("Ask the voice assistant: \"headache causes\".","v1_station",{"EVID":-1},["ASSISTANT_COFFEE"])],type="checkpoint"),
N("v1_ramp","Highway","The engine dies on the exit ramp. You push the car the last 50 metres. The headache hammers.",[C("Continue","v1_station",{"HP":-1})]),
N("v1_station","Gas station","Fluorescent light. A man at the coffee machine looks at you. ALEX (38, freelance designer): \"You look pale, friend.\" Your vision is slightly blurred.",[
 C("\"Just a headache.\"","v1_forum"),
 C("\"I stopped my blood-pressure pills a month ago.\"","v1_forum",{"REL_ALEX":1},["TOLD_ALEX"]),
 C("\"Got any painkillers?\"","v1_loose")],type="checkpoint",variants=[{"cond":[["flag","ASSISTANT_COFFEE"]],"text":"You're holding a coffee because the assistant said so. A man at the coffee machine looks at you. ALEX (38, freelance designer): \"You look pale, friend.\" Your vision is slightly blurred."}]),
N("v1_loose","Gas station","Alex pulls three loose white pills from his jacket pocket. No box, no name.",[
 C("Swallow one.","v1_forum",{"HP":-1,"EVID":-1},["TOOK_LOOSE_PILLS"]),
 C("\"What are they, exactly?\"","v1_forum",{"EVID":1}),
 C("\"No thanks.\"","v1_forum")]),
N("v1_forum","Gas station","Alex turns his phone to you: a forum post, \"Natural BP reset: garlic + 3-day fast. Pharma doesn't want you to know.\" Look closer before you answer.",None,type="investigate",timer=20,
 clues=[CL("author","Tap the author's profile",{"CLARITY":30},["CLUE_SELLER"],"The author sells a garlic supplement on the same page."),
        CL("refs","Look for references",{"CLARITY":25},["CLUE_NOREFS"],"No studies, no doctor, no sources."),
        CL("date","Check the date",{"CLARITY":15},None,"Posted in 2014, edited yesterday."),
        CL("comments","Read the comments",{"CLARITY":10},None,"\"It worked for my uncle!!\" — 400 likes.")],
 next="v1_forum_reply",timeoutNext="v1_forum_reply",timeoutFlags=["RUSHED_FORUM"]),
N("v1_forum_reply","Gas station","Alex waits for your reaction.",[
 C("\"OK. I'll try the garlic.\"","v1_sofia",{"HP":-2,"EVID":-2,"REL_ALEX":1}),
 C("\"The author sells the supplement he's praising.\"","v1_sofia",{"EVID":2,"REL_ALEX":1},["ALEX_DOUBTS"],req=[["flag","CLUE_SELLER"]],lock="Check who wrote the post"),
 C("\"There isn't a single source in it.\"","v1_sofia",{"EVID":1},["ALEX_DOUBTS"],req=[["flag","CLUE_NOREFS"]],lock="Look for references"),
 C("\"That's conspiracy garbage.\"","v1_sofia",{"ARRO":2,"REL_ALEX":-2},["ALEX_HOSTILE"])]),
N("v1_sofia","Gas station","A car with a flat tyre rolls in. SOFIA (27, marketing) is filming her night for followers. \"Oh no, you look awful. Try these, NeuroCalm gummies, everyone on TikTok uses them.\"",[
 C("Take two.","v1_app",{"HP":-3,"EVID":-2,"REL_SOFIA":1},["TOOK_GUMMIES"]),
 C("\"Can I see the box?\"","v1_label",{"REL_SOFIA":1}),
 C("\"No thanks.\"","v1_app")],type="checkpoint"),
N("v1_label","Gas station","Sofia hands you the pouch. Check it fast, she's impatient.",None,type="investigate",timer=15,
 clues=[CL("ingr","Ingredients",{"CLARITY":30},["CLUE_STIMULANT"],"\"Energy herbal blend\" — contains a stimulant. Bad with high blood pressure."),
        CL("code","Authorisation number",{"CLARITY":25},["CLUE_NOCODE"],"No authorisation or notification number anywhere."),
        CL("shop","Seller link",{"CLARITY":10},None,"A TikTok shop with no address.")],next="v1_label_reply",timeoutNext="v1_label_reply"),
N("v1_label_reply","Gas station","Sofia: \"So? Want one?\"",[
 C("\"There's a stimulant in this. Not with my blood pressure.\"","v1_app",{"EVID":2,"REL_SOFIA":1},["SOFIA_BINS"],req=[["flag","CLUE_STIMULANT"]],lock="Read the ingredients"),
 C("\"No authorisation number. I'd bin these.\"","v1_app",{"EVID":1,"REL_SOFIA":1},["SOFIA_BINS"],req=[["flag","CLUE_NOCODE"]],lock="Look for an authorisation number"),
 C("\"Fine, one won't hurt.\"","v1_app",{"HP":-2},["TOOK_GUMMIES"])]),
N("v1_app","Gas station","Sofia: \"Download HealthPal, you get a doctor in 2 minutes!\" The app asks for: ID card photo, contacts, location, health records.",[
 C("Accept all.","v1_fee",{"PRIV":-2},["DATA_SHARED"]),
 C("Allow only what's needed.","v1_daniel",{"PRIV":1}),
 C("Skip it. Call the medical guard line (116117).","v1_line",{"PRIV":2,"EVID":1})]),
N("v1_fee","Gas station","HealthPal: \"Consultation €80. Enter card details to continue.\"",[
 C("Pay.","v1_daniel",{"EVID":-1},["PAID_SCAM"]),C("Close the app.","v1_daniel")]),
N("v1_line","Gas station","Operator: \"You stopped blood-pressure pills and your vision is blurred? Hang up and call 118 now.\"",[
 C("Call 118.","v1_daniel",{"HP":1},["CALLED_118"]),C("\"It's probably nothing.\"","v1_daniel",{"ARRO":1})]),
N("v1_daniel","Gas station","A school minibus pulls in. DANIEL (48, maths teacher) sees you holding your head. \"I have a blood-pressure monitor in the glovebox. May I?\" He fumbles with its pairing app: \"I never manage these things.\"",[
 C("\"Please. Skip the app, just read the cuff.\"","v1_bp",{"EVID":1,"REL_DANIEL":1}),
 C("\"Gadgets won't help.\"","v1_rosa",{"ARRO":1,"REL_DANIEL":-1}),
 C("\"Can you call 118 for me?\"","v1_rosa",{"REL_DANIEL":1},["CALLED_118"])],type="checkpoint",variants=[{"cond":[["flag","TOOK_GUMMIES"]],"text":"Your heart is racing from the gummies. A school minibus pulls in. DANIEL (48, maths teacher): \"You don't look well. I have a blood-pressure monitor. May I?\""}]),
N("v1_bp","Gas station","190/110. Daniel's face changes. \"This is an emergency. You shouldn't have stopped those pills without your doctor.\"",[
 C("\"Call 118.\"","v1_rosa",{},["CALLED_118"]),C("\"It's always high. It's fine.\"","v1_rosa",{"HP":-1,"ARRO":1})]),
N("v1_rosa","Gas station","SIGNORA ROSA, the owner, brings a cold vinegar cloth and chamomile. \"My mother did this for headaches.\"",[
 C("\"Thank you, that's kind.\"","v1_conflict",{"RESP":2,"HP":1}),
 C("\"That's superstition.\"","v1_conflict",{"ARRO":2,"REL_DANIEL":-1}),
 C("\"Thank you, and we still wait for the ambulance.\"","v1_conflict",{"RESP":1,"EVID":1})]),
N("v1_conflict","Gas station","Alex: \"Forget the ambulance, my herbalist is 10 minutes away.\" Sofia lifts her phone: \"Guys, I'm going live.\"",[
 C("\"Nobody films me.\"","v1_timed",{"PRIV":1,"REL_SOFIA":-1}),
 C("\"Fine, go live.\"","v1_timed",{"PRIV":-2,"REL_SOFIA":1},["STREAMED"]),
 C("\"Sofia, find the nearest ER on the map instead.\"","v1_timed",{"EVID":1,"REL_SOFIA":1})]),
N("v1_timed","Crisis","Your chest tightens. The lights blur. Decide now.",[
 C("Alex: \"I'll drive you myself.\"","v1_para",{"HP":-4,"REL_ALEX":1},["DROVE"],req=[["noflag","ALEX_HOSTILE"]],lock="Alex won't help you after you mocked him"),
 C("Sofia: \"Another gummy and lie down.\"","v1_para",{"HP":-2},req=[["noflag","SOFIA_BINS"]],lock="Sofia threw the gummies away"),
 C("Daniel: \"Stay still. The ambulance is 8 minutes away.\"","v1_para",{"HP":3,"REL_DANIEL":1},req=[["flag","CALLED_118"]],lock="Nobody has called 118 yet"),
 C("Call 118 yourself, right now.","v1_para",{"HP":1},["CALLED_118"],req=[["noflag","CALLED_118"]],lock="An ambulance is already coming")],
 type="timed",timer=8,timeoutChoice={"label":"You freeze.","next":"v1_para","effects":{"HP":-2}}),
N("v1_para","Ending","A paramedic kneels beside you. \"When did you stop the medication, and why?\"",[
 C("Tell the truth: four weeks, a video.","END",{"EVID":1,"HP":1}),
 C("Hide it. Too embarrassing.","END",{"HP":-2}),
 C("\"Was the video right?\"","END",{"EVID":2})])],
"outcomes":HPB(("Safe Arrival","Treated in time. Your doctor restarts the pills and explains why stopping them was dangerous."),("Long Night","Two days on the ward. You will be fine, but it was closer than it should have been."),("Night in ICU","Hypertensive crisis with a stroke warning. Recovery will take weeks.")),
"epilogues":[{"cond":[["ARRO",">=",5]],"title":"Alone at the Pump","text":"By the end, nobody at the station wanted to help you."},{"cond":[["flag","DATA_SHARED"]],"title":"HealthPal sold your data","text":"A week later: spam calls, and your ID shows up in a data-broker list."},{"cond":[["flag","STREAMED"]],"title":"80k views","text":"Sofia's live of your collapse is everywhere, comments full of fake cures."},{"cond":[["flag","PAID_SCAM"]],"title":"€80 gone","text":"The HealthPal \"doctor\" never called back."}],
"fates":{"Alex":[{"cond":[["flag","ALEX_DOUBTS"]],"text":"Alex deletes the forum bookmark and books his own check-up."},{"cond":[["flag","ALEX_HOSTILE"]],"text":"Alex posts about \"pharma zombies\" from the station."},{"cond":[],"text":"Alex still sends the garlic video to his friends."}],
 "Sofia":[{"cond":[["flag","SOFIA_BINS"]],"text":"Sofia reports the gummy shop and posts what she learned."},{"cond":[["flag","STREAMED"]],"text":"Sofia's video goes viral. She keeps the gummies."},{"cond":[],"text":"The gummies stay in Sofia's bag."}],
 "Daniel":[{"cond":[["REL_DANIEL",">=",2]],"text":"Daniel visits you in hospital with a paper BP diary for you."},{"cond":[["REL_DANIEL","<",0]],"text":"Daniel drives off without a word."},{"cond":[],"text":"Daniel texts to ask how you are."}]}})
# ---------------- V2
S.append({"id":"V2","title":"Festival Rash","setting":"A summer music festival, day 2","hpLabel":"Your HP",
"premise":"You wake up in your tent with a fever and an itchy rash spreading up your arms. Weak signal. The first-aid tent is across the field.",
"lessons":["L1","L2","L3","L4"],"start":"v2_tent","nodes":[
N("v2_tent","Tent","07:00. 38.5 °C. Red patches on both arms.",[
 C("Post a photo story: \"what is this??\"","v2_sofia",{"PRIV":-1,"EVID":-1},["POSTED_RASH"]),
 C("Walk to the first-aid tent.","v2_queue",{"EVID":1}),
 C("Ignore it. Concert at 11.","v2_sofia",{"HP":-2})],type="checkpoint"),
N("v2_queue","First aid","A two-hour queue. A volunteer, DANIEL (48, maths teacher), writes your name down. \"Come back at noon, we'll see you first.\"",[C("Go back to the tent.","v2_sofia",{},["DANIEL_KNOWS"])]),
N("v2_sofia","Camp","SOFIA (27, marketing), your tent neighbour: \"I follow a wellness influencer who sells an antibiotic cream. No prescription, €15.\"",[
 C("Order and apply it.","v2_campfire",{"HP":-3,"EVID":-2,"REL_SOFIA":1},["USED_CREAM"]),
 C("\"Show me the shop.\"","v2_shop",{"REL_SOFIA":1}),
 C("\"Antibiotics need a doctor.\"","v2_campfire",{"EVID":1})],type="checkpoint",variants=[{"cond":[["flag","POSTED_RASH"]],"text":"40 replies: \"scabies\", \"measles lol\", \"bed bugs\". SOFIA (27, marketing), your tent neighbour, saw it: \"My influencer sells an antibiotic cream. No prescription, €15.\""}]),
N("v2_shop","Camp","Sofia opens the shop on her phone. Check it before the signal drops.",None,type="investigate",timer=20,
 clues=[CL("logo","EU common logo",{"CLARITY":25},["CLUE_NOLOGO"],"No EU online-pharmacy logo."),
        CL("rx","Prescription rule",{"CLARITY":30},["CLUE_RX"],"Sells a prescription-only antibiotic without prescription."),
        CL("pharm","Pharmacist name",{"CLARITY":15},None,"No pharmacist, no address."),
        CL("rev","Reviews",{"CLARITY":10},None,"200 five-star reviews, all posted the same day.")],next="v2_shop_reply",timeoutNext="v2_shop_reply"),
N("v2_shop_reply","Camp","Sofia: \"So, should I order two?\"",[
 C("\"It sells antibiotics without prescription. That's illegal and unsafe.\"","v2_campfire",{"EVID":2,"REL_SOFIA":1},["SOFIA_REPORTS"],req=[["flag","CLUE_RX"]],lock="Check how it handles prescriptions"),
 C("\"No EU pharmacy logo. Fake shop.\"","v2_campfire",{"EVID":1},["SOFIA_REPORTS"],req=[["flag","CLUE_NOLOGO"]],lock="Look for the EU logo"),
 C("\"Order it.\"","v2_campfire",{"HP":-3},["USED_CREAM"])]),
N("v2_campfire","Camp","Evening. ALEX (38, freelance designer) at the campfire: \"The medic tent is pharma-sponsored. Colloidal silver fixes everything. Here.\"",[
 C("Drink some.","v2_night",{"HP":-1,"EVID":-2,"REL_ALEX":1},["DRANK_SILVER"]),
 C("\"Show me the evidence.\"","v2_night",{"EVID":1,"REL_ALEX":1},["ALEX_DOUBTS"]),
 C("\"You're an idiot.\"","v2_night",{"ARRO":2,"REL_ALEX":-2},["ALEX_HOSTILE"])]),
N("v2_night","Night","39.5 °C. Chills. The festival app pings: \"Post your rash in the Rash Check group (2,000 campers)!\"",[
 C("Post with face and name.","v2_gran",{"PRIV":-2},["DATA_SHARED"]),
 C("Post a cropped photo, no name.","v2_gran",{"PRIV":1},["CLUE_ZONEB"]),
 C("Don't post.","v2_gran",{"PRIV":2})],variants=[{"cond":[["flag","USED_CREAM"]],"text":"Blisters where you put the cream. 39.5 °C. The festival app pings: \"Post your rash in the Rash Check group!\""}]),
N("v2_gran","Morning","A grandmother from the next camp brings aloe and an oat bath. \"In my village we always did this.\"",[
 C("\"Thank you.\" Let her help.","v2_firstaid",{"RESP":2,"HP":1}),
 C("\"That's nonsense.\"","v2_firstaid",{"ARRO":2}),
 C("\"Thank you, and I'm going to first aid too.\"","v2_firstaid",{"RESP":1,"EVID":1})]),
N("v2_firstaid","First aid","DANIEL, the volunteer, takes your temperature and calls the doctor: \"Fever plus rash means a doctor today. Six other campers have this.\" He hands you the registration tablet: \"I hate these things.\" A pre-ticked box shares your data with the festival sponsor.",[
 C("Sign as it is.","v2_queue2",{"PRIV":-2,"REL_DANIEL":1},["DATA_SHARED"]),
 C("Untick the sponsor box.","v2_queue2",{"PRIV":2,"REL_DANIEL":1}),
 C("\"I already checked online.\" Leave.","v2_queue2",{"ARRO":1,"REL_DANIEL":-1,"HP":-1})],type="checkpoint",variants=[{"cond":[["flag","DANIEL_KNOWS"]],"text":"DANIEL recognises you from the morning. \"Fever plus rash means a doctor today. Six other campers have this.\" A tablet asks for consent: a pre-ticked box shares your data with the festival sponsor."}]),
N("v2_queue2","First aid","In the queue: Alex and Sofia. Both have the rash now.",[
 C("\"Alex, get checked.\"","v2_post",{"REL_ALEX":2},req=[["noflag","ALEX_HOSTILE"]],lock="Alex won't listen after you insulted him"),
 C("\"Sofia, tell your followers not to buy that cream.\"","v2_post",{"EVID":1,"REL_SOFIA":1}),
 C("Say nothing.","v2_post")]),
N("v2_post","First aid","Sofia: \"I'm posting FESTIVAL PLAGUE to my followers.\"",[
 C("\"Post the official health advice instead.\"","v2_timed",{"EVID":1,"REL_SOFIA":1},["OFFICIAL_POST"]),
 C("\"Use my photo, it's dramatic.\"","v2_timed",{"PRIV":-2},["DATA_SHARED"]),
 C("Let her.","v2_timed",{"EVID":-1})]),
N("v2_timed","Crisis","40 °C. Your legs give way. Decide now.",[
 C("Alex: \"Leave, treat it yourself at home.\"","v2_doc",{"HP":-4},req=[["noflag","ALEX_HOSTILE"]],lock="Alex is not talking to you"),
 C("Sofia: \"More cream and sleep.\"","v2_doc",{"HP":-2},req=[["noflag","SOFIA_REPORTS"]],lock="Sofia no longer trusts the cream"),
 C("Daniel: \"Stay. The doctor is coming and we report this.\"","v2_doc",{"HP":3,"REL_DANIEL":1},["REPORTED"])],
 type="timed",timer=8,timeoutChoice={"label":"You pass out in the queue.","next":"v2_doc","effects":{"HP":-2}}),
N("v2_doc","Ending","The doctor: \"What did you put on it?\"",[
 C("Everything, the cream and the silver too.","END",{"EVID":1,"HP":1}),
 C("Hide the cream.","END",{"HP":-1}),
 C("Show the fake shop page.","END",{"EVID":1},["SHOP_REPORTED"])])],
"outcomes":HPB(("Outbreak Stopped","Antibiotics on time. 30 campers are treated early because the cases were reported."),("Hospital Trip","A night in hospital. Your festival is over, but you recover."),("Infection Spreads","Three days in hospital with an infection that spread.")),
"epilogues":[{"cond":[["ARRO",">=",5]],"title":"Alone in the Tent","text":"The neighbours stopped checking on you."},{"cond":[["flag","DATA_SHARED"]],"title":"Viral for the Wrong Reasons","text":"Your rash photo is a meme, and the sponsor emails you skin-cream ads."},{"cond":[["flag","SHOP_REPORTED"]],"title":"Shop taken down","text":"The fake pharmacy you reported goes offline a week later."}],
"fates":{"Alex":[{"cond":[["flag","ALEX_DOUBTS"]],"text":"Alex gets checked and throws the silver away."},{"cond":[["flag","ALEX_HOSTILE"]],"text":"Alex leaves the festival sick and angry."},{"cond":[],"text":"Alex keeps drinking colloidal silver."}],
 "Sofia":[{"cond":[["flag","OFFICIAL_POST"]],"text":"Sofia's post with the official advice reaches 3,000 campers."},{"cond":[["flag","SOFIA_REPORTS"]],"text":"Sofia unfollows the influencer."},{"cond":[],"text":"Sofia orders the cream for a friend."}],
 "Daniel":[{"cond":[["flag","REPORTED"]],"text":"Daniel's report helps the health authority trace the source."},{"cond":[["REL_DANIEL","<",0]],"text":"Daniel remembers you as the one who walked out."},{"cond":[],"text":"Daniel keeps volunteering."}]}})
# ---------------- V3
S.append({"id":"V3","title":"The Result","setting":"Your flat, one long weekend","hpLabel":"Your HP",
"premise":"Friday 23:04. The health portal shows your blood test: fasting glucose 118 mg/dL, in red. Your doctor is away until Monday.",
"lessons":["L1","L2","L3","L4"],"start":"v3_portal","nodes":[
N("v3_portal","Friday","The number glows red on your screen. 118 mg/dL.",[
 C("Read the portal's explanation.","v3_ai",{"EVID":1},["READ_PORTAL"]),
 C("Look up \"fasting glucose 118\" on the health-ministry site.","v3_ai",{"EVID":2},["READ_PORTAL"]),
 C("Search TikTok.","v3_ai",{"EVID":-1,"HP":-1},["PANIC"]),
 C("Screenshot it to the group chat.","v3_ai",{"PRIV":-1})],type="checkpoint"),
N("v3_ai","Friday","An ad: \"AI diagnosis in 60 seconds. Upload your lab PDF and insurance card.\"",[
 C("Upload everything.","v3_gym",{"PRIV":-2},["DATA_SHARED"]),
 C("Type the values only.","v3_gym",{"PRIV":1}),
 C("Close it. Call the medical guard line.","v3_gym",{"PRIV":2,"EVID":1,"HP":1})],variants=[{"cond":[["flag","READ_PORTAL"]],"text":"The portal says: \"100–125 mg/dL: prediabetes range. Discuss with your doctor.\" Then an ad: \"AI diagnosis in 60 seconds. Upload your lab PDF and insurance card.\""}]),
N("v3_gym","Saturday","At the gym, SOFIA (27, marketing): \"Glucose Reset capsules! My favourite influencer swears by them. I have a discount code.\"",[
 C("Order three boxes.","v3_cafe",{"HP":-2,"EVID":-2,"REL_SOFIA":1},["BOUGHT_CAPS"]),
 C("\"Let me see the label.\"","v3_label",{"REL_SOFIA":1}),
 C("Laugh at her.","v3_cafe",{"ARRO":1,"REL_SOFIA":-1})],type="checkpoint"),
N("v3_label","Saturday","Sofia shows you the product page.",None,type="investigate",timer=20,
 clues=[CL("claim","Main claim",{"CLARITY":25},["CLUE_CURE"],"\"Reverses diabetes in 30 days.\" No supplement can claim to cure a disease."),
        CL("reg","Registration number",{"CLARITY":25},["CLUE_NOREG"],"No notification number from the health ministry."),
        CL("hate","Marketing",{"CLARITY":10},None,"\"Doctors hate this!\""),
        CL("photos","Photos",{"CLARITY":10},None,"Before/after photos from a stock site.")],next="v3_label_reply",timeoutNext="v3_label_reply"),
N("v3_label_reply","Saturday","Sofia: \"Convinced?\"",[
 C("\"It claims to cure diabetes. That's a red flag.\"","v3_cafe",{"EVID":2,"REL_SOFIA":1},["SOFIA_DOUBTS"],req=[["flag","CLUE_CURE"]],lock="Read the main claim"),
 C("\"Not registered anywhere.\"","v3_cafe",{"EVID":1},["SOFIA_DOUBTS"],req=[["flag","CLUE_NOREG"]],lock="Look for a registration number"),
 C("\"Order me one.\"","v3_cafe",{"HP":-2},["BOUGHT_CAPS"])]),
N("v3_cafe","Sunday","ALEX (38, freelance designer, moderates a health forum) at a café: \"Doctors push insulin for profit. Fast 5 days and take cinnamon pills.\"",[
 C("\"OK. I'll skip Monday.\"","v3_lunch",{"HP":-2,"EVID":-2,"REL_ALEX":1},["FAST_PLAN"]),
 C("\"Can I see your sources?\"","v3_lunch",{"EVID":1,"REL_ALEX":1},["ALEX_DOUBTS"]),
 C("Walk out.","v3_lunch",{"ARRO":1,"REL_ALEX":-1},["ALEX_HOSTILE"])]),
N("v3_lunch","Sunday","Family lunch. Your aunt pours her cinnamon and bitter-melon tea. \"Your grandfather drank this every day.\"",[
 C("Drink it and listen to her story.","v3_daniel",{"RESP":2}),
 C("Lecture the family about evidence.","v3_daniel",{"ARRO":2}),
 C("Drink it, and say you'll ask the doctor Monday.","v3_daniel",{"RESP":1,"EVID":1},["UNCLE_TIP"])],variants=[{"cond":[["flag","BOUGHT_CAPS"]],"text":"Family lunch. Stomach cramps from the capsules. Your aunt pours her cinnamon and bitter-melon tea. \"Your grandfather drank this every day.\""}]),
N("v3_daniel","Sunday","Your neighbour DANIEL (48, maths teacher, type 2 diabetes for 20 years) sees you on the stairs. He shows you his paper glucose diary.",[
 C("\"How do you cope?\"","v3_share",{"REL_DANIEL":2}),
 C("\"Paper? Get an app.\"","v3_share",{"ARRO":1,"REL_DANIEL":-1}),
 C("\"Which apps do you trust?\"","v3_share",{"PRIV":1,"REL_DANIEL":1})],type="checkpoint"),
N("v3_share","Sunday","Daniel: \"Want me to come with you on Monday? I could look at your result.\"",[
 C("Show him the printout.","v3_timed",{"REL_DANIEL":1},["DANIEL_COMES"]),
 C("Forward the full PDF to his email.","v3_timed",{"PRIV":-1},["DANIEL_COMES"]),
 C("\"Thanks, I'll manage.\"","v3_timed",{})]),
N("v3_timed","Crisis","Sunday 23:00. The panic is back. You pick up the phone.",[
 C("Alex: \"Start the fast now.\"","v3_doc",{"HP":-3},["FASTED"],req=[["noflag","ALEX_HOSTILE"]],lock="You walked out on Alex"),
 C("Sofia: \"Double the capsules.\"","v3_doc",{"HP":-2},req=[["flag","BOUGHT_CAPS"]],lock="You never bought the capsules"),
 C("Daniel: \"Write down three questions. I'll come with you.\"","v3_doc",{"EVID":2,"HP":1,"REL_DANIEL":1},["QUESTIONS"],req=[["flag","DANIEL_COMES"]],lock="You turned down Daniel's help"),
 C("Close the phone and sleep.","v3_doc",{"HP":1})],type="timed",timer=8,timeoutChoice={"label":"You scroll until 3 AM.","next":"v3_doc","effects":{"HP":-1}}),
N("v3_doc","Ending","Monday. The doctor: \"Diet, activity, retest in three months. What questions do you have?\"",[
 C("Ask your written questions.","END",{"EVID":1},req=[["flag","QUESTIONS"]],lock="You didn't prepare questions"),
 C("\"Can I just take the capsules?\"","END",{"HP":-1,"EVID":-1}),
 C("\"Is my aunt's tea OK with this?\"","END",{"RESP":1,"EVID":1})],variants=[{"cond":[["flag","FASTED"]],"text":"Monday. You're dizzy from fasting. The doctor frowns: \"Don't do that again. Diet, activity, retest in three months. Questions?\""}])],
"outcomes":HPB(("Informed Patient","You leave with a clear plan and a retest date."),("Anxious Googler","You went, but you leave confused and still scrolling."),("Missed Monday","Dizzy and dehydrated, you end up in the ER instead of the doctor's office.")),
"epilogues":[{"cond":[["ARRO",">=",5]],"title":"Lonely Expert","text":"You were right about some facts and alone with all of them."},{"cond":[["flag","DATA_SHARED"]],"title":"Data for Sale","text":"An insurer offers you a \"special\" policy. A loan company too."}],
"fates":{"Alex":[{"cond":[["flag","ALEX_DOUBTS"]],"text":"Alex pins a \"check your sources\" post on his forum."},{"cond":[["flag","ALEX_HOSTILE"]],"text":"Alex writes a forum thread about you."},{"cond":[],"text":"Alex keeps recommending the 5-day fast."}],
 "Sofia":[{"cond":[["flag","SOFIA_DOUBTS"]],"text":"Sofia cancels her own order."},{"cond":[],"text":"Sofia shares her discount code again."}],
 "Daniel":[{"cond":[["flag","DANIEL_COMES"]],"text":"Daniel comes with you on Monday and lends you his diary template."},{"cond":[["REL_DANIEL","<",0]],"text":"Daniel stops saying hello on the stairs."},{"cond":[],"text":"Daniel waves from his balcony."}]}})
# ---------------- V4
S.append({"id":"V4","title":"Stuck in the Elevator","setting":"An office elevator, floors 7–8, Monday 8:55","hpLabel":"Your HP",
"premise":"Late for a job interview, you jump into the elevator. It stops between floors. Your chest tightens, your hands tingle. Three strangers are stuck with you.",
"lessons":["L1","L2","L3","L4"],"start":"v4_stop","nodes":[
N("v4_stop","Elevator","A jolt. The lights dim. Silence.",[
 C("Press the alarm.","v4_intro",{"EVID":1}),
 C("Bang the door and shout.","v4_intro",{"HP":-1,"ARRO":1}),
 C("Make a joke to break the tension.","v4_intro",{"REL_ALEX":1,"REL_SOFIA":1,"REL_DANIEL":1})],type="checkpoint"),
N("v4_intro","Elevator","SOFIA (27, marketing) is already filming. ALEX (38, freelance designer) sighs. DANIEL (48, maths teacher): \"Alarm, then we wait for the operator. That's the protocol.\" Ten minutes pass. Your chest tightens.",[
 C("Slow, steady breathing.","v4_sofia",{"HP":1}),
 C("Search \"chest pain at 28\".","v4_search",{}),
 C("Tell the others how you feel.","v4_sofia",{"REL_DANIEL":1},["TOLD_GROUP"])]),
N("v4_search","Elevator","Three results load on one bar of signal. Which do you open?",None,type="investigate",timer=15,
 clues=[CL("official","Health-service page",{"CLARITY":30,"EVID":1},["CLUE_OFFICIAL"],"Lists panic-attack signs and when to call 112."),
        CL("forum","Anxiety forum",{"CLARITY":5,"HP":-1},None,"\"Mine was a heart attack!!!\""),
        CL("reel","Influencer reel",{"CLARITY":0,"HP":-1},["PANIC"],"\"5 signs you're dying\".")],next="v4_sofia",timeoutNext="v4_sofia",timeoutFlags=["PANIC"]),
N("v4_sofia","Elevator","Sofia: \"Here, CBD anxiety drops. I buy them online.\"",[
 C("Take a dose.","v4_alex",{"HP":-2,"EVID":-2,"REL_SOFIA":1},["TOOK_DROPS"]),
 C("\"What dose? Tested by whom?\"","v4_alex",{"EVID":1,"REL_SOFIA":1}),
 C("\"Not now.\"","v4_alex",{"REL_SOFIA":-1})]),
N("v4_alex","Elevator","Alex: \"Breathe into a paper bag. And the alarm people are useless, they'll take hours.\"",[
 C("Breathe into the bag.","v4_live",{"HP":-1,"EVID":-1,"REL_ALEX":1}),
 C("\"Where did you read that?\"","v4_live",{"EVID":1,"REL_ALEX":1},["ALEX_DOUBTS"]),
 C("\"The health service says the opposite.\"","v4_live",{"EVID":2,"REL_ALEX":1},["ALEX_DOUBTS"],req=[["flag","CLUE_OFFICIAL"]],lock="Open a reliable source first"),
 C("\"You'll kill me.\"","v4_live",{"ARRO":1,"REL_ALEX":-1},["ALEX_HOSTILE"])]),
N("v4_live","Elevator","Sofia goes live: \"Stuck with a guy having a heart attack!\"",[
 C("\"Fine, keep going.\"","v4_daniel",{"PRIV":-2,"REL_SOFIA":1},["STREAMED"]),
 C("\"No face, no health details.\"","v4_daniel",{"PRIV":1,"REL_SOFIA":1}),
 C("\"Stop. Delete it.\"","v4_daniel",{"PRIV":2,"REL_SOFIA":-1})],type="checkpoint"),
N("v4_daniel","Elevator","Daniel: \"My grandmother taught me to count breaths: in four, hold four, out six. Try with me?\"",[
 C("Try it with him.","v4_op",{"RESP":2,"HP":1,"REL_DANIEL":1}),
 C("\"Old wives' tale.\"","v4_op",{"ARRO":2,"REL_DANIEL":-1}),
 C("Try it, and ask him to call 112 too.","v4_op",{"RESP":1,"EVID":1},["CALLED_112"])]),
N("v4_op","Elevator","The operator connects: \"Anyone hurt? Any medical conditions?\"",[
 C("Give only what's relevant.","v4_timed",{"PRIV":1,"EVID":1}),
 C("Read out your health-app login so they can see everything.","v4_timed",{"PRIV":-2},["DATA_SHARED"]),
 C("Refuse to answer.","v4_timed",{"HP":-1})],variants=[{"cond":[["flag","STREAMED"]],"text":"The operator connects. Sofia's live chat scrolls: \"it's anxiety lol\", \"take magnesium\", an ad. Operator: \"Any medical conditions?\""}]),
N("v4_timed","Crisis","Your breath gets short. Whose advice now?",[
 C("Alex: \"Bag breathing, ignore them.\"","v4_out",{"HP":-2},req=[["noflag","ALEX_HOSTILE"]],lock="Alex has stopped talking to you"),
 C("Sofia: \"Another dose.\"","v4_out",{"HP":-1,"PRIV":-1},req=[["flag","TOOK_DROPS"]],lock="You never took the drops"),
 C("Daniel: \"Count with me. Stay on the line.\"","v4_out",{"HP":3,"REL_DANIEL":1}),
 C("Call 112 yourself.","v4_out",{"HP":1},["CALLED_112"],req=[["noflag","CALLED_112"]],lock="112 is already on the way")],type="timed",timer=8,timeoutChoice={"label":"You freeze and hyperventilate.","next":"v4_out","effects":{"HP":-2}}),
N("v4_out","Ending","The doors open. A paramedic: \"Let's do an ECG.\" It's normal: a panic attack.",[
 C("Ask about panic-attack resources.","END",{"EVID":1}),
 C("\"So I'm fine. Forget it.\"","END",{"HP":-1}),
 C("Download the app they suggest, after checking its permissions.","END",{"PRIV":1})])],
"outcomes":HPB(("Calm in the Box","ECG fine. You leave with tools for the next panic attack."),("Shaken","An ER check and a missed interview."),("Fainted","Carried out on a stretcher.")),
"epilogues":[{"cond":[["ARRO",">=",5]],"title":"Nobody Talks to You","text":"In the lobby, the three walk away without a word."},{"cond":[["flag","STREAMED"]],"title":"Trending Patient","text":"200k views. Your interviewer saw it."},{"cond":[["flag","DATA_SHARED"]],"title":"Login exposed","text":"Your health-app password was read out on a live stream. Change it."}],
"fates":{"Alex":[{"cond":[["flag","ALEX_DOUBTS"]],"text":"Alex looks up the health-service page on the way out."},{"cond":[],"text":"Alex keeps the paper bag in his pocket."}],
 "Sofia":[{"cond":[["flag","STREAMED"]],"text":"Sofia's video trends; she gets 2k new followers."},{"cond":[],"text":"Sofia deletes the clip."}],
 "Daniel":[{"cond":[["REL_DANIEL",">=",2]],"text":"Daniel gives you his number: \"Breathe in four, hold four, out six.\""},{"cond":[],"text":"Daniel nods goodbye."}]}})
# ---------------- V5
S.append({"id":"V5","title":"Night Train","setting":"Overnight train to Milan","hpLabel":"Your brother's HP",
"premise":"You travel with your 8-year-old brother (25 kg). At 2 AM he has a high fever and vomits. The next stop with a hospital is 90 minutes away.",
"lessons":["L1","L2","L3","L4"],"start":"v5_board","nodes":[
N("v5_board","Boarding","22:30. Mum texts: \"His health card is in the bag.\" In the compartment: SOFIA (27, marketing), ALEX (38, freelance designer, going to a natural-health conference), DANIEL (48, maths teacher), and an old signora.",[
 C("Photo of the card to the family group chat.","v5_fever",{"PRIV":-1}),
 C("Keep the card in the bag.","v5_fever",{"PRIV":1}),
 C("Ask your brother how he feels.","v5_fever",{"HP":1},["NOTICED_EARLY"])],type="checkpoint"),
N("v5_fever","2 AM","Your brother is burning hot. He vomits.",[
 C("Search \"child fever\", open the first video.","v5_sofia",{"EVID":-1,"HP":-1}),
 C("Measure his temperature, give small sips of water.","v5_sofia",{"HP":1}),
 C("Wake the conductor.","v5_sofia",{"EVID":1},["CONDUCTOR"])]),
N("v5_sofia","2 AM","Sofia: \"I have an essential-oil roller and kids' paracetamol from an online shop.\"",[
 C("Use both.","v5_alex",{"HP":-3,"EVID":-2,"REL_SOFIA":1},["GAVE_TABLETS"]),
 C("\"Let me check the box.\"","v5_dose",{"REL_SOFIA":1}),
 C("Refuse rudely.","v5_alex",{"ARRO":1,"REL_SOFIA":-1})],type="checkpoint"),
N("v5_dose","2 AM","Dose check. He weighs 25 kg.",None,type="investigate",timer=20,
 clues=[CL("mg","Strength per tablet",{"CLARITY":25},["CLUE_MG"],"500 mg per tablet: an adult strength."),
        CL("table","Weight table",{"CLARITY":25},["CLUE_DOSE"],"About 15 mg/kg: roughly 375 mg for him. Half an adult tablet is not precise."),
        CL("approval","Country of approval",{"CLARITY":20},["CLUE_UNAPPROVED"],"Brand not approved in the EU."),
        CL("oil","Oil label",{"CLARITY":10},None,"\"Not for children under 10.\"")],next="v5_dose_reply",timeoutNext="v5_dose_reply"),
N("v5_dose_reply","2 AM","Sofia waits, tablet in hand.",[
 C("\"Adult strength, unapproved brand. No.\"","v5_alex",{"EVID":2,"REL_SOFIA":1},["SOFIA_LEARNS"],req=[["flag","CLUE_UNAPPROVED"]],lock="Check where it's approved"),
 C("\"We need a children's dose by weight.\"","v5_alex",{"EVID":1},["NEED_DOSE"],req=[["flag","CLUE_DOSE"]],lock="Read the weight table"),
 C("Give half a tablet.","v5_alex",{"HP":-2},["GAVE_TABLETS"])]),
N("v5_alex","2:30 AM","Alex: \"Fever is natural. Meds, and vaccines, did this to kids.\"",[
 C("Wait it out.","v5_mum",{"HP":-2,"REL_ALEX":1}),
 C("\"What's your source?\"","v5_mum",{"EVID":1,"REL_ALEX":1},["ALEX_DOUBTS"]),
 C("Mock him.","v5_mum",{"ARRO":2,"REL_ALEX":-2},["ALEX_HOSTILE"])]),
N("v5_mum","2:40 AM","Mum calls: \"Send a photo of him to my friend's paediatric WhatsApp group.\"",[
 C("Photo with his face and name.","v5_signora",{"PRIV":-2},["DATA_SHARED"]),
 C("Only temperature, weight and symptoms.","v5_signora",{"PRIV":1,"EVID":1}),
 C("Call the paediatric emergency line instead.","v5_signora",{"EVID":1},["CALLED_LINE"])]),
N("v5_signora","3 AM","The old signora: \"Wet socks, and a lullaby from my village. It always worked on my grandchildren.\"",[
 C("\"Thank you.\" Let her help.","v5_daniel",{"RESP":2,"HP":1}),
 C("\"Medieval stuff.\"","v5_daniel",{"ARRO":2}),
 C("\"Thank you, and he'll get the right dose too.\"","v5_daniel",{"RESP":1,"EVID":1})],variants=[{"cond":[["flag","GAVE_TABLETS"]],"text":"Your brother is drowsy and vomits again. The old signora: \"Wet socks, and a lullaby from my village.\""}]),
N("v5_daniel","3:10 AM","Daniel, who leads school trips, opens his first-aid kit: thermometer, children's paracetamol syrup, a notebook. \"Let's dose by weight and write down the times.\"",[
 C("Calculate it together.","v5_timed",{"EVID":1,"HP":1,"REL_DANIEL":2},["RIGHT_DOSE"]),
 C("Ignore the dose.","v5_timed",{"HP":-1}),
 C("\"I'll use an app.\"","v5_timed",{"REL_DANIEL":-1})],type="checkpoint"),
N("v5_timed","Crisis","40 °C. He's hard to wake. Bologna in 10 minutes.",[
 C("Alex: \"No meds. Hospitals overreact.\"","v5_platform",{"HP":-2},req=[["noflag","ALEX_HOSTILE"]],lock="Alex won't speak to you"),
 C("Sofia: \"More tablets, let him sleep.\"","v5_platform",{"HP":-3},req=[["noflag","SOFIA_LEARNS"]],lock="Sofia put the tablets away"),
 C("Daniel: \"Get off at Bologna. I'll call ahead.\"","v5_platform",{"HP":3,"REL_DANIEL":1},["GOT_OFF"])],type="timed",timer=8,timeoutChoice={"label":"The doors close. You stay on the train.","next":"v5_platform","effects":{"HP":-2}}),
N("v5_platform","Ending","A paramedic: \"What did he take, and when?\"",[
 C("Give the exact list with times.","END",{"EVID":1},req=[["flag","RIGHT_DOSE"]],lock="Nobody wrote the times down"),
 C("\"Some tablets from a lady.\"","END",{"EVID":-1}),
 C("Hand over Sofia's box.","END",{"EVID":1})])],
"outcomes":HPB(("Safe Morning","Fluids and the right dose. He's home by noon."),("Hospital in Bologna","One night on the children's ward."),("Paediatric ICU","Severe dehydration. He will recover, slowly.")),
"epilogues":[{"cond":[["ARRO",">=",5]],"title":"Silent Compartment","text":"Nobody spoke to you for the rest of the night."},{"cond":[["flag","DATA_SHARED"]],"title":"Viral Brother","text":"His photo travels from the WhatsApp group to strangers' phones."}],
"fates":{"Alex":[{"cond":[["flag","ALEX_DOUBTS"]],"text":"Alex skips one talk at his conference."},{"cond":[],"text":"Alex tells the story as proof that fevers are natural."}],
 "Sofia":[{"cond":[["flag","SOFIA_LEARNS"]],"text":"Sofia posts a dose-by-weight explainer, no names."},{"cond":[],"text":"Sofia recommends the online tablets to a friend."}],
 "Daniel":[{"cond":[["REL_DANIEL",">=",2]],"text":"Daniel sends a photo of his dosing notebook page \"for next time\"."},{"cond":[],"text":"Daniel gets off in Milan with a wave."}]}})
DEBRIEF={
"V1":[[[["flag","TOOK_LOOSE_PILLS"]],"You swallowed an unlabelled pill. Safer: only take medicines with a box, a name and a leaflet."],
[[["flag","TOOK_GUMMIES"]],"The gummies held a stimulant. Safer: check ingredients and the authorisation number, and ask a pharmacist."],
[[["noflag","ALEX_DOUBTS"]],"The forum post was sold by its author. Safer: check who wrote it, what evidence, how recent, who profits."],
[[["flag","DATA_SHARED"]],"HealthPal got your ID and records. Safer: grant only the permissions an app really needs."],
[[["flag","STREAMED"]],"Your emergency went live. Safer: you can always say no to being filmed."],
[[["noflag","CALLED_118"]],"Blurred vision and very high blood pressure are an emergency. Safer: call 118 at once."],
[[],"Stopping a prescribed medicine after a video is risky. Safer: talk to your doctor or pharmacist before stopping."]],
"V2":[[[["flag","USED_CREAM"]],"Antibiotics bought without prescription can hide an infection and breed resistance. Safer: a doctor first."],
[[["flag","DRANK_SILVER"]],"Colloidal silver has no proven benefit and can harm. Safer: ask for the evidence before you try it."],
[[["flag","DATA_SHARED"]],"Your face and health ended up public or with a sponsor. Safer: untick pre-ticked boxes and share without names."],
[[],"Fever plus a spreading rash, in a group, needs a doctor the same day."]],
"V3":[[[["flag","DATA_SHARED"]],"An unknown AI site got your lab results and insurance card. Safer: ask your doctor, share values only if needed."],
[[["flag","BOUGHT_CAPS"]],"No supplement can cure diabetes. Safer: be wary of any product that promises to cure a disease."],
[[["flag","FAST_PLAN"]],"Skipping the appointment for a forum plan delays real care. Safer: keep the appointment and bring questions."],
[[],"118 mg/dL fasting is prediabetes, not an emergency: diet, activity and a retest usually come first."]],
"V4":[[[["flag","TOOK_DROPS"]],"Unlabelled CBD drops have an unknown dose. Safer: don't take medicines from strangers in a crisis."],
[[["flag","STREAMED"]],"Your health moment went live. Safer: ask for no face and no health details."],
[[["flag","DATA_SHARED"]],"Reading out a login exposes your whole record. Safer: give the operator only the relevant facts."],
[[],"Chest tightness should always be checked, but slow breathing and calling for help are the right first steps."]],
"V5":[[[["flag","GAVE_TABLETS"]],"An adult-strength, unapproved tablet is unsafe for a child. Safer: children's medicine dosed by weight, from a pharmacy."],
[[["flag","DATA_SHARED"]],"His face and name left the family. Safer: share symptoms, not identity."],
[[["noflag","GOT_OFF"]],"A child who is hard to wake needs care now. Safer: get off at the next station with a hospital, or call 112."],
[[],"In a child's fever, write down what was given and when: it is the most useful thing for the paramedic."]]}
for sc in S: sc["debrief"]=[{"cond":c,"text":t} for c,t in DEBRIEF[sc["id"]]]
data={"version":"3.1","game":"eHealth first-person story game","vars":{"HP":10,"EVID":0,"PRIV":0,"RESP":0,"ARRO":0,"CLARITY":0,"REL_ALEX":0,"REL_SOFIA":0,"REL_DANIEL":0},
"lessons":{"L1":"Don't rely on unvetted online or social-media health information","L2":"Don't buy unvalidated medicines from social media","L3":"Protect your medical records and health data","L4":"Respect traditions, then check the evidence"},
"rules":{"debrief":"show every debrief line whose cond holds, as the safer action for each mistake","choice.req":"all conditions must hold, else the choice is shown locked with lockHint","cond":"[var, op, value] or [\"flag\"|\"noflag\", NAME]; empty list = always","outcome":"first outcome whose cond holds (HP bands)","epilogues":"every epilogue whose cond holds","fates":"first matching fate per NPC","timed":"if timer runs out, timeoutChoice applies","investigate":"player taps clues until timer ends or presses Continue; each clue applies effects once; timeoutFlags set if timer ran out"},
"scenarios":S}
# validate
for s in S:
    ids={n["id"] for n in s["nodes"]}
    for n in s["nodes"]:
        nx=[c["next"] for c in n.get("choices",[])]+[n.get("next"),n.get("timeoutNext"),(n.get("timeoutChoice") or {}).get("next")]
        for x in nx:
            if x and x!="END" and x not in ids: print("BAD",s["id"],n["id"],x)
    print(s["id"],len(s["nodes"]),"nodes")
json.dump(data,open("/home/user/v3/stories.json","w"),ensure_ascii=False,indent=1)
