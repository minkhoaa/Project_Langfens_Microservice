-- =============================================================================
-- Clean-Room Original Multi-Skill Practice Exams (Reading + Listening + Grammar)
-- Target DB: exam-db
-- =============================================================================

BEGIN;

-- 1) Clean-Room Academic Reading Practice Exam
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES (
  '40000000-0000-4000-8000-000000000001',
  'ielts-reading-clean-urban-microgrids',
  'Urban Microgrids and Resilient Energy',
  'Original clean-room IELTS Academic Reading passage covering decentralized energy storage, True/False/Not Given, and Summary Completion.',
  'IELTS', 'B2', 'PUBLISHED', 20, 'PUBLIC', NOW()
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "DescriptionMd" = EXCLUDED."DescriptionMd",
  "Category" = EXCLUDED."Category",
  "Status" = 'PUBLISHED',
  "VisibilityScope" = 'PUBLIC';

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd", "PassageMd")
VALUES (
  '41000000-0000-4000-8000-000000000001',
  '40000000-0000-4000-8000-000000000001',
  1,
  'Passage 1: Urban Microgrids',
  'Read the passage and answer Questions 1–4.',
  E'## Urban Microgrids and Resilient Energy\n\nModern cities increasingly rely on localized microgrids—self-contained electrical networks capable of operating either connected to the national grid or independently during outages. By pairing rooftop solar arrays with community battery banks, neighbourhoods can stabilize peak demand while reducing transmission losses over long-distance power lines.\n\nCritics initially argued that battery manufacturing costs would prevent widespread adoption. However, steep declines in lithium-iron-phosphate cell prices over the past decade have made neighbourhood-scale storage economically viable for hospitals, university campuses, and transit hubs.'
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "PassageMd" = EXCLUDED."PassageMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd")
VALUES
('42000000-0000-4000-8000-000000000001', '41000000-0000-4000-8000-000000000001', 1, 1, 2, 'Choose TRUE, FALSE, or NOT GIVEN.'),
('42000000-0000-4000-8000-000000000002', '41000000-0000-4000-8000-000000000001', 2, 3, 4, 'Complete each sentence with ONE WORD from the passage.')
ON CONFLICT ("Id") DO UPDATE SET
  "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "BlankAcceptTexts")
VALUES
(
  '43000000-0000-4000-8000-000000000001',
  '41000000-0000-4000-8000-000000000001',
  '42000000-0000-4000-8000-000000000001',
  1, 'TRUE_FALSE_NOT_GIVEN', 'READING', 2,
  'Microgrids must remain disconnected from the national grid at all times.',
  'Paragraph 1 states microgrids can operate either connected to the national grid or independently.',
  'qtype.true_false_not_given', NULL
),
(
  '43000000-0000-4000-8000-000000000002',
  '41000000-0000-4000-8000-000000000001',
  '42000000-0000-4000-8000-000000000001',
  2, 'TRUE_FALSE_NOT_GIVEN', 'READING', 2,
  'Battery prices have fallen significantly over the last ten years.',
  'Paragraph 2 notes steep declines in lithium-iron-phosphate cell prices over the past decade.',
  'qtype.true_false_not_given', NULL
),
(
  '43000000-0000-4000-8000-000000000003',
  '41000000-0000-4000-8000-000000000001',
  '42000000-0000-4000-8000-000000000002',
  3, 'SUMMARY_COMPLETION', 'READING', 2,
  'Combining rooftop solar with community battery banks helps stabilize peak [1].',
  'Paragraph 1: "stabilize peak demand".',
  'qtype.summary_completion', '{"1": ["demand"]}'::jsonb
),
(
  '43000000-0000-4000-8000-000000000004',
  '41000000-0000-4000-8000-000000000001',
  '42000000-0000-4000-8000-000000000002',
  4, 'SUMMARY_COMPLETION', 'READING', 2,
  'Neighbourhood storage is now viable for hospitals, university campuses, and transit [1].',
  'Paragraph 2: "transit hubs".',
  'qtype.summary_completion', '{"1": ["hubs"]}'::jsonb
)
ON CONFLICT ("Id") DO UPDATE SET
  "PromptMd" = EXCLUDED."PromptMd",
  "KcTag" = EXCLUDED."KcTag";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8000-000000000001', '43000000-0000-4000-8000-000000000001', 1, 'TRUE', false),
('44000000-0000-4000-8000-000000000002', '43000000-0000-4000-8000-000000000001', 2, 'FALSE', true),
('44000000-0000-4000-8000-000000000003', '43000000-0000-4000-8000-000000000001', 3, 'NOT GIVEN', false),
('44000000-0000-4000-8000-000000000004', '43000000-0000-4000-8000-000000000002', 1, 'TRUE', true),
('44000000-0000-4000-8000-000000000005', '43000000-0000-4000-8000-000000000002', 2, 'FALSE', false),
('44000000-0000-4000-8000-000000000006', '43000000-0000-4000-8000-000000000002', 3, 'NOT GIVEN', false)
ON CONFLICT ("Id") DO UPDATE SET
  "ContentMd" = EXCLUDED."ContentMd",
  "IsCorrect" = EXCLUDED."IsCorrect";

-- 2) Clean-Room Listening Practice Exam (self-hosted audio, no YouTube)
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES (
  '40000000-0000-4000-8000-000000000002',
  'ielts-listening-clean-library-orientation',
  'University Library Orientation',
  'Original clean-room IELTS Listening Section 1/2 practice with self-hosted audio.',
  'IELTS', 'B1', 'PUBLISHED', 15, 'PUBLIC', NOW()
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "Category" = EXCLUDED."Category",
  "Status" = 'PUBLISHED',
  "VisibilityScope" = 'PUBLIC';

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd", "AudioUrl", "TranscriptMd")
VALUES (
  '41000000-0000-4000-8000-000000000002',
  '40000000-0000-4000-8000-000000000002',
  1,
  'Section 1: Library Membership Desk',
  'Listen to the librarian explaining borrowing limits and opening hours.',
  '/media/audio/library-orientation-section1.mp3',
  E'**Librarian:** Welcome to the Central Library. Undergraduate students may borrow up to twelve books at a time for three weeks. Our quiet study floor closes at ten p.m. on weekdays.'
)
ON CONFLICT ("Id") DO UPDATE SET
  "AudioUrl" = EXCLUDED."AudioUrl",
  "TranscriptMd" = EXCLUDED."TranscriptMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd")
