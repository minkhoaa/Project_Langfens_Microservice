-- =============================================================================
-- Clean-Room Courses & Lessons Seed (6 courses x 4 lessons = 24 lessons)
-- Target DB: course-db. lesson."QuizExamId" is a plain uuid (no FK, cross-database reference).
-- Lesson Markdown is original; dollar-quoted so no escaping is required.
-- =============================================================================

BEGIN;

INSERT INTO course ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "CreatedAt", "UpdatedAt") VALUES
('30000000-0000-4000-8000-000000000001', 'intro-ielts-reading', 'IELTS Academic Reading Foundations', 'Master skimming, scanning, True/False/Not Given, and Summary Completion with clean original passages.', 'IELTS', 'B1', 'PUBLISHED', NOW(), NOW()),
('30000000-0000-4000-8000-000000000002', 'ielts-listening-note-taking', 'IELTS Listening & Note-Taking Mastery', 'Develop distractor awareness, signpost tracking, and spelling precision across Sections 1–4.', 'IELTS', 'B2', 'PUBLISHED', NOW(), NOW()),
('30000000-0000-4000-8000-000000000003', 'ielts-writing-blueprint', 'IELTS Writing Task 1 & 2 Blueprint', 'Structure Task 1 data comparisons and Task 2 cohesive arguments aligned with official Band Descriptors.', 'IELTS', 'B2', 'PUBLISHED', NOW(), NOW()),
('30000000-0000-4000-8000-000000000004', 'ielts-speaking-fluency-lab', 'IELTS Speaking Fluency & Pronunciation Lab', 'Practice Part 1–3 discourse extension, connected speech, and segmental clarity with acoustic feedback.', 'IELTS', 'B1', 'PUBLISHED', NOW(), NOW()),
('30000000-0000-4000-8000-000000000005', 'ielts-grammar-accuracy-band-7', 'IELTS Grammar for Band 7+ Accuracy', 'Eliminate high-frequency Band 6 grammar slips and build natural complex clauses, accurate tense control, and precise academic cohesion for IELTS Writing and Speaking.', 'GRAMMAR', 'B2', 'PUBLISHED', NOW(), NOW()),
('30000000-0000-4000-8502-000000000001', 'general-english-everyday-communication', 'General English: Everyday Communication', 'Build confident everyday English at B1 level: relative clauses, articles and prepositions, and reading short texts, emails and notices for main idea and detail.', 'GENERAL_ENGLISH', 'B1', 'PUBLISHED', NOW(), NOW())
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "DescriptionMd" = EXCLUDED."DescriptionMd", "Category" = EXCLUDED."Category", "Level" = EXCLUDED."Level", "Status" = EXCLUDED."Status", "UpdatedAt" = NOW();

