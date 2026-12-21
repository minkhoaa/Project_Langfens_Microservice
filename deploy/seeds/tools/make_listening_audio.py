#!/usr/bin/env python3
"""Synthesise the original Langfens Listening practice audio (espeak-ng + ffmpeg).

Each SCRIPTS entry holds one section as per-speaker lines. Line = (speaker, text[, say]):
`text` is the transcript shown to learners, `say` (optional) is what espeak reads
(spelled-out names, phone numbers). Every line is rendered with its own voice, joined with
0.6 s of silence, loudness-normalised and encoded as mono 22.05 kHz ~48 kbps MP3.

Usage:
  python3 make_listening_audio.py [--out DIR] [--only KEY ...] [--list]
  python3 make_listening_audio.py --transcript KEY      # markdown used in TranscriptMd
Needs: espeak-ng, ffmpeg (ffprobe to verify). Stdlib + subprocess only.
"""
import argparse, os, subprocess, sys, tempfile, wave
from pathlib import Path

PAUSE_S = 0.6           # silence between lines
LEAD_TAIL_S = 0.5       # silence at the very start / end
RATE = 22050            # espeak-ng native rate, kept for the MP3

DEFAULT_OUT = Path(os.environ.get(
    "LISTENING_AUDIO_OUT",
    Path(__file__).resolve().parents[3].parent / "langfens-fe-app" / "public" / "media" / "audio"))

# ---------------------------------------------------------------------------------------------
# speaker -> (espeak voice, words-per-minute, pitch)
# ---------------------------------------------------------------------------------------------
V_GB_M, V_GB_F = ("en-gb+m3", 150, 50), ("en-gb+f4", 155, 55)
V_US_F, V_US_M = ("en-us+f3", 155, 55), ("en-us+m4", 150, 45)
V_SC_F = ("en-gb-scotland+f2", 148, 55)
V_RP_M = ("en-gb+m6", 145, 45)

SCRIPTS = {}


def add(key, file, title, voices, lines):
    SCRIPTS[key] = dict(file=file, title=title, voices=voices, lines=lines)


# --------------------------------------------------------------------------- practice part 1
add("p1", "listening-part1-campus-bike-hire.mp3", "Part 1: Campus Cycle Hub",
    {"Maria": V_GB_F, "Daniel": V_GB_M}, [
    ("Maria", "Good morning, Campus Cycle Hub, Maria speaking. How can I help?"),
    ("Daniel", "Hi, I'd like to hire a bike for the summer term, please. I've just moved here, and the bus into campus is really expensive."),
    ("Maria", "Of course. I'll register you now. Can I take your surname first?"),
    ("Daniel", "It's Kowalczyk."),
    ("Maria", "Sorry, could you spell that for me?"),
    ("Daniel", "Sure. K-O-W-A-L-C-Z-Y-K.", "Sure. K. O. W. A. L. C. Z. Y. K."),
    ("Maria", "Thank you. And a contact number?"),
    ("Daniel", "It's 07700 900 142.", "It's oh seven seven double oh, nine double oh, one four two."),
    ("Maria", "Great. What kind of bike are you after? We have mountain bikes, road bikes and folding bikes."),
    ("Daniel", "I was thinking of a mountain bike, because of the hills around here. Actually, no, hang on. I'll be taking it on the train at weekends to visit my sister, so a folding bike would be better."),
    ("Maria", "Good thinking. Folding bikes are allowed on all trains. And when would you like to start?"),
    ("Daniel", "Could I collect it on Monday the ninth of June?"),
    ("Maria", "I'm afraid we're closed that Monday for stocktaking. Would Tuesday the tenth suit you?"),
    ("Daniel", "Yes, that's fine."),
    ("Maria", "And how long do you want to hire it for? Most students take it for a whole term, which is twelve weeks."),
    ("Daniel", "That's longer than I need. I'm only here until the middle of July, so about six weeks."),
    ("Maria", "Six weeks, no problem. The standard rate is eleven pounds a week, but students get a discount, so you'll pay eight pounds fifty a week."),
    ("Daniel", "That's great."),
    ("Maria", "We also take a deposit. It used to be thirty pounds, but it went up in January, so it's forty pounds now. You get it back when you return the bike in good condition."),
    ("Daniel", "Okay. And where do I collect the bike from?"),
    ("Maria", "From the Cycle Hub itself. We're in the small brick building behind the Sports Hall. Lots of people think we're behind the library, but we aren't."),
    ("Daniel", "Is there anything I need to bring with me?"),
    ("Maria", "Your student card, and a recent utility bill, such as gas or electricity, as proof of your address."),
    ("Daniel", "And what happens if the bike gets damaged?"),
    ("Maria", "Just tell us within twenty-four hours. Small repairs are free as long as you report them. If you don't tell us, we would have to charge you."),
    ("Daniel", "Okay, that's clear. Thanks very much."),
    ("Maria", "You're welcome. See you on the tenth."),
])