VALUES
('42000000-0000-4000-8000-000000000003', '41000000-0000-4000-8000-000000000002', 1, 1, 2, 'Answer Questions 1–2.')
ON CONFLICT ("Id") DO NOTHING;

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "BlankAcceptTexts", "ShortAnswerAcceptTexts")
VALUES
(
  '43000000-0000-4000-8000-000000000005',
  '41000000-0000-4000-8000-000000000002',
  '42000000-0000-4000-8000-000000000003',
  1, 'MULTIPLE_CHOICE_SINGLE', 'LISTENING', 1,
  'How many books can an undergraduate borrow at one time?',
  'The librarian states undergraduates may borrow up to twelve books at a time.',
  'qtype.mcq_single', NULL, NULL
),
(
  '43000000-0000-4000-8000-000000000006',
  '41000000-0000-4000-8000-000000000002',
  '42000000-0000-4000-8000-000000000003',
  2, 'SHORT_ANSWER', 'LISTENING', 1,
  'For how many weeks can borrowed books be kept?',
  'The loan period is three weeks.',
  'qtype.short_answer', NULL, ARRAY['3', 'three', '3 weeks', 'three weeks']
)
ON CONFLICT ("Id") DO UPDATE SET
  "PromptMd" = EXCLUDED."PromptMd",
  "KcTag" = EXCLUDED."KcTag",
  "BlankAcceptTexts" = EXCLUDED."BlankAcceptTexts",
  "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8000-000000000007', '43000000-0000-4000-8000-000000000005', 1, 'Eight', false),
('44000000-0000-4000-8000-000000000008', '43000000-0000-4000-8000-000000000005', 2, 'Twelve', true),
('44000000-0000-4000-8000-000000000009', '43000000-0000-4000-8000-000000000005', 3, 'Fifteen', false)
ON CONFLICT ("Id") DO UPDATE SET
  "ContentMd" = EXCLUDED."ContentMd",
  "IsCorrect" = EXCLUDED."IsCorrect";