INSERT INTO lesson ("Id", "CourseId", "Idx", "Title", "ContentMd", "DurationMin", "QuizExamId") VALUES
('31000000-0000-4000-8000-000000000001', '30000000-0000-4000-8000-000000000001', 1, 'Skimming for Structure & Topic Sentences', $md$# Skimming for Structure & Topic Sentences

## Learning goals

- Build a quick mental map of a passage in under three minutes.
- Use topic sentences and linking words to predict where answers will appear.
- Avoid the habit of reading every word before you look at the questions.

## Why skimming matters

An IELTS Academic Reading passage has roughly 700–900 words and you have about 20 minutes for it. If you read slowly from the first word, you will run out of time. Skimming gives you the *shape* of the text: what each paragraph is about and how the writer's argument moves. Detail questions then become a matter of going to the right paragraph instead of searching the whole page.

Most well-organised paragraphs follow a pattern. The **first sentence** introduces the main idea. The middle sentences give evidence, examples or a contrast. The **last sentence** often concludes or leads into the next paragraph. Reading only these key sentences, plus the title and any subheadings, reveals most of the structure.

## A three-step skimming routine

1. **Title and subheadings (15 seconds).** Decide the general topic and whether the text is scientific, historical or social.
2. **First and last sentence of each paragraph (about 90 seconds).** Write a two- or three-word label beside each paragraph, for example "causes of decline" or "new method".
3. **Signal words (30 seconds).** Circle words such as *however*, *as a result*, *in contrast* and *another factor*. They show where the writer changes direction or adds a point.

## Wrong approach vs better approach

| Habit that wastes time | Better habit |
| --- | --- |
| Reading every sentence in order before looking at the questions | Skim for structure, then read the questions and return to the relevant paragraph |
| Stopping to look up an unknown word | Guess from context and keep moving; skimming needs only the gist |
| Underlining whole sentences | Label paragraphs with two or three words |
| Assuming the first paragraph is always the most important | Read the final paragraph too; it often states the writer's overall view |

## Worked example

Here is a short fictional paragraph from a passage about harbour towns:

> The fishing town of Marlow Bay changed greatly after 1980. Fewer boats left the harbour each morning, and several processing plants closed. However, a small group of residents began to convert the empty buildings into studios and cafés. By 2010, visitors outnumbered local fishers three to one.

- **Topic sentence:** "The fishing town of Marlow Bay changed greatly after 1980." The paragraph is about *change*.
- **Signal word:** *However* marks a turn from decline to renewal.
- **Label:** "decline, then renewal."

If a later question asks, "What encouraged visitors to come to Marlow Bay?", your label points you straight back to this paragraph.

## Practice routine

Take any 700-word article and set a timer for three minutes. Skim it and write one label per paragraph. Then close the text and explain the argument aloud in two sentences. If you cannot, your labels were too vague; repeat with a new article.

## Review checklist

- [ ] I read the title and any subheadings first.
- [ ] I read the first and last sentence of each paragraph.
- [ ] I wrote a short label next to every paragraph.
- [ ] I circled at least three signal words that show contrast or addition.
- [ ] I finished skimming in about three minutes.
- [ ] I can state the writer's main point in one sentence.$md$, 15, '40000000-0000-4000-8101-000000000001'),
('31000000-0000-4000-8000-000000000002', '30000000-0000-4000-8000-000000000001', 2, 'Distinguishing False vs Not Given', $md$# Distinguishing False vs Not Given

## Learning goals

- Define **True**, **False** and **Not Given** precisely.
- Spot the difference between a contradiction and missing information.
- Use a simple three-question test on every statement.

## The core definitions

In True/False/Not Given questions you compare a statement with the passage. The statement is not a question about opinion; it is a claim you must check.

- **TRUE:** the passage says the same thing, possibly in different words.
- **FALSE:** the passage says the *opposite*. There is a direct contradiction.
- **NOT GIVEN:** the passage does not say enough to confirm or contradict the statement. The topic may be mentioned, but the specific claim is absent.

The most common mistake is choosing FALSE when the passage is simply silent. Silence is NOT GIVEN. Only a contradiction is FALSE.

## The three-question test

1. **Can I find the part of the passage that discusses this exact point?** If no part discusses it, the answer is almost certainly NOT GIVEN.
2. **Does that part agree with the statement?** If yes, the answer is TRUE.
3. **Does it disagree?** If the passage says something incompatible, the answer is FALSE.

Pay close attention to small words that change meaning: *all*, *most*, *only*, *always*, *never*, *first*, *because*. A statement that says "all" is not confirmed by a passage that says "most".

## Wrong reasoning vs right reasoning

| Statement and passage | Wrong reasoning | Right reasoning |
| --- | --- | --- |
| Statement: "The museum was built in 1950." Passage: "The museum opened to the public in the early twentieth century." | "I think 1950 is wrong, so FALSE." | 1950 and "early twentieth century" are incompatible, so **FALSE**. |
| Statement: "The museum was designed by a local architect." Passage: "The museum was built from limestone." | "Nothing says otherwise, so TRUE." | The passage never mentions the architect: **NOT GIVEN**. |
| Statement: "Visitor numbers doubled after 2005." Passage: "Visitor numbers rose sharply after 2005." | "Sharply rose probably means doubled, so TRUE." | "Rose sharply" does not give the amount: **NOT GIVEN**. |

## Worked example

Passage (fictional): *The Orlin River Trail was opened in 2012. Walkers can complete the route in two days, although most cyclists take only one. The council has not yet decided whether to extend the path.*

- Statement A: "The trail opened in 2012." → **TRUE** (same fact).
- Statement B: "Cyclists usually need two days to finish the trail." → **FALSE** (most cyclists take only one day).
- Statement C: "The trail is more popular with walkers than with cyclists." → **NOT GIVEN** (no information about popularity).

Notice that statement C feels reasonable, but nothing in the text supports or rejects it. Do not use your own knowledge.

## Practice routine

Write three statements about any short news article: one true, one false by contradiction and one that adds a detail not in the text. Swap with a study partner and check the evidence line by line. Always underline the exact words in the passage that justify your answer.

## Review checklist

- [ ] I found the exact part of the passage that deals with the statement.
- [ ] I chose FALSE only when I could point to a contradiction.
- [ ] I chose NOT GIVEN when the passage was silent on the specific claim.
- [ ] I checked quantity words such as *all*, *most* and *only*.
- [ ] I ignored my own background knowledge.
- [ ] I kept the answers in the same order as the passage.$md$, 15, '40000000-0000-4000-8101-000000000002'),
('31000000-0000-4000-8502-000000000001', '30000000-0000-4000-8000-000000000001', 3, 'Scanning for Names, Numbers & Dates', $md$# Scanning for Names, Numbers & Dates

## Learning goals

- Find specific details quickly without reading whole paragraphs.
- Recognise how numbers, dates and names are paraphrased in questions.
- Write short answers in the exact form the instructions require.

## What scanning is

Scanning means moving your eyes over the text to find one specific item, like looking for a phone number in a list. You do not read for meaning; you search for a *shape*: a capital letter for a name, digits for a number, or a month for a date. Scanning works best for sentence completion, short answer and table completion questions.

## Step-by-step method

1. **Read the question first** and decide what kind of detail it needs: a person, a place, a year, a quantity or a percentage.
2. **Choose one or two keywords** from the question that will appear in the passage, or a close synonym.
3. **Sweep the text** in a quick zigzag, looking for the keyword or the shape of the answer.
4. **Read the full sentence** around your match to make sure it answers the question.
5. **Copy the answer exactly** and respect the word limit.

## Paraphrase traps

Question writers rarely repeat the passage word for word. Expect these changes:

- *In 1998* may become *two decades before the year 2018*.
- *A third* may appear as *33 per cent* or *one in three*.
- *Doubled* in the question may be *grew by 100 per cent* in the passage.
- A name in the passage, such as *Dr Elena Voss*, may be described in the question as *the lead researcher*.

Numbers also create distractors. A passage may mention several years close together, so make sure the year is attached to the correct event.

## Wrong vs right answers

| Task | Common error | Correct approach |
| --- | --- | --- |
| Answer limit: NO MORE THAN TWO WORDS | Writing "the old stone bridge" | Write "stone bridge"; do not add extra words |
| Number required | Writing "about three" when the text says "3,400" | Copy the exact figure from the text: 3,400 |
| Date required | Giving the year the project was *announced* | Check which event the question asks about, then choose that year |
| Proper name | Changing spelling | Copy the spelling exactly, including capital letters |

## Worked example

Fictional text: *The Halden Observatory was founded in 1894 by Marta Lindqvist. By 1920 it employed 14 staff, and a new telescope with a 60-centimetre mirror was installed in 1936.*

- Question: "Who founded the observatory?" The shape is a name. Scan for a capitalised word near *founded*: **Marta Lindqvist**.
- Question: "How many staff worked there in 1920?" The shape is a number near *1920*: **14**.
- Question: "In which year was the new telescope installed?" Ignore 1894 and 1920; the answer is **1936**.
- Question: "What size was the mirror?" **60-centimetre** (copy it as it appears, check whether the units are already printed on the answer line).

## Practice routine

Choose a Wikipedia-style article and write five questions about names, numbers and dates. Give yourself 30 seconds per question. After scanning, note the exact words in the sentence that confirm the answer, and check that you did not mix up two similar numbers.

## Review checklist

- [ ] I identified what type of detail each question asks for.
- [ ] I scanned for keywords or synonyms, not for whole sentences.
- [ ] I read the full sentence before writing the answer.
- [ ] I respected the word and number limits.
- [ ] I copied names and figures with correct spelling.
- [ ] I checked that the date or number belongs to the right event.$md$, 15, '40000000-0000-4000-8101-000000000003'),
('31000000-0000-4000-8502-000000000002', '30000000-0000-4000-8000-000000000001', 4, 'Matching Headings & Summary Completion', $md$# Matching Headings & Summary Completion

## Learning goals

- Choose the heading that captures the *main idea* of a paragraph.
- Complete summaries by predicting the missing word type.
- Avoid distractors that match one detail but not the whole paragraph.

## Matching headings

A list of headings (usually labelled i, ii, iii and so on) is given, and you match one to each paragraph. There are always more headings than paragraphs, so some will not be used.

**Method**

1. Read the first and last sentences of the paragraph and decide its main idea in your own words.
2. Compare your idea with the headings. Eliminate any heading that covers only a small detail.
3. Check the remaining option against the whole paragraph.
4. Cross out each heading you use so the list shrinks.

**Distractors.** A heading may repeat a word from the paragraph but describe something different. For example, a paragraph might mention *cost* in one sentence while its main idea is *a new design*. The heading "The high cost of production" would be a trap.

## Summary completion

In a summary, part of the passage is rewritten with blanks. You choose words from the passage (or from a box).

**Method**

1. Read the summary heading and first sentence to see which part of the passage it covers.
2. For each blank, decide the grammar: noun, verb, adjective or number.
3. Find the matching sentence in the passage; the summary usually follows the same order.
4. Check the word limit and make sure the completed sentence is grammatical.

## Wrong vs right choices

| Situation | Weak choice | Strong choice |
| --- | --- | --- |
| Paragraph describes three causes of soil erosion | Heading: "Wind damage to farmland" (one cause only) | Heading: "Several factors behind soil loss" |
| Summary blank follows "an" | Choosing a word starting with a consonant sound | Choose a noun that begins with a vowel sound and fits the meaning |
| Blank needs a noun but you wrote *quickly* | An adverb that is not grammatical here | A noun such as *speed*, taken from the passage |
| Heading list contains a word that appears in the paragraph | Matching because of the repeated word | Matching because the idea fits the whole paragraph |

## Worked example

Fictional paragraph: *Beekeepers in the Varno Valley have started placing hives near orchards early in spring. The bees pollinate the blossoms, which increases fruit yield. Some growers now rent hives rather than own them, reducing their costs.*

Possible headings:
- i. The history of beekeeping
- ii. How hives support fruit production
- iii. Why bees leave their hives

The best match is **ii**. The paragraph discusses pollination and yield. Heading i is not mentioned and heading iii covers a different topic.

Summary sentence: "Growers who place hives near orchards benefit because the bees ______ the blossoms." The blank needs a present-tense verb after the plural noun *bees*. The passage says the bees "pollinate the blossoms", so the answer is **pollinate**. The passage supplies the exact word, and the grammar fits.

## Practice routine

Take a magazine article with five or six paragraphs. Write your own heading for each, then ask a friend to write headings independently. Compare: if your headings differ, discuss which one captures the whole paragraph.

## Review checklist

- [ ] I summarised each paragraph in my own words before reading the headings.
- [ ] I rejected headings that describe only one detail.
- [ ] I crossed out headings after using them.
- [ ] I predicted the word class for each summary blank.
- [ ] I checked the word limit and the grammar of the completed sentence.
- [ ] I confirmed each answer against the passage, not memory.$md$, 18, '40000000-0000-4000-8101-000000000004'),
('31000000-0000-4000-8000-000000000003', '30000000-0000-4000-8000-000000000002', 1, 'Predicting Word Classes Before Audio Plays', $md$# Predicting Word Classes Before Audio Plays

## Learning goals

- Use the preparation time to predict what kind of word each blank needs.
- Narrow the answer using grammar clues before and after the gap.
- Recognise number, name and spelling formats typical of Sections 1 and 2.

## Why predict?

In the IELTS Listening test you hear the recording only once. The 30 seconds of preparation time before each section is the most valuable resource you have. Instead of reading the questions passively, use it to guess *what type of word* is missing. When you already expect a number, a surname or a place, your brain filters the audio for that item and ignores distractors.

## The prediction checklist

For every blank, ask four quick questions:

1. **Which word class?** Noun, adjective, verb, number, date, time, or proper name?
2. **Singular or plural?** Clues include *a/an*, *many*, *some* and the verb that follows.
3. **Are there units?** If the line already says "£ ____", write only the number.
4. **How might it be spelled?** Names are often spelled out letter by letter; write capital letters.

## Reading grammar clues

- "The class starts at ____" → a time (for example *half past nine* or *9.30*).
- "Please bring a ____ with you" → a singular countable noun.
- "Participants must wear ____ shoes" → an adjective or noun used as a modifier, such as *flat* or *sports*.
- "Contact: ____ Hargreave" → a first name, spelled aloud.
- "The tour lasts ____ hours" → a number, possibly a decimal such as *2.5*.

## Wrong vs right choices

| Prompt | Weak prediction | Strong prediction |
| --- | --- | --- |
| "The museum opens on ____" | "Something about the museum" | A day or date: *Tuesday* / *14 March* |
| "Her name is Ms ____" | Any word | A surname that will be spelled aloud |
| "Cost: £____ per person" | A phrase | A number only; do not write the £ sign twice |
| "They need a ____ room" | A random word | An adjective or noun describing a room, such as *quiet* or *meeting* |

## Worked example

Imagine a booking form with these lines: **Name:** Sarah ____; **Number of guests:** ____; **Arrival day:** ____; **Special request:** a ____ table.

Before the audio, you predict: surname (spelling), number, day of the week, adjective or noun. When the speaker says "my surname is Reeve, R-E-E-V-E", you capture the spelling. When the speaker says "originally six, but now we will be eight", you recognise the distractor and write **8**. When you hear "Saturday, no, sorry, Friday evening", you write **Friday**. For the last gap, the clue *a ____ table* suggests an adjective such as **window** or **corner** used before *table*.

## Common mistakes

- Writing the first number you hear when the speaker corrects it later.
- Forgetting plural -s when the sentence requires a plural noun.
- Writing two words when the limit is ONE WORD ONLY.
- Misspelling words that were given in the question paper.

## Practice routine

Take any form-completion exercise and, before listening, write a word-class label above each blank. Then listen once and compare. Over a week, your prediction accuracy will rise noticeably.

## Review checklist

- [ ] I predicted a word class for every blank.
- [ ] I checked whether singular or plural is needed.
- [ ] I noted units already printed on the page.
- [ ] I was ready to hear corrections and changes of mind.
- [ ] I respected the word limit.
- [ ] I checked spelling of names and capital letters.$md$, 15, '40000000-0000-4000-8201-000000000001'),
('31000000-0000-4000-8502-000000000003', '30000000-0000-4000-8000-000000000002', 2, 'Handling Distractors & Self-Corrections', $md$# Handling Distractors & Self-Corrections

## Learning goals

- Recognise the four most common distractor patterns in IELTS Listening.
- Keep listening after a speaker changes an answer.
- Decide quickly which version of a detail is final.

## What a distractor is

A distractor is information that sounds like the answer but is not. IELTS speakers often mention one option, then reject it, replace it or add a condition. The test is checking whether you follow the whole conversation rather than catching the first matching word.

## Four common patterns

1. **Correction:** "The meeting is on Monday… sorry, I mean Tuesday." The final version is correct.
2. **Rejection:** "We could meet at the library, but it closes early, so the café is better." The answer is *café*.
3. **Contrast words:** *but*, *however*, *actually*, *in fact*, *although*, *unfortunately*. The detail after these words is usually the answer.
4. **Similar sounds and numbers:** *fifteen* and *fifty*, *thirteen* and *thirty*. The stress is on the last syllable in *-teen* numbers (thir-TEEN) and on the first in *-ty* numbers (THIR-ty).

## The "last word" strategy

Write down a possible answer when you first hear it, but do not stop listening. If a correction word follows, cross out the first answer and write the new one. After each answer, wait for the speaker to move on to a new topic before you leave the question.

## Wrong vs right responses

| What the speaker says | Weak response | Strong response |
| --- | --- | --- |
| "Let's say 7.30… no, the bus is at 7.45." | Write 7.30 | Write **7.45** after hearing the correction |
| "I wanted a double room, but they only had a single left." | Write *double* | Write **single** |
| "The fee is £60, although students pay only £45." (question asks the student fee) | Write 60 | Write **45** |
| "She said thirty students, but it's actually thirteen." | Write 30 | Write **13** |

## Worked example

Fictional dialogue about a weekend workshop:

*Organiser:* "The workshop starts on Saturday at ten."
*Caller:* "Ten? I thought it began at nine."
*Organiser:* "That was last year. This time it begins at ten, but registration opens at nine-thirty."

Question 1: "Workshop begins at ____". The answer is **10** (ten). The numbers *nine* and *nine-thirty* are distractors. Question 2: "Registration opens at ____". The answer is **9.30**. Notice that both times are used, and each belongs to a different question. Keep track of which event each number describes.

## Dealing with missed answers

If you miss an answer, do not stay on it. Make a quick guess and refocus immediately. Two minutes of worry can cost you the next three answers. Because questions follow the order of the recording, you can usually find your place by listening for the next keyword.

## Practice routine

Listen to a short dialogue (a travel podcast or a service call) and note every time the speaker changes or rejects a detail. Write the final answer and a one-word label for the pattern: *correction*, *rejection*, *contrast* or *number*. After ten minutes you will start recognising the signals automatically.

## Review checklist

- [ ] I kept listening after I heard a first possible answer.
- [ ] I recognised words such as *actually*, *but* and *sorry*.
- [ ] I checked -teen and -ty endings carefully.
- [ ] I matched each number to the correct event.
- [ ] I moved on quickly when I missed an answer.
- [ ] I crossed out replaced answers clearly.$md$, 15, '40000000-0000-4000-8201-000000000002'),
('31000000-0000-4000-8502-000000000004', '30000000-0000-4000-8000-000000000002', 3, 'Following Signposts in Lectures & Discussions', $md$# Following Signposts in Lectures & Discussions

## Learning goals

- Identify signpost phrases that mark structure in Section 3 and Section 4.
- Predict what comes next from language such as *firstly* and *on the other hand*.
- Keep your place in a long monologue using the question order.

## Why signposts matter

Sections 3 and 4 are academic. Section 3 is usually a conversation between two or three students and a tutor; Section 4 is a lecture. There are fewer natural pauses and more abstract vocabulary. Speakers help listeners by using **signpost language** to announce the organisation of their talk. If you can hear the signposts, you can find the answer even when you do not understand every word.

## Common signpost groups

| Function | Typical phrases |
| --- | --- |
| Listing | *firstly, secondly, another point, finally, the last factor* |
| Adding | *in addition, moreover, what is more* |
| Contrast | *on the other hand, however, whereas, in contrast* |
| Cause and result | *as a result, consequently, this led to, because of* |
| Examples | *for instance, a good example is, take the case of* |
| Concluding | *to sum up, overall, the main conclusion is* |

## Using the signposts

1. **Before the recording**, read the questions and notice how many points you must find. If there are four blanks about "stages of a process", expect *first, then, after that, finally*.
2. **While listening**, tick off each signpost as it arrives and match it to the question number.
3. **After an answer**, listen for a new signpost before moving to the next question.

## Wrong vs right habits

| Habit | Problem | Better approach |
| --- | --- | --- |
| Trying to understand every technical term | You fall behind and miss later answers | Focus on the structure words and the key nouns near them |
| Waiting for the exact words printed in the question | Question words are paraphrased | Listen for synonyms: *cost* may become *expense* |
| Answering from background knowledge | The recording may differ from your belief | Write only what you hear |
| Ignoring the tutor's questions in Section 3 | The student's answer often contains the key detail | Track both speakers and follow their agreement or disagreement |

## Worked example

Fictional lecture extract about urban gardens:

"There are three main benefits of rooftop gardens. **Firstly**, they reduce temperatures in the building below. **Secondly**, they absorb rainwater, which lowers the risk of flooding. **The final benefit**, and perhaps the least expected, is mental health: **studies suggest** office workers who see greenery report lower stress."

The question reads: "Benefits of rooftop gardens: 1 reduce ____ inside buildings; 2 help control ____; 3 improve ____ of workers." The signposts *firstly*, *secondly* and *the final benefit* direct you to **temperatures**, **flooding** (or *rainwater*, depending on the wording) and **mental health**. Even a listener who did not know the word *absorb* could still find the answers by following the order.

## Section 3 discussion tips

In student discussions, the speakers often disagree before they reach a decision. Listen for *I'm not sure about that*, *Maybe we should*, and *OK, let's go with*. The final agreed option is usually the answer.

## Practice routine

Watch a short university lecture online without the transcript. Pause after each signpost and write the topic of the next point in three words. Then play on and check your prediction.

## Review checklist

- [ ] I noted how many points each question set expected.
- [ ] I listened for listing and contrast signposts.
- [ ] I matched each signpost to a question number.
- [ ] I listened for paraphrases, not only exact words.
- [ ] I followed the final decision in group discussions.
- [ ] I did not use my own knowledge to answer.$md$, 18, '40000000-0000-4000-8201-000000000003'),
('31000000-0000-4000-8502-000000000005', '30000000-0000-4000-8000-000000000002', 4, 'Spelling, Numbers & Transfer Accuracy', $md$# Spelling, Numbers & Transfer Accuracy

## Learning goals

- Spell the most common listening answers correctly under pressure.
- Write numbers, dates, times and money in a clear, accepted form.
- Use the 10-minute transfer time to check grammar and format.

## Accuracy loses more marks than listening

Many candidates hear the answer correctly but still lose the mark because of spelling or format. IELTS accepts British and American spelling, but each answer must be spelled correctly and written within the word limit. Plural errors and missing letters count as mistakes.

## Spelling priorities

- **Frequent words:** *accommodation, environment, library, Wednesday, necessary, separate, government, February*.
- **Double letters:** *address, committee, occurred, recommend, success*.
- **Silent letters:** *knowledge, island, answer, receipt, psychology*.
- **Names:** if letters are spelled aloud, listen for *double* (*double-L* means LL) and copy capital letters.

Letter names cause confusion: A/E/I sound similar to some candidates, and so do G/J and B/P. Practise listening to alphabet strings with a partner to improve recognition.

## Writing numbers and dates

| Item | Accepted form | Avoid |
| --- | --- | --- |
| Phone number | 07700 900451 | Adding words such as "number" |
| Date | 14 March or 14th March | Writing only "March" if the day is needed |
| Time | 9.30 or 9:30 | "half nine" |
| Money (£ printed on page) | 45 | £45 £ |
| Decimal | 2.5 | "two point five" if digits are clearer |

If the instructions say *NO MORE THAN TWO WORDS AND/OR A NUMBER*, a hyphenated word such as *well-known* counts as one word, but a number plus a word counts as two items.

## Using transfer time

At the end of the paper-based test you have 10 minutes to copy your answers to the answer sheet; on the computer-delivered test you have about 2 minutes to review them. Use the time to check:

1. Plural -s where the sentence needs a plural.
2. Subject-verb agreement if you wrote a verb.
3. Whether you copied a word from the question paper correctly.
4. That every blank has an answer; a guess costs nothing.

## Wrong vs right answers

| Heard | Weak answer | Correct answer |
| --- | --- | --- |
| "We'll need the accommodation form." | accomodation | accommodation |
| "Her surname is Hallett, H-A-L-L-E-T-T." | Halet | Hallett |
| "Three hundred and fifteen students" | 3015 | 315 |
| "The seminar is on the twenty-second." | 2 or 220 | 22 or 22nd |

## Worked example

Fictional message: "The group is booking accommodation in Bridgewater for eight people from the second of February." A form reads: *Destination: ____; Number of people: ____; Start date: ____; Need: ____*. Correct entries: **Bridgewater**, **8**, **2 February**, **accommodation**. Typical errors would be *Bridgwater*, *eighth*, or *acommodation*.

## Practice routine

Keep a personal list of ten words you misspell and rewrite them daily. Add two new words after every listening practice. Use dictation: listen to a short recording, write what you hear, and mark each spelling error.

## Review checklist

- [ ] I can spell the 20 most frequent listening words.
- [ ] I checked double letters and silent letters.
- [ ] I copied names and capital letters carefully.
- [ ] I wrote numbers and dates in a clear form.
- [ ] I checked plurals during transfer time.
- [ ] I left no blank unanswered.$md$, 15, '40000000-0000-4000-8201-000000000004'),
('31000000-0000-4000-8000-000000000004', '30000000-0000-4000-8000-000000000003', 1, 'Task 1 Overview & Quantitative Comparisons', $md$# Task 1 Overview & Quantitative Comparisons

## Learning goals

- Write a clear overview that summarises the main trends without listing numbers.
- Select key features and group data logically.
- Compare figures using accurate comparative language.

## What Task 1 asks for

In Academic Writing Task 1 you describe a chart, table, graph, map or process in at least 150 words in about 20 minutes. The examiner is not testing your opinion. The task assesses whether you can **select** the most important information, **organise** it and **report** it accurately. The single most important paragraph is the **overview**, because it shows that you understood the whole picture.

## The four-paragraph structure

1. **Introduction (one or two sentences):** paraphrase the question. Change the verb and the noun phrases.
2. **Overview (two sentences):** state the main trend, the highest and lowest values, or the biggest change. Do not include detailed numbers.
3. **Detail paragraph 1:** group related features, such as the two largest categories, and add precise figures.
4. **Detail paragraph 2:** describe the remaining features, using comparison.

## Choosing key features

Ask yourself: *What stands out?* Look for the highest value, the lowest value, the greatest increase or decrease, and any crossing point where one line overtakes another. Group items that behave in a similar way, so that you can describe them together.

## Comparison language

- **Comparatives and superlatives:** *higher than, considerably lower, the highest proportion*.
- **Similarity:** *similar to, almost identical to, the same as*.
- **Contrast:** *whereas, while, in contrast, by comparison*.
- **Approximation:** *just over a quarter, approximately 40 per cent, nearly double*.

## Wrong vs right overview

| Weak sentence | Why it is weak | Stronger sentence |
| --- | --- | --- |
| "In 2010 the figure was 20, then 25 in 2015, then 30 in 2020." | It lists numbers; it is not an overview | "Overall, the figure rose steadily over the decade." |
| "Cars are good for travel." | It gives an opinion | "Cars remained the most popular form of transport throughout." |
| "The chart shows many things." | It is vague | "The chart compares energy sources in four countries." |
| Overview placed at the end with no label | Examiners may not find it | Place the overview directly after the introduction |

## Worked example

Fictional data: percentage of households in Eastvale using four internet services in 2012 and 2022.

| Service | 2012 | 2022 |
| --- | --- | --- |
| Streaming video | 18% | 71% |
| Online banking | 42% | 66% |
| Social media | 55% | 62% |
| Email | 80% | 78% |

**Introduction:** The table compares the proportion of Eastvale households that used four internet services in 2012 and 2022.

**Overview:** Overall, streaming video grew the most dramatically, while email remained the most widely used service in both years, though it was the only one to decline slightly.

**Detail 1:** Streaming video rose from 18 per cent to 71 per cent, overtaking social media and banking. Online banking also increased considerably, from 42 to 66 per cent.

**Detail 2:** By contrast, social media grew only modestly, from 55 to 62 per cent, and email fell marginally from 80 to 78 per cent.

## Practice routine

Describe any chart in 20 minutes, then underline your overview. Check that it contains no figures and that it mentions both the strongest trend and one contrast.

## Review checklist

- [ ] My introduction is a paraphrase, not a copy.
- [ ] My overview appears before the detailed paragraphs.
- [ ] My overview contains no precise numbers.
- [ ] I grouped features logically.
- [ ] I used at least three comparison structures.
- [ ] I wrote at least 150 words.$md$, 22, NULL),
('31000000-0000-4000-8502-000000000006', '30000000-0000-4000-8000-000000000003', 2, 'Describing Trends with Accurate Tenses', $md$# Describing Trends with Accurate Tenses

## Learning goals

- Choose the correct tense for line graphs and tables across different time periods.
- Use a range of verbs and adverbs for change.
- Avoid repeating the same word and avoid mixing tenses within one time frame.

## Tense follows time

The choice of tense in Task 1 depends on the time shown on the chart, not on the verb you like.

- **Past period** (for example 1995–2015): use **past simple**: *Sales rose from 20 to 35 million.*
- **Period up to now**: use **present perfect**: *The figure has risen since 2015.*
- **Future projection**: use *will*, *is expected to* or *is predicted to*.
- **No change in time** (a single moment, such as a pie chart for 2023): use **present simple**: *Housing accounts for 30 per cent of spending.*

## Vocabulary of change

| Direction | Verbs | Nouns |
| --- | --- | --- |
| Up | rise, increase, grow, climb | a rise, an increase, growth |
| Down | fall, decrease, decline, drop | a fall, a decrease, a decline |
| Stable | remain stable, stay constant, level off | a plateau |
| Peak/low | reach a peak, hit a low | a peak, a trough |

**Adverbs and adjectives** describe speed and size: *dramatically / sharply* (fast, large), *steadily / gradually* (slow, constant), *slightly / marginally* (small).

## Prepositions with numbers

- *rise **from** 10 **to** 20* (start and end)
- *increase **by** 10 points* (amount of change)
- *reach a peak **of** 50* or *peak **at** 50*
- *stand **at** 30 per cent* (a level)
- ***between** 2005 **and** 2010* or ***from** 2005 **to** 2010*

## Wrong vs right sentences

| Incorrect | Why | Correct |
| --- | --- | --- |
| "Sales has risen from 2000 to 2010." | Finished period needs past simple; also subject-verb agreement | "Sales rose from 2000 to 2010." |
| "The number of visitors rose to 5 million by 2 million." | Wrong preposition use | "The number of visitors rose by 2 million to 5 million." |
| "Prices were raising sharply." | *Rise* is intransitive; use *rose* | "Prices rose sharply." |
| "In 2015 the figure is 40." (chart ends 2018) | Wrong tense for past time | "In 2015 the figure was 40." |

## Worked example

Fictional line graph: the number of tourists visiting Sunvale (in thousands) from 2008 to 2018.

*In 2008, about 120,000 tourists visited Sunvale. Numbers climbed steadily to 190,000 in 2013, then dropped sharply to 140,000 in 2015. After 2015 the figure recovered gradually and reached a peak of 210,000 in 2018.*

Note how the writer uses past simple throughout, varies the verbs (*climbed, dropped, recovered, reached*) and uses the correct prepositions (*to, in, of*). The writer also gives no reason for the 2015 fall, because Task 1 should report only what the graph shows.

## Common mistakes

- Switching between past and present tense within the same paragraph.
- Using "increased up" or "rised".
- Writing *the biggest rise* when the data shows the highest value.
- Explaining reasons that are not in the data.

## Practice routine

Take a line graph and write six sentences using six different verbs. Underline each tense and check the time marker. Then rewrite two sentences using nouns: *There was a sharp fall in…*.

## Review checklist

- [ ] I chose a tense that matches the time period.
- [ ] I used at least five different verbs or nouns of change.
- [ ] I checked from/to/by/at/of with numbers.
- [ ] I did not speculate about reasons.
- [ ] I avoided regular tense shifts inside a paragraph.
- [ ] I read my answer aloud to find slips.$md$, 20, NULL),
('31000000-0000-4000-8502-000000000007', '30000000-0000-4000-8000-000000000003', 3, 'Task 2 Essay Structure & Clear Positions', $md$# Task 2 Essay Structure & Clear Positions

## Learning goals

- Plan a Task 2 essay in five minutes.
- Write an introduction with a clear position.
- Develop each body paragraph with a main idea, explanation and example.

## What Task 2 assesses

Task 2 is worth twice as much as Task 1 in the Writing score. You write at least 250 words in about 40 minutes. Four criteria are assessed equally: **Task Response**, **Coherence and Cohesion**, **Lexical Resource** and **Grammatical Range and Accuracy**. Task Response means that you answer *every part* of the question and keep a clear position from start to finish.

## Identify the question type

| Type | Typical instruction | What you must do |
| --- | --- | --- |
| Opinion | "To what extent do you agree or disagree?" | State your view and defend it |
| Discussion | "Discuss both views and give your opinion." | Present both sides, then state your view |
| Problem/solution | "What are the causes and what can be done?" | Cover every part separately |
| Two-part question | "Why is this happening? Is it positive or negative?" | Answer both questions directly |

## A reliable structure

1. **Introduction (2–3 sentences):** paraphrase the topic, then give your position.
2. **Body paragraph 1:** one main idea. Use the pattern *point – explain – example*.
3. **Body paragraph 2:** a second main idea, or the opposing view if the question is a discussion.
4. **Conclusion (1–2 sentences):** restate your position in new words. Do not introduce new arguments.

Planning for five minutes saves time overall. Write your position, two main ideas and one example for each in note form before you start.

## Wrong vs right choices

| Weak approach | Better approach |
| --- | --- |
| Starting with "Nowadays technology is very important in the world." | Paraphrase the actual question and state your position |
| Writing "In my opinion" in the introduction and "On the other hand I disagree" in the conclusion | Keep one position throughout |
| Giving a long list of unrelated ideas | Develop two ideas fully |
| Using memorised examples that do not fit | Choose an example that supports your specific point |

## Worked example

Question (fictional): *Some people think cities should ban cars from central areas. To what extent do you agree?*

**Introduction:** Proposals to prohibit private vehicles in city centres have become increasingly common. I largely agree with this idea because it would improve air quality and make streets safer, although exceptions are needed for emergency services.

**Body 1 (air quality):** Firstly, car-free centres reduce harmful emissions. When fewer engines run in a small area, pollution levels fall, which lowers the risk of asthma. For instance, a fictional town such as Linden Falls recorded cleaner air within a year of closing its main square to traffic.

**Body 2 (safety):** Secondly, pedestrians face fewer accidents when roads are shared with bicycles and trams rather than heavy traffic. Children and older residents, in particular, benefit from calmer streets.

**Conclusion:** In summary, banning cars from city centres brings clear health and safety advantages, provided that ambulances and delivery vehicles can still enter when necessary.

## Practice routine

Choose a question and plan in five minutes: position, two main ideas, one example each. Compare plans with a partner and check that every part of the question is answered.

## Review checklist

- [ ] I identified the question type.
- [ ] My introduction states my position clearly.
- [ ] Each body paragraph has one main idea.
- [ ] I supported each idea with explanation and an example.
- [ ] My conclusion does not add new arguments.
- [ ] I wrote at least 250 words.$md$, 25, NULL),
('31000000-0000-4000-8502-000000000008', '30000000-0000-4000-8000-000000000003', 4, 'Cohesion Without Over-Linking', $md$# Cohesion Without Over-Linking

## Learning goals

- Link ideas using a mix of conjunctions, reference words and substitution.
- Avoid mechanical overuse of *Firstly, Secondly, Moreover*.
- Paragraph clearly so each paragraph has a single central idea.

## Cohesion is more than connectors

Candidates are often told to "use linking words", and many then add one at the beginning of every sentence. Examiners describe this as **mechanical** cohesion and it tends to hold the Coherence and Cohesion score at about Band 6. High-scoring writing links ideas through several devices:

- **Reference:** *this, these, such, the latter, it, they*.
- **Substitution:** *do so, one, the same*.
- **Repetition with variation:** *cars → vehicles → private transport*.
- **Conjunctions:** *although, because, whereas, as a result*.
- **Progression:** each sentence starts with known information and ends with new information.

## Linking words by function

| Function | Examples | Common error |
| --- | --- | --- |
| Contrast | although, whereas, however, nevertheless | Using *but* at the start of formal sentences |
| Result | therefore, consequently, as a result | Writing *so that* without a purpose clause |
| Addition | in addition, furthermore, also | Overusing *moreover* in every paragraph |
| Example | for instance, such as, including | Putting a comma after *such as* |

## Punctuation of connectors

*However*, *therefore* and *moreover* are adverbs, not conjunctions. They need a full stop or semicolon before them, and a comma after: *Prices rose; however, demand remained stable.* A comma alone causes a comma splice.

## Wrong vs right paragraphs

| Mechanical | More natural |
| --- | --- |
| "Firstly, schools should teach cooking. Secondly, parents are busy. Moreover, food is expensive. Furthermore, children like it." | "Schools should teach cooking because many parents have little time to do so. This skill also helps pupils manage costs, since fresh food is often cheaper than ready meals." |
| "Cars pollute. However, buses are better. However, trains are best." | "Cars are the most polluting option, whereas buses and trains emit far less per passenger." |

## Worked example

Weak: *Many people work from home. Moreover, they save money. Furthermore, they have more time. In addition, they are happier.*

Revised: *Many people now work from home, which saves them the cost of commuting. The time gained can be spent with family, and this often improves job satisfaction.*

What changed? The revision uses the **relative clause** "which saves…", the **reference phrase** "the time gained", and the pronoun **this** to refer to the previous idea. Only the necessary links remain, so the text reads as one argument rather than a list.

## Paragraphing

Start a new paragraph for each new main idea. A paragraph of one sentence is too short; a paragraph of ten sentences usually mixes ideas. Each paragraph should start with a topic sentence that previews the idea and end with a link to the next.

## Practice routine

Take one of your old essays and highlight every linker. If more than one in three sentences begins with a connector, rewrite half of them using relative clauses, reference words or subordination. Read the revised version aloud to hear the difference.

## Review checklist

- [ ] I varied linking devices, not only conjunctions.
- [ ] I used reference words such as *this* and *such* accurately.
- [ ] I punctuated *however* and *therefore* correctly.
- [ ] I avoided starting every sentence with a connector.
- [ ] Each paragraph has one main idea.
- [ ] I read my work aloud to check the flow.$md$, 20, '40000000-0000-4000-8501-000000000003'),
('31000000-0000-4000-8000-000000000005', '30000000-0000-4000-8000-000000000004', 1, 'Part 2 Cue Card Structuring (PPF Method)', $md$# Part 2 Cue Card Structuring (PPF Method)

## Learning goals

- Organise a two-minute talk using Past, Present and Future.
- Use your one minute of preparation to plan in keywords.
- Keep speaking until the examiner stops you.

## What Part 2 requires

In Speaking Part 2 you receive a cue card with a topic and four prompts, such as *describe a place you enjoy visiting*, and you speak for **one to two minutes** after one minute of preparation. Fluency depends on having a clear route through the talk. Candidates who run out of ideas after 40 seconds usually did not plan an order. The **Past – Present – Future (PPF)** method gives you that route for almost any topic.

## The PPF framework

1. **Past (background, about 30 seconds):** when and how you first met, found or experienced the topic. *I first came across…, It was about three years ago when…*
2. **Present (description, about 60 seconds):** what it is like now, with two or three details: appearance, activities, people, feelings.
3. **Future / reflection (about 30 seconds):** what it means to you and what you plan to do. *I hope to…, I'd love to go back next summer.*

## Planning in keywords

During the minute of preparation, write only keywords, never full sentences. For example, for "describe a book you enjoyed": *Past: gift from aunt, age 14 / Present: detective story, short chapters, funny narrator / Future: read sequel, lend to cousin.* Keywords keep you on track without making you read.

## Useful chunks

- **Starting:** *I'd like to talk about…, Let me describe…*
- **Adding detail:** *What I particularly liked was…, One thing that stands out is…*
- **Giving reasons:** *The main reason is that…, That's partly because…*
- **Reflecting:** *Looking back, I realise…, It made me feel…*

## Wrong vs right habits

| Common problem | Effect | Better habit |
| --- | --- | --- |
| Writing a full script in the preparation minute | You read aloud and sound unnatural | Write 6–8 keywords only |
| Answering each prompt in one sentence | The talk lasts 30 seconds | Add a reason and an example to each prompt |
| Stopping at the end of the prompts | You do not reach the minimum time | Use the Future step to continue |
| Long pauses to find perfect words | Fluency suffers | Paraphrase: *a kind of…, something like…* |

## Worked example

Cue card: *Describe a park you like to visit.*

*"I'd like to talk about Alder Park, which is near my grandmother's house. (Past) I first went there when I was about ten, because my grandmother used to take me to feed the ducks every Sunday. (Present) These days I go there when I need to relax. It has a large lake, a small café and lots of tall trees, so even in summer it feels cool. What I particularly like is the quiet corner by the pond, where I read. (Future) I'm planning to take my cousins there next month, because I'd love them to enjoy the same memories."*

This answer includes a time marker for each stage and a reason for each statement.

## Practice routine

Record yourself answering one cue card per day using the PPF method. Play it back and check the time. If you finish before one minute, add an example or a feeling to each section.

## Review checklist

- [ ] I planned with keywords, not sentences.
- [ ] My talk has a past, present and future section.
- [ ] I gave at least one reason and one example.
- [ ] I used linking phrases to move between sections.
- [ ] I kept talking for at least 90 seconds in practice.
- [ ] I recorded and reviewed my talk.$md$, 20, NULL),
('31000000-0000-4000-8502-000000000009', '30000000-0000-4000-8000-000000000004', 2, 'Part 1: Extending Short Answers Naturally', $md$# Part 1: Extending Short Answers Naturally

## Learning goals

- Turn one-word answers into two- or three-sentence responses.
- Use the Answer – Reason – Example pattern.
- Sound natural without memorised speeches.

## What the examiner listens for

Part 1 lasts four to five minutes and covers familiar topics: home, work, study, hobbies, food, travel. The questions are simple, but a short reply such as "Yes, I like it" gives the examiner nothing to assess. Band 6 and above requires you to **extend** answers with reasons, examples and detail, while staying relevant and relaxed. You do not need long answers; **two or three sentences** is about right.

## The ARE pattern

1. **Answer** directly: *Yes, I do* or *Not really*.
2. **Reason** with *because*, *since* or *as*.
3. **Example** or detail, often with *for instance* or a personal story.

Question: "Do you enjoy cooking?"
*Yes, I do, mainly because it helps me unwind after work. For instance, last weekend I tried making a vegetable curry from scratch, and it turned out better than I expected.*

## Tools for extension

- **Contrast:** *I used to… but now…*
- **Frequency and time:** *every weekend, once in a while, lately*.
- **Comparison:** *It's much quieter than the city centre.*
- **Feeling:** *It makes me feel calm.*

## Avoiding memorised answers

Examiners recognise memorised speeches because of unnatural speed, perfect grammar and an answer that does not match the question. Instead, learn **flexible chunks**: *to be honest, it depends, I'd say, as far as I'm concerned*. These chunks work with any topic.

## Wrong vs right answers

| Question | Too short | Too long or off-topic | Natural |
| --- | --- | --- | --- |
| "Do you like your hometown?" | "Yes." | A three-minute history of the region | "Yes, I do. It's a small town, so everyone knows each other, and the beach is only ten minutes away." |
| "What do you do in your free time?" | "I watch TV." | Listing ten hobbies | "Mostly I play badminton with friends, and on rainy days I tend to watch documentaries." |
| "Is it easy to make friends where you live?" | "No." | Complaints about the government | "Not always. People are busy, but joining a club really helps." |

## Worked example

Examiner: "Do you often use public transport?"

Candidate: *"Quite often, actually, because I don't own a car and the bus stops right outside my flat. It's usually reliable, though it gets crowded during the morning rush, so I sometimes cycle instead."*

This reply has an answer, a reason, a contrast (*though*) and an alternative (*cycle*). It takes only about ten seconds.

## Practice routine

Use ten Part 1 questions a day. Answer each in two sentences, then record yourself. After playback, ask: Did I give a reason? Did I stay on topic? Did I pause too long?

## Review checklist

- [ ] I gave a direct answer first.
- [ ] I added a reason with *because* or *since*.
- [ ] I added a short example or detail.
- [ ] I kept the answer to two or three sentences.
- [ ] I avoided memorised scripts.
- [ ] I used at least two flexible chunks.$md$, 15, NULL),
('31000000-0000-4000-8502-000000000010', '30000000-0000-4000-8000-000000000004', 3, 'Part 3: Abstract Discussion & Hypothetical Language', $md$# Part 3: Abstract Discussion & Hypothetical Language

## Learning goals

- Develop opinions with reasons and balanced comparisons.
- Use conditionals and modal verbs for speculation.
- Handle questions that ask about society, the past and the future.

## What changes in Part 3

Part 3 is a four- to five-minute discussion linked to the Part 2 topic. The questions become **abstract**: not "Do you like parks?" but "How might city parks change in the future?" The examiner is assessing your ability to give extended, reasoned opinions, compare ideas, and speculate. Answers of three to five sentences are usual.

## Common question types

| Type | Example question | Useful language |
| --- | --- | --- |
| Opinion | "Do you think museums should be free?" | *I'd say…, In my view…* |
| Comparison | "How is it different from the past?" | *Compared with…, used to…, whereas now…* |
| Prediction | "What will happen in twenty years?" | *will probably, is likely to, might well* |
| Cause/effect | "What are the effects of tourism?" | *leads to, as a result, contributes to* |
| Hypothetical | "What would happen if cars were banned?" | *would, could, might* |

## Hypothetical language

- **Second conditional:** *If cities banned cars, the air would be cleaner.* (if + past simple, would + base verb).
- **Modal verbs of possibility:** *It could lead to…, It might not work because…*
- **Softeners:** *I suppose, in a way, to some extent, it depends on…*

Use *If I were* rather than *If I was* in careful speech, although both occur in everyday English.

## Developing an answer

Use **Opinion – Reason – Contrast or Example**. After giving your view, show you can see another side: *That said, some people might argue that…*. This signals higher-level thinking even if your language is simple.

## Wrong vs right answers

| Weak response | Why | Stronger response |
| --- | --- | --- |
| "I don't know." | No attempt | "That's a tricky question. I suppose it would depend on…" |
| "It is good." | Too short | "I think it's beneficial because it gives young people practical skills." |
| "If cars are banned, the air will be clean." | Mixed conditional forms for a hypothetical | "If cars were banned, the air would be much cleaner." |
| A personal story that never answers | Off topic | "Speaking generally, most people would…" |

## Worked example

Examiner: "Do you think people will read printed books in the future?"

*"I think they probably will, although fewer than today. Many people enjoy the feel of paper, and books make good gifts. That said, if digital readers became cheaper and lighter, more people might switch completely, particularly students who carry a lot of material."*

The answer uses an opinion (*I think*), a prediction (*will*), a concession (*although*), a hypothetical (*if… became… might switch*) and a specific group (*students*).

## Practice routine

Choose three Part 3 questions each day. For each, speak for 30 seconds using Opinion – Reason – Contrast. Record and listen for conditionals and modal verbs.

## Review checklist

- [ ] I gave a clear opinion first.
- [ ] I supported it with at least one reason.
- [ ] I showed another viewpoint with *although* or *that said*.
- [ ] I used a conditional or modal verb for speculation.
- [ ] I avoided answering with only personal stories.
- [ ] I spoke for about 30 seconds per question.$md$, 18, '40000000-0000-4000-8501-000000000005'),
('31000000-0000-4000-8502-000000000011', '30000000-0000-4000-8000-000000000004', 4, 'Pronunciation: Stress, Rhythm & Connected Speech', $md$# Pronunciation: Stress, Rhythm & Connected Speech

## Learning goals

- Place word stress correctly in common academic words.
- Use sentence stress and weak forms to sound natural.
- Link words in connected speech without losing clarity.

## Why pronunciation counts

Pronunciation is one of four equally weighted Speaking criteria. Examiners do not expect a native accent; they assess whether you can be understood easily, and whether you use **stress, rhythm and intonation** to help the listener. Clear **word stress** and **sentence stress** matter more than perfect individual sounds.

## Word stress

English words have one main stressed syllable. Wrong stress can make a word hard to recognise.

| Word | Stress | Notes |
| --- | --- | --- |
| *photograph* | PHO-to-graph | noun |
| *photographer* | pho-TO-gra-pher | stress shifts |
| *economy* | e-CO-no-my | |
| *economic* | e-co-NO-mic | |
| *record* (noun) | RE-cord | |
| *record* (verb) | re-CORD | stress changes with word class |

Check the stress mark in a good dictionary for every new word and mark it when you write it down.

## Sentence stress and rhythm

English is **stress-timed**. Content words (nouns, main verbs, adjectives, adverbs) receive stress; function words (*a, the, of, to, and, can*) are usually weak and shorter. Compare:

- *I want to BUY a NEW BIKE.* (stressed words in capitals)
- The weak forms: *to* → /tə/, *a* → /ə/, *can* → /kən/.

If every word is stressed equally, speech sounds slow and robotic.

## Connected speech

- **Linking:** a final consonant joins a following vowel: *turn_it_off*.
- **Elision:** sounds disappear: *next day* → *nex day*.
- **Intrusion:** a small /j/ or /w/ appears: *I_ask* sounds like *I-y-ask*.
- **Assimilation:** *good boy* → *goob boy*.

You do not need to copy these deliberately; they appear when you speak at a natural pace.

## Intonation

Use **falling** intonation for statements and wh-questions, **rising** intonation for yes/no questions, and a **small rise-fall** to show you are listing or have more to say.

## Wrong vs right patterns

| Habit | Result | Better habit |
| --- | --- | --- |
| Stressing every syllable equally | Robotic rhythm | Stress content words, reduce function words |
| Pronouncing final consonants too softly | *Walk/work* sound unclear | Release final sounds clearly |
| Speaking in a flat tone | Sounds uninterested | Vary pitch on key words |
| Reading from memory at high speed | Chunks run together | Pause after each idea |

## Worked example

Sentence: *The government has introduced a new policy to reduce plastic waste.* Stressed words: *GOV-ernment, in-tro-DUCED, NEW, POL-icy, re-DUCE, PLAS-tic, WASTE.* Weak forms: *has* /əz/, *a* /ə/, *to* /tə/. Pause after *policy* if breath is needed.

## Practice routine

Use shadowing: play a ten-second clip of a clear speaker, pause, and repeat with the same rhythm. Record yourself and compare. Do this for five minutes each day and focus on rhythm, not speed.

## Review checklist

- [ ] I checked the stress of new vocabulary.
- [ ] I stressed content words and weakened function words.
- [ ] I linked words smoothly at a natural pace.
- [ ] I used falling intonation for statements.
- [ ] I paused between ideas.
- [ ] I practised shadowing daily.$md$, 18, NULL),
('31000000-0000-4000-8000-000000000006', '30000000-0000-4000-8000-000000000005', 1, 'Concession, Relative Clauses & Complex Sentence Control', $md$# Concession, Relative Clauses & Complex Sentence Control

## Learning goals

- Choose between *although* and *despite* without a grammar slip.
- Use defining and non-defining relative clauses with the right pronoun and punctuation.
- Build balanced second-conditional sentences and academic passives.

To reach **Band 7+ in Grammatical Range and Accuracy**, examiners look for a reliable mix of complex structures, with many error-free sentences. This lesson covers four structures that appear again and again in Writing Task 1 and Task 2.

## 1. Concession: although vs despite

- **Although / even though / whereas** introduce a **full clause** (subject + verb).
- **Despite / in spite of** introduce a **noun phrase** or **gerund** (-ing). To use a clause after *despite*, add *the fact that*.

## 2. Relative clauses

- **Defining clauses** identify which noun you mean; they have no commas and may use *that* or *which*.
- **Non-defining clauses** add extra information inside commas and must use **which** (things) or **who** (people), never *that*.

## 3. Second conditional

Use *if + past simple, would / could / might + base verb* for unlikely or imaginary situations: *If more cities charged for parking, fewer people would drive to work.*

## 4. Academic passive voice

Use **is / are + past participle** for processes: *After the beans are dried, they are roasted.* Use the passive when the action matters more than the doer.

## Wrong vs right

| Incorrect | Natural |
| --- | --- |
| *Despite battery costs fell sharply, rural grid upgrades remained slow.* | *Although battery costs fell sharply, rural grid upgrades remained slow.* |
| *Despite of the tight budget, the library expanded its digital archive.* | *Despite the tight budget, the library expanded its digital archive.* |
| *The solar plant, that supplies three hospitals, was upgraded.* | *The solar plant, which supplies three hospitals, was upgraded.* |
| *If governments will invest more, cities would be cleaner.* | *If governments invested more, cities would be cleaner.* |
| *The beans roast at high temperatures.* (when someone roasts them) | *The beans are roasted at high temperatures.* |

## Worked examples

1. Combine: *The tram network expanded. Ticket prices stayed low.* → *Although the tram network expanded, ticket prices stayed low.* Or: *Despite the expansion of the tram network, ticket prices stayed low.*
2. Combine: *The Harbour Museum attracts 200,000 visitors a year. It reopened in 2019.* → *The Harbour Museum, which reopened in 2019, attracts 200,000 visitors a year.*
3. Rewrite as a hypothetical: *Cities do not invest in cycling lanes, so many commuters drive.* → *If cities invested in cycling lanes, fewer commuters would drive.*
4. Passive: *Workers collect the glass, wash it and melt it.* → *The glass is collected, washed and melted.*

## Quick practice

Complete **IELTS Grammar Drill: Concession & Complex Clauses** in Grammar Studio to test these four structures under timed conditions.

## Review checklist

- [ ] After *despite*, I used a noun phrase or gerund.
- [ ] After *although*, I used a full clause.
- [ ] Non-defining clauses have commas and *which* or *who*.
- [ ] My second conditionals use past simple in the *if* clause.
- [ ] I used the passive for processes.
- [ ] I read each sentence aloud once to hear the errors.$md$, 20, '40000000-0000-4000-8000-000000000003'),
('31000000-0000-4000-8000-000000000007', '30000000-0000-4000-8000-000000000005', 2, 'Tense Precision, Subject-Verb Agreement & Academic Articles', $md$# Tense Precision, Subject-Verb Agreement & Academic Articles

## Learning goals

- Select past simple or present perfect from the time signal.
- Match verbs to the true head of the subject.
- Use articles accurately, including with uncountable academic nouns.

Small accuracy slips in verb agreement, tense and articles are the most common reason strong Band 7 ideas score Band 6.5 in Writing and Speaking.

## 1. Subject-verb agreement

- A **gerund phrase** as the subject is always **singular**: *Investing in community batteries **allows** cities to stabilise peak demand.*
- Find the **head noun** before prepositional modifiers (*of, in, with*): *The proportion of students studying abroad **has** risen steadily.*

## 2. Past simple vs present perfect

| Time signal | Tense | Example |
| --- | --- | --- |
| Finished past (*last year, in 2015, a decade ago*) | **Past simple** | *Last year, the library **expanded** its quiet study floor.* |
| Past to present (*since 2016, over the past decade, so far*) | **Present perfect** | *Since 2016, renewable output **has risen** sharply.* |

## 3. Articles and uncountable nouns

- Use **a / an** before singular countable nouns on first mention, matching the **sound**: *an objective analysis, a university campus*.
- Do not add *a / an* or plural *-s* to uncountable academic nouns: **research, evidence, information, equipment, pollution**.

## 4. Reflexive pronouns

Use *itself / themselves* when subject and object are the same: *Modern microgrids can isolate **themselves** from the national grid during outages.*

## Wrong vs right

| Incorrect | Correct |
| --- | --- |
| *Investing in storage allow cities to cope.* | *Investing in storage allows cities to cope.* |
| *The number of graduates have risen.* | *The number of graduates has risen.* |
| *In 2015 the figure has doubled.* | *In 2015 the figure doubled.* |
| *Researchers collected an evidence.* | *Researchers collected evidence.* |
| *She published a objective report.* | *She published an objective report.* |

## Worked examples

1. *A large amount of information (is / are) now available online.* → **is**, because *information* is uncountable and singular.
2. *Since 2018, the council (built / has built) 400 new homes.* → **has built**: the period continues to the present.
3. *The committee published (a / an) unbiased survey.* → **an** (the sound is a vowel sound /ʌn/).
4. *Each of the laboratories (use / uses) its own equipment.* → **uses**, because *each* is singular.

## Quick practice

Complete **IELTS Grammar Drill: Tense, Subject-Verb Agreement & Articles** in Grammar Studio to reinforce every rule above.

## Review checklist

- [ ] I found the head noun of every subject.
- [ ] I matched tense to the time signal.
- [ ] I did not pluralise *research, evidence* or *information*.
- [ ] I used *an* before vowel sounds.
- [ ] I used reflexive pronouns only when subject and object match.
- [ ] I checked every verb ending before submitting.$md$, 18, '40000000-0000-4000-8000-000000000004'),
('31000000-0000-4000-8502-000000000012', '30000000-0000-4000-8000-000000000005', 3, 'Passive Voice for Processes & Reports', $md$# Passive Voice for Processes & Reports

## Learning goals

- Form the passive correctly in present, past and perfect tenses.
- Decide when the passive is better than the active.
- Describe a process in Task 1 using sequence words and passive verbs.

## Form

The passive is **be + past participle**. The tense of *be* tells you the time.

| Tense | Active | Passive |
| --- | --- | --- |
| Present simple | Workers sort the waste. | The waste **is sorted**. |
| Past simple | Engineers built the dam. | The dam **was built**. |
| Present perfect | The city has banned plastic bags. | Plastic bags **have been banned**. |
| Modal | Councils can reuse the water. | The water **can be reused**. |

## When to use the passive

Use the passive when:

1. the **doer is unknown or unimportant**: *The samples were collected in 2020.*
2. the **process matters more than the person**: *The milk is pasteurised and then bottled.*
3. you want a **formal, objective** tone, as in reports.

Use the active when the doer is important and clear: *Researchers discovered a new species.*

## Process language

Combine passives with sequence markers: *First, Next, After that, Once the pulp has been dried, Finally*. Do not start every sentence the same way; vary with time clauses: *After the bottles are washed, they are filled.*

## Wrong vs right

| Incorrect | Why | Correct |
| --- | --- | --- |
| *The bottles are wash and fill.* | missing participle form | *The bottles are washed and filled.* |
| *The bridge was happened in 1990.* | *happen* is intransitive, no passive | *The bridge was built in 1990.* / *The accident happened in 1990.* |
| *The data has collected.* | missing *been* | *The data has been collected.* |
| *Rice grows in flooded fields by farmers.* | wrong voice | *Rice is grown in flooded fields.* |

## Worked example

Fictional process: making paper from recycled office waste.

*First, the used paper is collected and transported to a recycling plant. Next, it is shredded and mixed with water to form a pulp. After the ink has been removed, the pulp is pressed into thin sheets, which are then dried and rolled. Finally, the paper is cut to size and packed for delivery.*

Notice: every verb is passive, the sequence words guide the reader, *which are then dried* adds a relative clause, and the sentence about ink uses present perfect passive to show it is finished before the next step.

## Common errors

- Using the passive with intransitive verbs such as *happen, occur, rise, arrive*.
- Forgetting the auxiliary: *is/are/was/were/been*.
- Using by-agents when they add nothing: *by people*.

## Practice routine

Describe how a cup of tea, a loaf of bread or a bar of chocolate is made in 80 words using only passive verbs. Underline each *be + participle* and check the tense.

## Review checklist

- [ ] Each passive has the correct form of *be* plus a past participle.
- [ ] I did not use the passive with intransitive verbs.
- [ ] I used sequence words and time clauses.
- [ ] I kept the same tense for steps in the same process.
- [ ] I used the active when the doer is important.
- [ ] I completed the Passive Voice drill to test myself.$md$, 20, '40000000-0000-4000-8501-000000000006'),
('31000000-0000-4000-8502-000000000013', '30000000-0000-4000-8000-000000000005', 4, 'Parallel Structures & Precise Agreement', $md$# Parallel Structures & Precise Agreement

## Learning goals

- Keep lists, comparisons and paired structures grammatically parallel.
- Spot agreement traps with compound subjects, *each*, *the number of* and measurement phrases.
- Edit a paragraph for accuracy using a short checklist.

## Parallelism

Items in a list or pair must have the **same grammatical form**. A reader expects the pattern to continue, and a break sounds clumsy.

- **Lists:** *The programme aims to reduce costs, improve safety and increase access.* (three base verbs)
- **Paired conjunctions:** *both… and, either… or, not only… but also, whether… or.* The words that follow each part must match: *not only **to save time** but also **to reduce waste**.*
- **Comparisons:** *Cycling to work is cheaper than driving.* (gerund and gerund)

## Agreement traps

| Trap | Rule | Example |
| --- | --- | --- |
| *the number of* | singular | *The number of applicants **has** risen.* |
| *a number of* | plural | *A number of applicants **have** withdrawn.* |
| *each / every* | singular | *Each student **receives** a certificate.* |
| compound with *and* | plural | *Cost and quality **are** both important.* |
| *neither… nor* | verb agrees with nearer subject | *Neither the tutor nor the students **were** late.* |
| measurement | treated as a single amount | *Ten kilometres **is** a long walk.* |

## Wrong vs right

| Not parallel | Parallel |
| --- | --- |
| *The city plans to build a tram line, expanding the cycle paths and to plant trees.* | *The city plans to build a tram line, expand the cycle paths and plant trees.* |
| *Students can either study alone or by joining a group.* | *Students can either study alone or join a group.* |
| *The report is both detailed and has clear charts.* | *The report is both detailed and clearly illustrated.* |
| *The number of tourists have increased.* | *The number of tourists has increased.* |

## Worked example

Original: *Remote work allows employees to save commuting time, having more flexibility and they can spend more time with family.*

Problems: three list items have three different forms (*to save*, *having*, *they can spend*).

Revision: *Remote work allows employees to save commuting time, gain more flexibility and spend more time with family.*

A second example. Original: *Neither the manager nor the staff was aware of the changes.* Revision: *Neither the manager nor the staff were aware of the changes.* The verb agrees with the nearer subject, *staff* (plural here).

## Editing checklist for paragraphs

1. Underline each subject and its verb; check singular or plural.
2. Read each list aloud; do all items start with the same form?
3. Check paired words such as *both… and* and *not only… but also*.
4. Check tense against time markers.

## Practice routine

Take a paragraph you wrote last week and edit it with the four steps above. Count the errors you find and keep a personal list of your three most frequent ones.

## Review checklist

- [ ] All items in my lists have the same form.
- [ ] After paired conjunctions, both sides match.
- [ ] I used *the number of* with a singular verb.
- [ ] I checked *each* and *every* for singular agreement.
- [ ] I checked compound subjects and *neither… nor*.
- [ ] I proofread for tense and agreement last.$md$, 20, '40000000-0000-4000-8501-000000000008'),
('31000000-0000-4000-8502-000000000014', '30000000-0000-4000-8502-000000000001', 1, 'Describing People, Places & Things with Relative Clauses', $md$# Describing People, Places & Things with Relative Clauses

## Learning goals

- Use *who*, *which*, *that*, *where* and *whose* to add information.
- Decide when commas are needed.
- Speak and write longer, more natural sentences about everyday topics.

## Why relative clauses help

Short sentences such as *I have a friend. She lives in Canada. She teaches music.* sound choppy. A relative clause joins the information into one smooth sentence: *I have a friend who lives in Canada and teaches music.* Relative clauses are common in everyday conversation, emails, reviews and descriptions.

## Choosing the pronoun

| Pronoun | Used for | Example |
| --- | --- | --- |
| **who** | people | *The woman who owns the shop is very kind.* |
| **which** | things and animals | *I bought a jacket which was on sale.* |
| **that** | people or things (defining only) | *The book that you lent me was great.* |
| **where** | places | *This is the café where we first met.* |
| **whose** | possession | *I met a man whose brother plays football.* |

## Defining and non-defining

- A **defining** clause tells us *which* person or thing: *The student who sits next to me is from Brazil.* No commas.
- A **non-defining** clause gives *extra* information: *My sister, who lives in Dublin, is a nurse.* Commas on both sides, and **no *that***.

In defining clauses you can leave out *who/which/that* when it is the object: *The film (that) we watched was long.* You cannot leave it out when it is the subject: *The man **who** called you left a message.*

## Wrong vs right

| Incorrect | Correct |
| --- | --- |
| *The man who he lives next door is friendly.* | *The man who lives next door is friendly.* |
| *This is the house where I grew up in.* | *This is the house where I grew up.* / *This is the house which I grew up in.* |
| *My brother, that lives in Spain, is a chef.* | *My brother, who lives in Spain, is a chef.* |
| *She is the girl which won the prize.* | *She is the girl who won the prize.* |

## Worked examples

1. Join: *I have a neighbour. He plays the violin every evening.* → *I have a neighbour who plays the violin every evening.*
2. Join: *We stayed in a hotel. It had a view of the sea.* → *We stayed in a hotel which had a view of the sea.*
3. Join: *That is the town. My grandparents were born there.* → *That is the town where my grandparents were born.*
4. Join: *I know a girl. Her father is a pilot.* → *I know a girl whose father is a pilot.*

## Speaking practice

Describe your favourite place using three relative clauses: *It's a café where…, It has a garden which…, The owner, who…* Record yourself and listen for pauses and errors.

## Review checklist

- [ ] I used *who* for people and *which* for things.
- [ ] I did not repeat the subject after *who* or *which*.
- [ ] I used commas for extra information.
- [ ] I did not use *that* after a comma.
- [ ] I used *where* for places without an extra preposition.
- [ ] I completed the Relative Clauses drill to check my answers.$md$, 18, '40000000-0000-4000-8501-000000000004'),
('31000000-0000-4000-8502-000000000015', '30000000-0000-4000-8502-000000000001', 2, 'Articles & Prepositions in Everyday English', $md$# Articles & Prepositions in Everyday English

## Learning goals

- Choose *a*, *an*, *the* or no article with confidence.
- Use common prepositions of time, place and movement correctly.
- Learn frequent verb + preposition combinations as chunks.

## Articles: the main rules

- **a / an:** first mention of a singular countable noun, or "one of many": *I saw a dog in the park.* Use *an* before a vowel **sound**: *an hour, an umbrella, a university*.
- **the:** both speaker and listener know which one: *The dog was brown.* Also for unique things (*the sun, the internet*) and superlatives (*the best*).
- **no article:** plural or uncountable nouns in general: *Dogs are loyal. Music helps me relax.*

Common exceptions: we say *go to school / work / bed*, *by bus / train*, *at home*, and *in hospital* (British English).

## Prepositions of time and place

| Preposition | Use | Example |
| --- | --- | --- |
| **at** | exact time, specific point | *at 7 o'clock, at the bus stop, at night* |
| **on** | days, dates, surfaces | *on Monday, on 5 May, on the table* |
| **in** | months, years, seasons, enclosed spaces | *in July, in 2020, in the kitchen* |

## Movement and common chunks

- *to* shows direction: *We went to the market.*
- *from* shows the starting point: *a letter from my uncle.*
- Verb + preposition: *depend on, listen to, wait for, look at, good at, interested in, afraid of.*

## Wrong vs right

| Incorrect | Correct |
| --- | --- |
| *I have a breakfast at 8.* | *I have breakfast at 8.* |
| *She is good in cooking.* | *She is good at cooking.* |
| *We arrived to the station at 6.* | *We arrived at the station at 6.* |
| *I will meet you in Monday.* | *I will meet you on Monday.* |
| *He is the engineer from a big company.* | *He is an engineer at a big company.* |
| *I like the music.* (in general) | *I like music.* |

## Worked examples

1. *My sister works in (a / the) bank near (a / the) station.* → *a bank* (new information), *the station* (known place).
2. *I'm interested (in / on) photography.* → **in**.
3. *The meeting is (at / on / in) Thursday morning.* → **on**; *in the morning* but *on Thursday morning*.
4. *She plays (the / —) violin and loves (the / —) classical music.* → *the violin* and *classical music*.

## Practice routine

Write five sentences about your day using at, on and in. Then rewrite each with a different noun and check article choices. Keep a notebook of preposition chunks such as *depend on* and learn them as whole phrases.

## Review checklist

- [ ] I used *a/an* for first mention and *the* for known items.
- [ ] I used no article for general plural and uncountable nouns.
- [ ] I chose *at/on/in* correctly for time and place.
- [ ] I learned verb + preposition combinations as chunks.
- [ ] I checked *an* before vowel sounds.
- [ ] I completed the Articles & Prepositions drill.$md$, 16, '40000000-0000-4000-8501-000000000007'),
('31000000-0000-4000-8502-000000000016', '30000000-0000-4000-8502-000000000001', 3, 'Reading Short Texts for the Main Idea', $md$# Reading Short Texts for the Main Idea

## Learning goals

- Identify the main idea of a short text in under a minute.
- Separate main ideas from supporting details and examples.
- Guess unknown words from context without a dictionary.

## What is the main idea?

The **main idea** is the single message the writer wants you to remember. Everything else, such as examples, numbers and opinions, supports it. In everyday reading (news items, blog posts, notices, product reviews) knowing the main idea helps you decide whether to read further, and it makes detail easier to remember.

## A quick three-step method

1. **Look at the title and any pictures.** They give the topic.
2. **Read the first and last sentence.** The main idea is often there.
3. **Ask: what is this mostly about?** Complete the sentence *This text is mostly about…* in one line.

## Main idea or detail?

| Main idea | Supporting detail |
| --- | --- |
| *Many small shops in the town are closing.* | *Three shops closed last month.* |
| *Cycling to work has several benefits.* | *Maria saves 20 minutes every morning.* |
| *The new library is more than a place for books.* | *It also has a café.* |

## Guessing unknown words

Use these clues around the word:

- **Examples:** *Citrus fruits, such as lemons and oranges…* tells you that *citrus* means a kind of fruit.
- **Contrast:** *Unlike his talkative brother, Tom is reserved.* *Reserved* means quiet.
- **Word parts:** *unhappy* = not happy; *rewrite* = write again.
- **Part of speech:** decide if the word is a noun, verb or adjective, then think of a word that fits.

## Wrong vs right habits

| Weak habit | Better habit |
| --- | --- |
| Stopping at every unknown word | Underline it, guess, keep reading |
| Choosing an answer because one word matches the text | Check that the whole answer matches the main message |
| Choosing a very specific option | Choose the option that covers the whole text |
| Reading only the first sentence | Check the last sentence as well |

## Worked example

Fictional notice:

*"Willow Street Community Garden needs volunteers! The garden, which opened two years ago, grows vegetables for local families. Anyone can help: you can plant seeds, water plants or sell produce at the Saturday market. No experience is necessary, and tools are provided. Come on Saturday morning and bring a friend."*

Question: "What is the notice mostly about?"
A) How to grow vegetables  B) A request for volunteers at a garden  C) The opening of a market