# --------------------------------------------------------------------------- practice part 2
add("p2", "listening-part2-maritime-museum-tour.mp3", "Part 2: Harbourside Maritime Museum",
    {"Fiona": V_SC_F}, [
    ("Fiona", "Good morning, everyone, and welcome to the Harbourside Maritime Museum. My name's Fiona, and I'll give you a short orientation before you explore on your own. Please look at the plan of the ground floor in front of you."),
    ("Fiona", "We'll start at the main entrance, at the bottom of the plan. Straight ahead of you is the reception desk, where you can pick up audio guides. Immediately on your left as you come in, you'll find the cloakroom and lockers. Large bags aren't allowed in the galleries, so please leave them there."),
    ("Fiona", "Now, if you walk up the central hall, past the main staircase, you'll come to the Lifeboat Hall. It's the biggest room in the museum, on your right, and it's where you can see our two restored rescue boats. It's directly opposite the Navigation Room, which is on the left-hand side of the hall."),
    ("Fiona", "Children usually head straight for the Discovery Room. It's at the far end of the left-hand side, beyond the Navigation Room, in the north-west corner of the building. It's open to families all day, and there are costumes to try on."),
    ("Fiona", "If you'd like a drink, the café is in the north-east corner, overlooking the harbour. There's also a small terrace outside, but that's closed at the moment because of repairs, so please don't try to go out there."),
    ("Fiona", "The gift shop used to be next to the cloakroom, but it moved last year. You'll now find it on the other side of the entrance hall, to the right as you walk in, so you pass it on your way out. And at the very top of the central hall, there's a temporary exhibition about photographs of ports in the nineteen fifties."),
    ("Fiona", "We run three special events every week. The harbour history talk takes place on Tuesdays. The knot-tying workshop used to be on Thursdays, but because of school visits it's now on Saturday mornings. And our lantern tour, which is the most popular, runs on Thursday evenings. The museum opens late on Sundays, but there are no events that day."),
    ("Fiona", "A few practical points. Adult tickets cost eleven pounds. If you're coming as a family, with two adults and up to three children, the family ticket is twenty-eight pounds. Audio guides are normally three pounds, but they're free with a family ticket."),
    ("Fiona", "You're welcome to take photographs almost everywhere. The only exception is the Navigation Room, because the original charts there are damaged by flash. Everywhere else, please feel free. Enjoy your visit."),
])