-- 3) Clean-Room Grammar Practice Drill 1: Concession & Complex Clauses
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES (
  '40000000-0000-4000-8000-000000000003',
  'ielts-grammar-concession-complex-clauses',
  'IELTS Grammar Drill: Concession & Complex Clauses',
  'Master Band 7+ complex sentence control: despite vs. although, defining vs. non-defining relative clauses, second conditionals, and academic passive voice.',
  'GRAMMAR', 'B2', 'PUBLISHED', 10, 'PUBLIC', NOW()
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "DescriptionMd" = EXCLUDED."DescriptionMd",
  "Category" = EXCLUDED."Category",
  "Level" = EXCLUDED."Level",
  "Status" = 'PUBLISHED',
  "DurationMin" = EXCLUDED."DurationMin",
  "VisibilityScope" = 'PUBLIC';

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES (
  '41000000-0000-4000-8000-000000000003',
  '40000000-0000-4000-8000-000000000003',
  1,
  'Concession, Clauses & Passive Voice',
  'Answer all 5 grammar items. Read each sentence carefully for clause structure, punctuation, and tense clues.'
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd")
VALUES
('42000000-0000-4000-8000-000000000004', '41000000-0000-4000-8000-000000000003', 1, 1, 3, 'Choose the option that completes each academic sentence accurately.'),
('42000000-0000-4000-8000-000000000005', '41000000-0000-4000-8000-000000000003', 2, 4, 5, 'Type the missing grammatical form to complete each sentence accurately.')
ON CONFLICT ("Id") DO UPDATE SET
  "StartIdx" = EXCLUDED."StartIdx",
  "EndIdx" = EXCLUDED."EndIdx",
  "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "BlankAcceptTexts", "ShortAnswerAcceptTexts")
VALUES
(
  '43000000-0000-4000-8000-000000000011',
  '41000000-0000-4000-8000-000000000003',
  '42000000-0000-4000-8000-000000000004',
  1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2,
  'Choose the best connector: ____ facing severe budget cuts, the public library expanded its digital archive.',
  '**Rule:** Follow **despite / in spite of** with a noun phrase or gerund (`-ing`), never a full subject-verb clause. Here, "facing severe budget cuts" is a gerund phrase, so **Despite** is required.',
  'gram.concession', NULL, NULL
),
(
  '43000000-0000-4000-8000-000000000012',
  '41000000-0000-4000-8000-000000000003',
  '42000000-0000-4000-8000-000000000004',
  2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2,
  'Choose the best relative pronoun: The municipal solar plant, ____ supplies power to three hospitals, was upgraded last year.',
  '**Rule:** Non-defining relative clauses (set off by commas) provide extra information and must use **which** for things or **who** for people — never **that**.',
  'gram.relative_clause', NULL, NULL
),
(
  '43000000-0000-4000-8000-000000000013',
  '41000000-0000-4000-8000-000000000003',
  '42000000-0000-4000-8000-000000000004',
  3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2,
  'Choose the correct verb form: If regional governments ____ more in rail freight, highway emissions would decline noticeably.',
  '**Rule:** A second conditional expresses a hypothetical present or future scenario using **If + past simple** paired with **would/could/might + base verb**.',
  'gram.conditional', NULL, NULL
),
(
  '43000000-0000-4000-8000-000000000014',
  '41000000-0000-4000-8000-000000000003',
  '42000000-0000-4000-8000-000000000005',
  4, 'SHORT_ANSWER', 'GRAMMAR', 2,
  'Complete with ONE conjunction (although or despite): ____ battery costs fell sharply over the decade, rural grid upgrades remained slow.',
  '**Rule:** Because "battery costs fell sharply" is a full clause (subject + finite verb), use a subordinating conjunction such as **Although** (or *Even though*), not *despite*.',
  'gram.concession', NULL, ARRAY['Although', 'although', 'Even though', 'even though', 'Though', 'though']
),
(
  '43000000-0000-4000-8000-000000000015',
  '41000000-0000-4000-8000-000000000003',
  '42000000-0000-4000-8000-000000000005',
  5, 'SHORT_ANSWER', 'GRAMMAR', 2,
  'Complete with the present simple passive of "roast" (two words): After the coffee beans are harvested and dried, they ____ at high temperatures before packaging.',
  '**Rule:** In IELTS process descriptions, use **be + past participle (V3)** when the subject receives the action. Plural subject "they" requires **are roasted**.',
  'gram.passive', NULL, ARRAY['are roasted']
)
ON CONFLICT ("Id") DO UPDATE SET
  "PromptMd" = EXCLUDED."PromptMd",
  "ExplanationMd" = EXCLUDED."ExplanationMd",
  "KcTag" = EXCLUDED."KcTag",
  "BlankAcceptTexts" = EXCLUDED."BlankAcceptTexts",
  "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8000-000000000101', '43000000-0000-4000-8000-000000000011', 1, 'Although', false),
('44000000-0000-4000-8000-000000000102', '43000000-0000-4000-8000-000000000011', 2, 'Despite', true),
('44000000-0000-4000-8000-000000000103', '43000000-0000-4000-8000-000000000011', 3, 'Whereas', false),
('44000000-0000-4000-8000-000000000104', '43000000-0000-4000-8000-000000000011', 4, 'Even though', false),
('44000000-0000-4000-8000-000000000105', '43000000-0000-4000-8000-000000000012', 1, 'that', false),
('44000000-0000-4000-8000-000000000106', '43000000-0000-4000-8000-000000000012', 2, 'which', true),
('44000000-0000-4000-8000-000000000107', '43000000-0000-4000-8000-000000000012', 3, 'what', false),
('44000000-0000-4000-8000-000000000108', '43000000-0000-4000-8000-000000000012', 4, 'whom', false),
('44000000-0000-4000-8000-000000000109', '43000000-0000-4000-8000-000000000013', 1, 'invest', false),
('44000000-0000-4000-8000-000000000110', '43000000-0000-4000-8000-000000000013', 2, 'invested', true),
('44000000-0000-4000-8000-000000000111', '43000000-0000-4000-8000-000000000013', 3, 'will invest', false),
('44000000-0000-4000-8000-000000000112', '43000000-0000-4000-8000-000000000013', 4, 'would invest', false)
ON CONFLICT ("Id") DO UPDATE SET
  "ContentMd" = EXCLUDED."ContentMd",
  "IsCorrect" = EXCLUDED."IsCorrect";

-- 4) Clean-Room Grammar Practice Drill 2: Tense, Subject-Verb Agreement & Articles
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES (
  '40000000-0000-4000-8000-000000000004',
  'ielts-grammar-tense-agreement-articles',
  'IELTS Grammar Drill: Tense, Subject-Verb Agreement & Articles',
  'Sharpen Band 7+ grammatical accuracy across gerund subjects, past simple vs. present perfect time anchors, articles (a/an/the), and reflexive pronouns.',
  'GRAMMAR', 'B2', 'PUBLISHED', 10, 'PUBLIC', NOW()
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "DescriptionMd" = EXCLUDED."DescriptionMd",
  "Category" = EXCLUDED."Category",
  "Level" = EXCLUDED."Level",
  "Status" = 'PUBLISHED',
  "DurationMin" = EXCLUDED."DurationMin",
  "VisibilityScope" = 'PUBLIC';

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES (
  '41000000-0000-4000-8000-000000000004',
  '40000000-0000-4000-8000-000000000004',
  1,
  'Agreement, Tenses, Articles & Pronouns',
  'Answer all 5 grammar items focusing on subject-verb agreement, time anchors, articles, and reflexive reference.'
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd")
VALUES
('42000000-0000-4000-8000-000000000006', '41000000-0000-4000-8000-000000000004', 1, 1, 3, 'Choose the grammatically accurate option for each sentence.'),
('42000000-0000-4000-8000-000000000007', '41000000-0000-4000-8000-000000000004', 2, 4, 5, 'Type the exact word required to complete each sentence.')
ON CONFLICT ("Id") DO UPDATE SET
  "StartIdx" = EXCLUDED."StartIdx",
  "EndIdx" = EXCLUDED."EndIdx",
  "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "BlankAcceptTexts", "ShortAnswerAcceptTexts")
VALUES
(
  '43000000-0000-4000-8000-000000000021',
  '41000000-0000-4000-8000-000000000004',
  '42000000-0000-4000-8000-000000000006',
  1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2,
  'Choose the correct verb: Investing in neighborhood battery storage ____ communities to maintain power during storms.',
  '**Rule:** A gerund phrase ("Investing in neighborhood battery storage") acts as a **singular** subject, so it takes a singular third-person verb (**allows**).',
  'gram.gerund_subject', NULL, NULL
),
(
  '43000000-0000-4000-8000-000000000022',
  '41000000-0000-4000-8000-000000000004',
  '42000000-0000-4000-8000-000000000006',
  2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2,
  'Choose the correct tense: Since 2016, the share of electricity generated from renewable sources ____ by nearly forty percent.',
  '**Rule:** Time markers such as **since + past year** connect a past starting point to the present, requiring the **present perfect** (**has risen**).',
  'gram.tense', NULL, NULL
),
(
  '43000000-0000-4000-8000-000000000023',
  '41000000-0000-4000-8000-000000000004',
  '42000000-0000-4000-8000-000000000006',
  3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2,
  'Choose the correct article: The committee published ____ objective analysis of urban congestion policies.',
  '**Rule:** Use **an** before a singular countable noun phrase beginning with a vowel sound ("**an** objective analysis") when mentioning it for the first time.',
  'gram.article', NULL, NULL
),
(
  '43000000-0000-4000-8000-000000000024',
  '41000000-0000-4000-8000-000000000004',
  '42000000-0000-4000-8000-000000000007',
  4, 'SHORT_ANSWER', 'GRAMMAR', 2,
  'Complete with the past simple form of "expand" (one word): Last year, the university library ____ its quiet study floor to seat 200 more students.',
  '**Rule:** A finished past time marker (**Last year**) requires the **past simple** (**expanded**), not the present perfect (*has expanded*).',
  'gram.tense', NULL, ARRAY['expanded']
),
(
  '43000000-0000-4000-8000-000000000025',
  '41000000-0000-4000-8000-000000000004',
  '42000000-0000-4000-8000-000000000007',
  5, 'SHORT_ANSWER', 'GRAMMAR', 2,
  'Complete with the correct reflexive pronoun (one word): Modern microgrids can isolate ____ from the national grid automatically during a storm.',
  '**Rule:** Use a **reflexive pronoun** when the subject and object refer to the same entity. Plural subject "Modern microgrids" requires **themselves**.',
  'gram.pronoun', NULL, ARRAY['themselves']
)
ON CONFLICT ("Id") DO UPDATE SET
  "PromptMd" = EXCLUDED."PromptMd",
  "ExplanationMd" = EXCLUDED."ExplanationMd",
  "KcTag" = EXCLUDED."KcTag",
  "BlankAcceptTexts" = EXCLUDED."BlankAcceptTexts",
  "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8000-000000000201', '43000000-0000-4000-8000-000000000021', 1, 'allow', false),
('44000000-0000-4000-8000-000000000202', '43000000-0000-4000-8000-000000000021', 2, 'allows', true),
('44000000-0000-4000-8000-000000000203', '43000000-0000-4000-8000-000000000021', 3, 'are allowing', false),
('44000000-0000-4000-8000-000000000204', '43000000-0000-4000-8000-000000000021', 4, 'have allowed', false),
('44000000-0000-4000-8000-000000000205', '43000000-0000-4000-8000-000000000022', 1, 'rose', false),
('44000000-0000-4000-8000-000000000206', '43000000-0000-4000-8000-000000000022', 2, 'has risen', true),
('44000000-0000-4000-8000-000000000207', '43000000-0000-4000-8000-000000000022', 3, 'was rising', false),
('44000000-0000-4000-8000-000000000208', '43000000-0000-4000-8000-000000000022', 4, 'had risen', false),
('44000000-0000-4000-8000-000000000209', '43000000-0000-4000-8000-000000000023', 1, 'a', false),
('44000000-0000-4000-8000-000000000210', '43000000-0000-4000-8000-000000000023', 2, 'an', true),
('44000000-0000-4000-8000-000000000211', '43000000-0000-4000-8000-000000000023', 3, 'the', false),
('44000000-0000-4000-8000-000000000212', '43000000-0000-4000-8000-000000000023', 4, 'no article', false)
ON CONFLICT ("Id") DO UPDATE SET
  "ContentMd" = EXCLUDED."ContentMd",
  "IsCorrect" = EXCLUDED."IsCorrect";

COMMIT;