The answer is **B**. Option A mentions a detail (growing), and option C refers to only one activity (the market). The first sentence and the last sentence both ask people to help.

## Practice routine

Read one short article daily. Cover the text and write a one-sentence summary. Then compare it with the title. If your summary is longer than 15 words, it probably includes details.

## Review checklist

- [ ] I read the title and first and last sentence.
- [ ] I wrote one sentence beginning "This text is mostly about…".
- [ ] I did not confuse details with the main idea.
- [ ] I guessed unknown words from context.
- [ ] I chose answers that cover the whole text.
- [ ] I practised with a short text every day.$md$, 18, '40000000-0000-4000-8101-000000000005'),
('31000000-0000-4000-8502-000000000017', '30000000-0000-4000-8502-000000000001', 4, 'Reading Emails, Notices & Timetables for Detail', $md$# Reading Emails, Notices & Timetables for Detail

## Learning goals

- Find specific information in everyday documents quickly.
- Read dates, times, prices and instructions accurately.
- Notice words that change meaning, such as *except*, *only* and *unless*.

## Everyday documents

At B1 level, you are expected to read emails, notices, advertisements, menus and timetables. These documents are short but dense: every number or condition might matter. The goal is not to read everything but to **locate and check** the detail you need.

## Method for detail questions

1. **Read the question first.** Decide what you need: a time, a price, a place or a rule.
2. **Scan for the keyword** or number format (*£*, *a.m.*, a date).
3. **Read the whole sentence** around it, including the words before and after.
4. **Check conditions** such as *except*, *only*, *unless*, *at least*, *no later than*.

## Reading numbers and time

| Written | Spoken |
| --- | --- |
| 14:30 | half past two in the afternoon |
| 09/05 | 9 May (UK) or 5 September (US): check the context |
| £4.50 | four pounds fifty |
| Mon–Fri | Monday to Friday |
| 10% off | ten per cent discount |

## Words that change the answer

- **except:** *Open daily except Sunday.* Not open on Sunday.
- **only:** *Only members may enter.* Others cannot.
- **unless:** *The class goes ahead unless fewer than four people register.*
- **at least / at most:** *You must be at least 16* means 16 or older.
- **no later than:** *Reply no later than Friday* means by Friday.

## Wrong vs right reading

| Document says | Common mistake | Correct understanding |
| --- | --- | --- |
| "The pool is open 7 a.m.–9 p.m. daily except Tuesday." | The pool is open on Tuesday | It is closed on Tuesday |
| "Children under 5 swim free." | A 5-year-old swims free | Only children younger than 5 swim free |
| "Bring your ticket or confirmation email." | Both are required | Either one is enough |
| "Registration closes on 12 June at noon." | You can register in the afternoon of 12 June | The deadline is noon |

## Worked example

Fictional email:

*Hi Priya, the book club meets on the first Thursday of each month at 6.30 p.m. in Room 4 of the library. This month we meet on 3 October. Please read chapters 1–5, and bring a snack to share if you can. If you cannot come, let Dan know by Tuesday. See you there! Marta*

Questions and answers:
- What time does the meeting start? **6.30 p.m.**
- Where is it? **Room 4 of the library.**
- What must Priya do if she cannot attend? **Tell Dan by Tuesday.**
- Is the snack compulsory? **No**, the email says "if you can".

## Practice routine

Collect ten real notices or timetables (online or in town). Write three questions for each and exchange them with a friend. Always underline the word that decides the answer.

## Review checklist

- [ ] I read the question before the document.
- [ ] I scanned for the keyword or number.
- [ ] I read the whole sentence around my answer.
- [ ] I checked words like *except*, *only* and *unless*.
- [ ] I double-checked dates, times and prices.
- [ ] I wrote answers exactly as the document gives them.$md$, 18, '40000000-0000-4000-8101-000000000006')
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "ContentMd" = EXCLUDED."ContentMd", "DurationMin" = EXCLUDED."DurationMin", "QuizExamId" = EXCLUDED."QuizExamId";

COMMIT;