# --------------------------------------------------------------------------- practice part 3
add("p3", "listening-part3-community-garden-project.mp3", "Part 3: Community garden research project",
    {"Dr Hughes": V_GB_M, "Aisha": V_US_F, "Marcus": V_US_M}, [
    ("Dr Hughes", "Come in, both of you. I've read your outline for the community garden project. Tell me how it's going."),
    ("Aisha", "Quite well, thanks, Dr Hughes. We chose the Elm Street garden because my cousin volunteers there, so we already know the manager."),
    ("Marcus", "And I wanted to do a survey rather than interviews. I'd rather work with numbers than transcripts. I'm much more confident with statistics."),
    ("Aisha", "I think people are more honest on paper, too, but that's not why Marcus chose it."),
    ("Dr Hughes", "Fine. Now, your draft questionnaire has twenty-two questions. A couple of them are a bit leading, but that's easily fixed. The real problem is the length. Passers-by will give up. Aim for no more than twelve."),
    ("Marcus", "Okay, we can cut it down. How many responses should we aim for? We thought a hundred."),
    ("Dr Hughes", "That's ambitious for two people in one month. Fifty is realistic, and it's enough for basic comparisons."),
    ("Marcus", "What about thirty? That would be much quicker."),
    ("Dr Hughes", "Thirty is too few if you want to compare age groups. Aim for fifty."),
    ("Aisha", "We could hand the questionnaires out on Saturday mornings, when the garden is busiest."),
    ("Dr Hughes", "Sensible. But you'll only reach people who already visit. What about the neighbours who don't?"),
    ("Aisha", "Posters in the library, maybe?"),
    ("Dr Hughes", "Not many people who live nearby use that library, I'd say."),
    ("Marcus", "We could post a link on the residents' web page instead."),
    ("Dr Hughes", "That works. You'll still need to mention the limits of your sample in the report, though."),
    ("Aisha", "What should go in the methods section?"),
    ("Dr Hughes", "Explain how you piloted the questionnaire on a small group first. And describe how you got consent and kept the answers anonymous. Don't paste in raw data. That goes in the appendix, if it goes in at all."),
    ("Marcus", "Right. Shall we split up the jobs? I'll redraft the questionnaire, if you like. I think I can word the questions more precisely."),
    ("Aisha", "Good. And I'll contact the garden manager, Mr Patel, since I know him."),
    ("Marcus", "We'll both type the responses into the spreadsheet, half each."),
    ("Aisha", "And Marcus is better at design, so he can make the slides for the presentation."),
    ("Marcus", "Fine by me."),
    ("Dr Hughes", "One last thing. Remember the presentation itself is fifteen minutes, with five more for questions. Last year it was twenty, but that has changed."),
    ("Aisha", "Fifteen minutes. Thank you, Dr Hughes."),
])

# --------------------------------------------------------------------------- practice part 4
add("p4", "listening-part4-marine-bioplastics-lecture.mp3", "Part 4: Bioplastics from seaweed",
    {"Lecturer": V_RP_M}, [
    ("Lecturer", "Good morning. Today I'm going to talk about bioplastics made from seaweed, and why some researchers believe they could replace part of the plastic we throw away. Let me begin with three reasons for the growing interest."),
    ("Lecturer", "First, seaweed needs no farmland, no fertiliser and no fresh water. Second, it grows extremely quickly. Most farmed species grow about ten centimetres a day, but giant kelp can reach fifty centimetres a day in the right conditions. Third, while it grows, seaweed takes in carbon dioxide from the water, so a seaweed farm actually helps to reduce emissions."),
    ("Lecturer", "Three species are attracting most attention. The first is kelp, which grows in the cold waters of the North Atlantic. Kelp makes strong films, in fact the strongest of the three, which is why packaging companies are interested in it. The second is red algae. It was first developed in Japan, but it is grown mainly in Indonesia. When you heat it, it forms a gel, which can be used to make thin, edible food wrappers. The third is sea lettuce. It's usually grown near fish farms, because it absorbs the excess nitrogen in the water, which would otherwise cause harmful algal blooms. So here, the plastic is almost a by-product of cleaning the water."),
    ("Lecturer", "Now, how do you turn seaweed into a plastic film? The process is surprisingly simple. After harvesting, the seaweed is washed in fresh water to remove salt and sand. It's then dried in the sun, which takes about two days. Next, the dried seaweed is ground into a fine powder. The powder is mixed with glycerol, which makes the final film flexible. Finally, the mixture is heated and cast into thin sheets, which are left to cool."),
    ("Lecturer", "Of course, there are challenges. The main weakness is that seaweed film absorbs water very easily, so it isn't suitable for wet foods yet. Second, cost. At the moment, seaweed bioplastic costs about four times as much as ordinary plastic. A few years ago it was six times as much, so we're making progress. Third, supply. To keep costs down, some researchers are collecting seaweed that has washed up on beaches, which would otherwise be sent to landfill."),
    ("Lecturer", "I'll stop there. For next week, please read the two articles on the course page, and think about which of these three challenges is the hardest to solve."),
])

# --------------------------------------------------------------------------- full mock part 1
add("fm1", "listening-full-mock-part1-flat-rental-enquiry.mp3", "Part 1: Bayview Lettings enquiry",
    {"Helen": V_GB_F, "Caller": V_US_M}, [
    ("Helen", "Good afternoon, Bayview Lettings, Helen speaking."),
    ("Caller", "Hello. I'm calling about renting a flat. I'm joining the university in September as a visiting researcher, and I need somewhere for the academic year."),
    ("Helen", "Certainly. Let me take a few details. Could I have your surname, please?"),
    ("Caller", "It's Lindqvist."),
    ("Helen", "How do you spell that?"),
    ("Caller", "L-I-N-D-Q-V-I-S-T.", "L. I. N. D. Q. V. I. S. T."),
    ("Helen", "Thank you, Mr Lindqvist. Which part of town would you prefer?"),
    ("Caller", "I was looking at Northgate, because it's next to the campus, but a colleague warned me it's very noisy at night, with all the student bars. So somewhere quieter, like Millbrook."),
    ("Helen", "Millbrook is lovely, and there's a direct bus to the university every ten minutes. And how many bedrooms would you like?"),
    ("Caller", "Just one, I think. Actually, my partner is planning to join me from October, so we'd better have two."),
    ("Helen", "Two bedrooms, noted. What's your budget per month?"),
    ("Caller", "I was thinking of about eight hundred pounds, but I could go up to eight hundred and fifty if the flat is furnished."),
    ("Helen", "Most of our Millbrook flats are furnished, so I'll put down eight hundred and fifty as your maximum. When would you like to move in?"),
    ("Caller", "On the first of September. Oh, wait, my flight doesn't arrive until the second, so the third, please."),
    ("Helen", "The third of September. And for how long?"),
    ("Caller", "My contract runs for ten months, until the end of June."),
    ("Helen", "Ten months, then. Our standard tenancy is twelve, but we can offer a shorter one to academic visitors. Now, the rent covers heating and internet. You would pay for electricity and water separately."),
    ("Caller", "That's fine. Can I see one soon?"),
    ("Helen", "I have a two-bedroom flat on Cedar Road. I could show you on Wednesday, but the landlord isn't available then. How about Thursday at four thirty?"),
    ("Caller", "Thursday is fine."),
    ("Helen", "Please bring your passport, and a reference letter from your department at the university. We don't need a reference from your previous landlord."),
    ("Caller", "Great. One last thing. Is there parking?"),
    ("Helen", "There's no free parking, but a residents' permit costs sixty pounds a year. In Northgate it's a hundred and twenty, so Millbrook is much better value. Some flats also have a garage, but those cost extra."),
    ("Caller", "Thank you, that's very helpful."),
    ("Helen", "My pleasure. I'll see you on Thursday."),
])

# --------------------------------------------------------------------------- full mock part 2
add("fm2", "listening-full-mock-part2-country-park-orientation.mp3", "Part 2: Hollybrook Country Park",
    {"Ranger": V_RP_M}, [
    ("Ranger", "Hello, everyone, and welcome to Hollybrook Country Park. I'm Tom, one of the volunteer rangers, and I'll tell you what's where before you set off. Please look at the map on the board."),
    ("Ranger", "We're standing at the visitor centre, by the main gate at the bottom of the map. The car park is just to the left of it. If you've come by car, parking costs four pounds for the day, but it's free after five in the evening."),
    ("Ranger", "From here, take the main path north towards the lake. When you reach the water, turn right and follow the Lake Path. The first place you come to is the Boathouse, on the south-east shore, where you can hire rowing boats. Carry on round the lake and you reach the Picnic Meadow, a large open space on the east side. There are tables there, and it's a good place for children to run around."),
    ("Ranger", "Further round, in the north-east corner, is the start of the Sculpture Trail. At the top of the lake, directly north, is the Walled Garden. It was built in Victorian times and it's well worth a visit, especially in spring. Beyond it, in the north-west corner, you'll find the reed beds and the bird hide. It's a very quiet spot, so please keep your voices down."),
    ("Ranger", "On the west shore, you'll see the Old Orchard. I'm afraid that's closed this year while we replant it. And if you've come with young children, the Adventure Playground is in the south-west, just beyond the car park, so it's the quickest place to reach from your car. The small island in the middle of the lake is a nesting site, so nobody is allowed to land there."),
    ("Ranger", "Now a few details about costs. Using the picnic tables is free. The rowing boats are charged by the hour, at six pounds an hour. The bird hide is free for everyone, but if you'd like to join a guided bird walk with one of our rangers, you must book in advance at the visitor centre. They're very popular."),
    ("Ranger", "In summer, the park gates close at eight in the evening. In winter, they close at four. The swans usually return to the lake in October, so if you come then, bring some bread. Actually, please don't feed them bread. We sell proper duck food at the visitor centre. Thank you, and enjoy the park."),
])

# --------------------------------------------------------------------------- full mock part 3
add("fm3", "listening-full-mock-part3-sleep-study-report.mp3", "Part 3: Sleep and study research report",
    {"Ms Caldwell": V_GB_F, "Ravi": V_GB_M, "Lena": V_US_F}, [
    ("Ms Caldwell", "Hello, Ravi, hello, Lena. So, tell me about your sleep project. What got you started?"),
    ("Ravi", "Originally it was Lena's idea. She kept nodding off in her nine o'clock lectures."),
    ("Lena", "That's not quite true, Ravi. Well, it is true, but what really got me thinking was a newspaper article saying that students in our year sleep about five hours a night. We wanted to see if that's true here."),
    ("Ms Caldwell", "A good reason. Now, my main concern is your sample. At the moment, everyone who has answered your questionnaire is studying psychology."),
    ("Ravi", "Yes, they're the people we know. We posted it in our course group."),
    ("Ms Caldwell", "You need students from other courses too, otherwise you can't claim anything about the whole year group."),
    ("Lena", "We'd like to use wristbands that track sleep, because diaries aren't very reliable."),
    ("Ms Caldwell", "Wristbands would give you better data, but they're too expensive for a large sample. A diary is fine, as long as you mention the weakness in your report."),
    ("Ravi", "We've had two problems finding participants. Some lecturers won't give us ten minutes at the end of a class."),
    ("Lena", "And we have no money to offer a prize or a voucher, which makes it hard to persuade people."),
    ("Ms Caldwell", "Those are common problems. Ethics approval is not a problem, by the way. I've already checked, and it will be quick. Now, let's go through your timetable."),
    ("Ravi", "We'll test the questionnaire on a few friends next week. That's week two, isn't it?"),
    ("Ms Caldwell", "Week two is this week. Next week is week three, so the pilot will be in week three."),
    ("Lena", "Then we'll start collecting the real data in week four, and we should finish in week five."),
    ("Ravi", "We'll analyse the results in week six."),
    ("Ms Caldwell", "Good. And the practice run of your presentation?"),
    ("Lena", "Is that in week ten, when we present?"),
    ("Ms Caldwell", "No, week ten is the real presentation. The practice session is in week eight, with me, in the seminar room."),
    ("Ravi", "Got it. What about the report itself?"),
    ("Ms Caldwell", "It's three thousand words. It was two and a half thousand last year, but it has been increased. The full questionnaire goes in the appendix, not in the main text."),
    ("Lena", "Thank you, that's really clear."),
])

# --------------------------------------------------------------------------- full mock part 4
add("fm4", "listening-full-mock-part4-urban-acoustics-lecture.mp3", "Part 4: Urban acoustics",
    {"Lecturer": V_US_M}, [
    ("Lecturer", "Good afternoon. In today's lecture I want to look at urban acoustics, that is, how we measure, predict and manage noise in cities. Noise is measured in decibels, and the scale is logarithmic, which means that a small change in the number represents a large change in energy. As a rule of thumb, listeners perceive a reduction of ten decibels as a halving of the loudness. Many people assume it's five, but the figure is ten."),
    ("Lecturer", "Let's begin with road traffic, which is the main source of noise in most cities. The most common solution is the noise barrier. The diagram on your handout shows a cross-section of one design used on motorways in northern Europe. Older barriers were solid concrete walls, but these reflect noise back across the road, so they are rarely built now. Some towns use transparent glass screens so that drivers can see the view, but they're not part of this design."),
    ("Lecturer", "Starting at the base, you can see the bank of earth, which is covered with grass. It's cheap, because the soil is usually left over from building the road itself. On top of it sits a screen, and the face of the screen that looks onto the road is covered in absorbent panels. These are made of porous material, so rather than bouncing the noise back, they soak it up. The very top of the screen is angled towards the road. Engineers do this to reduce the sound that travels over the top. And finally, on the residential side, you'll often see a thick hedge. Hedges look nice, and residents like them, but their real effect on the noise is tiny, which is why we call this an aesthetic measure rather than an acoustic one."),
    ("Lecturer", "The next topic is road surfaces. Several cities have laid quiet road surfaces which contain recycled rubber from old tyres. These can reduce tyre noise by up to six decibels, which is noticeable, though it costs more than ordinary asphalt."),
    ("Lecturer", "What are the limits for housing? In this country, the guideline is fifty-five decibels during the day. At night it is lower, at forty-five decibels, because sleep is easily disturbed."),
    ("Lecturer", "Noise isn't just physical, though. A study in the town of Riverton found that people who could see trees from their windows were less annoyed by traffic noise, even though the measured level was exactly the same. So greenery has a psychological effect, even if it doesn't absorb much sound."),
    ("Lecturer", "To plan all this, cities now produce noise maps. Instead of sending a technician with a meter, they attach small sensors to lampposts, which record the level every minute. This costs a fraction of the old method."),
    ("Lecturer", "Finally, citizen science. Our own city has an app called Quiet City, where residents can report noise problems. It was originally called Noise Alert, but the name was changed last year. The reports are added to the sensor data, and together they show the council where to act first. Thank you for listening."),
])


# ---------------------------------------------------------------------------------------------
def transcript_md(key):
    s = SCRIPTS[key]
    single = len(s["voices"]) == 1
    out = []
    for i, (spk, text, *_) in enumerate(s["lines"]):
        out.append(text if single and i else f"**{spk}:** {text}")
    return "\n\n".join(out)


def _run(cmd):
    subprocess.run(cmd, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)


def _silence(w, seconds):
    w.writeframes(b"\x00\x00" * int(RATE * seconds))


def render(key, out_dir):
    s = SCRIPTS[key]
    out = Path(out_dir) / s["file"]
    out.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        joined = Path(tmp) / "all.wav"
        with wave.open(str(joined), "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
            _silence(w, LEAD_TAIL_S)
            for i, (spk, text, *rest) in enumerate(s["lines"]):
                voice, wpm, pitch = s["voices"][spk]
                line = Path(tmp) / f"l{i}.wav"
                _run(["espeak-ng", "-v", voice, "-s", str(wpm), "-p", str(pitch), "-w", str(line), rest[0] if rest else text])
                with wave.open(str(line)) as r:
                    assert (r.getframerate(), r.getnchannels(), r.getsampwidth()) == (RATE, 1, 2)
                    w.writeframes(r.readframes(r.getnframes()))
                _silence(w, PAUSE_S)
            _silence(w, LEAD_TAIL_S - PAUSE_S if LEAD_TAIL_S > PAUSE_S else 0)
        _run(["ffmpeg", "-y", "-v", "error", "-i", str(joined),
              "-af", "loudnorm=I=-16:TP=-1.5:LRA=11", "-ac", "1", "-ar", str(RATE),
              "-c:a", "libmp3lame", "-b:a", "48k", str(out)])
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--out", default=str(DEFAULT_OUT))
    ap.add_argument("--only", nargs="*", choices=sorted(SCRIPTS))
    ap.add_argument("--list", action="store_true")
    ap.add_argument("--transcript", choices=sorted(SCRIPTS))
    a = ap.parse_args()
    if a.transcript:
        print(transcript_md(a.transcript)); return
    if a.list:
        for k, s in SCRIPTS.items():
            print(k, s["file"], sum(len(l[1].split()) for l in s["lines"]), "words")
        return
    for k in a.only or SCRIPTS:
        print("rendering", render(k, a.out), file=sys.stderr)


if __name__ == "__main__":
    main()
