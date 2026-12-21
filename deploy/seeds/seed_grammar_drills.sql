-- =============================================================================
-- Clean-Room Grammar Practice Drills (6 drills, 60 questions)
-- Target DB: exam-db. Drill IDs 40000000-0000-4000-8501-000000000003..08
-- (…01 and …02 are reserved and intentionally unused here). Idempotent upserts.
-- =============================================================================

BEGIN;

-- Drill 3: Grammar Drill: Concession & Contrast Connectors (B1)
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES ('40000000-0000-4000-8501-000000000003', 'grammar-drill-concession-contrast-connectors', 'Grammar Drill: Concession & Contrast Connectors', 'Practise although, despite, in spite of, whereas, however and nevertheless: which words take a clause, which take a noun or gerund, and how to punctuate them.', 'GRAMMAR', 'B1', 'PUBLISHED', 12, 'PUBLIC', NOW())
ON CONFLICT ("Id") DO UPDATE SET "Slug" = EXCLUDED."Slug", "Title" = EXCLUDED."Title", "DescriptionMd" = EXCLUDED."DescriptionMd", "Category" = EXCLUDED."Category", "Level" = EXCLUDED."Level", "Status" = 'PUBLISHED', "DurationMin" = EXCLUDED."DurationMin", "VisibilityScope" = 'PUBLIC', "UpdatedAt" = NOW();

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES ('41000000-0000-4000-8501-000000000003', '40000000-0000-4000-8501-000000000003', 1, 'Concession & Contrast', 'Answer all 10 items. Decide whether each gap needs a clause, a noun phrase or a sentence adverb.')
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd") VALUES
('42000000-0000-4000-8501-000000000031', '41000000-0000-4000-8501-000000000003', 1, 1, 7, 'Choose the option that completes each sentence accurately.'),
('42000000-0000-4000-8501-000000000032', '41000000-0000-4000-8501-000000000003', 2, 8, 10, 'Type the missing word or form to complete each sentence.')
ON CONFLICT ("Id") DO UPDATE SET "StartIdx" = EXCLUDED."StartIdx", "EndIdx" = EXCLUDED."EndIdx", "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "ShortAnswerAcceptTexts") VALUES
('43000000-0000-4000-8501-000000000301', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000031', 1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the best connector: ____ the heavy rain, the match went ahead.', '**Rule:** *Despite* is followed by a noun phrase (*the heavy rain*). *Although* needs a full clause; *however* is a sentence adverb.', 'gram.concession', NULL),
('43000000-0000-4000-8501-000000000302', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000031', 2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the best connector: ____ the rain was heavy, the match went ahead.', '**Rule:** *Although* introduces a full clause (*the rain was heavy*). *Despite*, *in spite of* and *because of* need a noun phrase or gerund.', 'gram.concession', NULL),
('43000000-0000-4000-8501-000000000303', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000031', 3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the best connector: The café was crowded; ____, we found a table quickly.', '**Rule:** *However* is a sentence adverb. After a semicolon it is followed by a comma and links two independent clauses.', 'gram.concession', NULL),
('43000000-0000-4000-8501-000000000304', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000031', 4, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the best connector: She passed the exam ____ studying very little.', '**Rule:** *Despite* + gerund (*studying*). *Although* and *even though* would need a subject and a verb.', 'gram.concession', NULL),
('43000000-0000-4000-8501-000000000305', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000031', 5, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the best connector: Tom enjoys cycling, ____ his brother prefers swimming.', '**Rule:** *Whereas* joins two clauses to show a contrast between two people or things. *Despite* and *in spite of* cannot link clauses.', 'gram.concession', NULL),
('43000000-0000-4000-8501-000000000306', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000031', 6, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the best connector: He felt tired. ____, he finished the report.', '**Rule:** *Nevertheless* starts a new sentence and is followed by a comma. *Although*, *despite* and *even though* cannot start a sentence on their own like this.', 'gram.concession', NULL),
('43000000-0000-4000-8501-000000000307', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000031', 7, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the correct form: In spite of ____ late, she caught the train.', '**Rule:** *In spite of* is followed by a noun phrase or a gerund: *being late*.', 'gram.concession', NULL),
('43000000-0000-4000-8501-000000000308', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000032', 8, 'SHORT_ANSWER', 'GRAMMAR', 1, 'Complete with one word (it begins with *a*): ____ it was cold, they swam in the sea.', '**Rule:** A clause (*it was cold*) follows the conjunction **although**. *Despite* would need a noun phrase.', 'gram.concession', ARRAY['although']),
('43000000-0000-4000-8501-000000000309', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000032', 9, 'SHORT_ANSWER', 'GRAMMAR', 1, 'Complete with one word: ____ the high price, many customers bought the phone.', '**Rule:** A noun phrase (*the high price*) follows **despite**. Do not write *despite of*.', 'gram.concession', ARRAY['despite']),
('43000000-0000-4000-8501-000000000310', '41000000-0000-4000-8501-000000000003', '42000000-0000-4000-8501-000000000032', 10, 'SHORT_ANSWER', 'GRAMMAR', 1, 'Complete with one word: Despite ____ ill, he went to work.', '**Rule:** After *despite*, use a gerund. The gerund of *be* is **being**.', 'gram.concession', ARRAY['being'])
ON CONFLICT ("Id") DO UPDATE SET "SectionId" = EXCLUDED."SectionId", "GroupId" = EXCLUDED."GroupId", "Idx" = EXCLUDED."Idx", "Type" = EXCLUDED."Type", "Skill" = EXCLUDED."Skill", "Difficulty" = EXCLUDED."Difficulty", "PromptMd" = EXCLUDED."PromptMd", "ExplanationMd" = EXCLUDED."ExplanationMd", "KcTag" = EXCLUDED."KcTag", "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8501-000000003011', '43000000-0000-4000-8501-000000000301', 1, 'Despite', true),
('44000000-0000-4000-8501-000000003012', '43000000-0000-4000-8501-000000000301', 2, 'Although', false),
('44000000-0000-4000-8501-000000003013', '43000000-0000-4000-8501-000000000301', 3, 'However', false),
('44000000-0000-4000-8501-000000003014', '43000000-0000-4000-8501-000000000301', 4, 'Because', false),
('44000000-0000-4000-8501-000000003021', '43000000-0000-4000-8501-000000000302', 1, 'Although', true),
('44000000-0000-4000-8501-000000003022', '43000000-0000-4000-8501-000000000302', 2, 'Despite', false),
('44000000-0000-4000-8501-000000003023', '43000000-0000-4000-8501-000000000302', 3, 'In spite of', false),
('44000000-0000-4000-8501-000000003024', '43000000-0000-4000-8501-000000000302', 4, 'Because of', false),
('44000000-0000-4000-8501-000000003031', '43000000-0000-4000-8501-000000000303', 1, 'however', true),
('44000000-0000-4000-8501-000000003032', '43000000-0000-4000-8501-000000000303', 2, 'although', false),
('44000000-0000-4000-8501-000000003033', '43000000-0000-4000-8501-000000000303', 3, 'despite', false),
('44000000-0000-4000-8501-000000003034', '43000000-0000-4000-8501-000000000303', 4, 'because', false),
('44000000-0000-4000-8501-000000003041', '43000000-0000-4000-8501-000000000304', 1, 'despite', true),
('44000000-0000-4000-8501-000000003042', '43000000-0000-4000-8501-000000000304', 2, 'although', false),
('44000000-0000-4000-8501-000000003043', '43000000-0000-4000-8501-000000000304', 3, 'however', false),
('44000000-0000-4000-8501-000000003044', '43000000-0000-4000-8501-000000000304', 4, 'even though', false),
('44000000-0000-4000-8501-000000003051', '43000000-0000-4000-8501-000000000305', 1, 'whereas', true),
('44000000-0000-4000-8501-000000003052', '43000000-0000-4000-8501-000000000305', 2, 'despite', false),
('44000000-0000-4000-8501-000000003053', '43000000-0000-4000-8501-000000000305', 3, 'in spite of', false),
('44000000-0000-4000-8501-000000003054', '43000000-0000-4000-8501-000000000305', 4, 'however', false),
('44000000-0000-4000-8501-000000003061', '43000000-0000-4000-8501-000000000306', 1, 'Nevertheless', true),
('44000000-0000-4000-8501-000000003062', '43000000-0000-4000-8501-000000000306', 2, 'Although', false),
('44000000-0000-4000-8501-000000003063', '43000000-0000-4000-8501-000000000306', 3, 'Despite', false),
('44000000-0000-4000-8501-000000003064', '43000000-0000-4000-8501-000000000306', 4, 'Even though', false),
('44000000-0000-4000-8501-000000003071', '43000000-0000-4000-8501-000000000307', 1, 'being', true),
('44000000-0000-4000-8501-000000003072', '43000000-0000-4000-8501-000000000307', 2, 'she was', false),
('44000000-0000-4000-8501-000000003073', '43000000-0000-4000-8501-000000000307', 3, 'was', false),
('44000000-0000-4000-8501-000000003074', '43000000-0000-4000-8501-000000000307', 4, 'to be', false)
ON CONFLICT ("Id") DO UPDATE SET "QuestionId" = EXCLUDED."QuestionId", "Idx" = EXCLUDED."Idx", "ContentMd" = EXCLUDED."ContentMd", "IsCorrect" = EXCLUDED."IsCorrect";

-- Drill 4: Grammar Drill: Relative Clauses (B2)
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES ('40000000-0000-4000-8501-000000000004', 'grammar-drill-relative-clauses', 'Grammar Drill: Relative Clauses', 'Choose who, which, whose, whom and where correctly, and punctuate defining and non-defining relative clauses.', 'GRAMMAR', 'B2', 'PUBLISHED', 12, 'PUBLIC', NOW())
ON CONFLICT ("Id") DO UPDATE SET "Slug" = EXCLUDED."Slug", "Title" = EXCLUDED."Title", "DescriptionMd" = EXCLUDED."DescriptionMd", "Category" = EXCLUDED."Category", "Level" = EXCLUDED."Level", "Status" = 'PUBLISHED', "DurationMin" = EXCLUDED."DurationMin", "VisibilityScope" = 'PUBLIC', "UpdatedAt" = NOW();

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES ('41000000-0000-4000-8501-000000000004', '40000000-0000-4000-8501-000000000004', 1, 'Relative Clauses', 'Answer all 10 items. Check the noun being described and whether the clause is essential or extra information.')
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd") VALUES
('42000000-0000-4000-8501-000000000041', '41000000-0000-4000-8501-000000000004', 1, 1, 7, 'Choose the option that completes each sentence accurately.'),
('42000000-0000-4000-8501-000000000042', '41000000-0000-4000-8501-000000000004', 2, 8, 10, 'Type the missing word or form to complete each sentence.')
ON CONFLICT ("Id") DO UPDATE SET "StartIdx" = EXCLUDED."StartIdx", "EndIdx" = EXCLUDED."EndIdx", "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "ShortAnswerAcceptTexts") VALUES
('43000000-0000-4000-8501-000000000401', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000041', 1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the best relative pronoun: The scientist ____ discovered the compound won a national prize.', '**Rule:** Use **who** for a person that is the subject of the clause (*who discovered*).', 'gram.relative_clause', NULL),
('43000000-0000-4000-8501-000000000402', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000041', 2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the best relative pronoun: The report, ____ was published in May, raised several concerns.', '**Rule:** A non-defining clause (inside commas) uses **which** for things. *That* cannot be used after a comma.', 'gram.relative_clause', NULL),
('43000000-0000-4000-8501-000000000403', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000041', 3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the best relative word: This is the town ____ my grandparents were born.', '**Rule:** Use **where** for a place when the clause has its own subject and verb (*my grandparents were born*).', 'gram.relative_clause', NULL),
('43000000-0000-4000-8501-000000000404', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000041', 4, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the best relative pronoun: She is a researcher ____ work on coral reefs is widely cited.', '**Rule:** **Whose** shows possession (*her work*) and is followed by a noun.', 'gram.relative_clause', NULL),
('43000000-0000-4000-8501-000000000405', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000041', 5, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Which sentence is punctuated correctly?', '**Rule:** A non-defining relative clause is enclosed by a pair of commas, one before *which* and one after the clause.', 'gram.relative_clause', NULL),
('43000000-0000-4000-8501-000000000406', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000041', 6, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Which sentence is grammatically correct?', '**Rule:** Do not repeat the subject after the relative pronoun (*who they passed*), and use *who* for people.', 'gram.relative_clause', NULL),
('43000000-0000-4000-8501-000000000407', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000041', 7, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the best relative pronoun: The book ____ I borrowed from the library was overdue.', '**Rule:** In a defining clause, **that** can refer to things. *Who* is for people, *whose* for possession and *where* for places.', 'gram.relative_clause', NULL),
('43000000-0000-4000-8501-000000000408', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000042', 8, 'SHORT_ANSWER', 'GRAMMAR', 2, 'Complete with one word: My neighbour, ____ daughter studies medicine, is retiring next year.', '**Rule:** **Whose** + noun shows possession (*his daughter*).', 'gram.relative_clause', ARRAY['whose']),
('43000000-0000-4000-8501-000000000409', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000042', 9, 'SHORT_ANSWER', 'GRAMMAR', 2, 'Complete with one word (formal style): The woman to ____ I spoke was very helpful.', '**Rule:** After a preposition (*to*), use **whom** for a person in formal English.', 'gram.relative_clause', ARRAY['whom']),
('43000000-0000-4000-8501-000000000410', '41000000-0000-4000-8501-000000000004', '42000000-0000-4000-8501-000000000042', 10, 'SHORT_ANSWER', 'GRAMMAR', 2, 'Complete with one word: The village ____ we stayed was beside a lake.', '**Rule:** **Where** replaces *in which* for a place; no extra preposition is needed after *stayed* here.', 'gram.relative_clause', ARRAY['where'])
ON CONFLICT ("Id") DO UPDATE SET "SectionId" = EXCLUDED."SectionId", "GroupId" = EXCLUDED."GroupId", "Idx" = EXCLUDED."Idx", "Type" = EXCLUDED."Type", "Skill" = EXCLUDED."Skill", "Difficulty" = EXCLUDED."Difficulty", "PromptMd" = EXCLUDED."PromptMd", "ExplanationMd" = EXCLUDED."ExplanationMd", "KcTag" = EXCLUDED."KcTag", "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8501-000000004011', '43000000-0000-4000-8501-000000000401', 1, 'who', true),
('44000000-0000-4000-8501-000000004012', '43000000-0000-4000-8501-000000000401', 2, 'which', false),
('44000000-0000-4000-8501-000000004013', '43000000-0000-4000-8501-000000000401', 3, 'whose', false),
('44000000-0000-4000-8501-000000004014', '43000000-0000-4000-8501-000000000401', 4, 'where', false),
('44000000-0000-4000-8501-000000004021', '43000000-0000-4000-8501-000000000402', 1, 'which', true),
('44000000-0000-4000-8501-000000004022', '43000000-0000-4000-8501-000000000402', 2, 'that', false),
('44000000-0000-4000-8501-000000004023', '43000000-0000-4000-8501-000000000402', 3, 'who', false),
('44000000-0000-4000-8501-000000004024', '43000000-0000-4000-8501-000000000402', 4, 'what', false),
('44000000-0000-4000-8501-000000004031', '43000000-0000-4000-8501-000000000403', 1, 'where', true),
('44000000-0000-4000-8501-000000004032', '43000000-0000-4000-8501-000000000403', 2, 'which', false),
('44000000-0000-4000-8501-000000004033', '43000000-0000-4000-8501-000000000403', 3, 'whose', false),
('44000000-0000-4000-8501-000000004034', '43000000-0000-4000-8501-000000000403', 4, 'who', false),
('44000000-0000-4000-8501-000000004041', '43000000-0000-4000-8501-000000000404', 1, 'whose', true),
('44000000-0000-4000-8501-000000004042', '43000000-0000-4000-8501-000000000404', 2, 'who', false),
('44000000-0000-4000-8501-000000004043', '43000000-0000-4000-8501-000000000404', 3, 'which', false),
('44000000-0000-4000-8501-000000004044', '43000000-0000-4000-8501-000000000404', 4, 'whom', false),
('44000000-0000-4000-8501-000000004051', '43000000-0000-4000-8501-000000000405', 1, 'The museum, which opened in 2019 attracts many visitors.', false),
('44000000-0000-4000-8501-000000004052', '43000000-0000-4000-8501-000000000405', 2, 'The museum which opened in 2019, attracts many visitors.', false),
('44000000-0000-4000-8501-000000004053', '43000000-0000-4000-8501-000000000405', 3, 'The museum, which opened in 2019, attracts many visitors.', true),
('44000000-0000-4000-8501-000000004054', '43000000-0000-4000-8501-000000000405', 4, 'The museum which, opened in 2019 attracts many visitors.', false),
('44000000-0000-4000-8501-000000004061', '43000000-0000-4000-8501-000000000406', 1, 'The students who they passed the test celebrated.', false),
('44000000-0000-4000-8501-000000004062', '43000000-0000-4000-8501-000000000406', 2, 'The students who passed the test celebrated.', true),
('44000000-0000-4000-8501-000000004063', '43000000-0000-4000-8501-000000000406', 3, 'The students passed who the test celebrated.', false),
('44000000-0000-4000-8501-000000004064', '43000000-0000-4000-8501-000000000406', 4, 'The students which passed the test celebrated.', false),
('44000000-0000-4000-8501-000000004071', '43000000-0000-4000-8501-000000000407', 1, 'that', true),
('44000000-0000-4000-8501-000000004072', '43000000-0000-4000-8501-000000000407', 2, 'who', false),
('44000000-0000-4000-8501-000000004073', '43000000-0000-4000-8501-000000000407', 3, 'whose', false),
('44000000-0000-4000-8501-000000004074', '43000000-0000-4000-8501-000000000407', 4, 'where', false)
ON CONFLICT ("Id") DO UPDATE SET "QuestionId" = EXCLUDED."QuestionId", "Idx" = EXCLUDED."Idx", "ContentMd" = EXCLUDED."ContentMd", "IsCorrect" = EXCLUDED."IsCorrect";

-- Drill 5: Grammar Drill: Conditionals & Hypotheticals (C1)
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES ('40000000-0000-4000-8501-000000000005', 'grammar-drill-conditionals-hypotheticals', 'Grammar Drill: Conditionals & Hypotheticals', 'Control real, unreal and mixed conditionals, inverted forms such as Had and Should, and conditional linkers like unless and as long as.', 'GRAMMAR', 'C1', 'PUBLISHED', 14, 'PUBLIC', NOW())
ON CONFLICT ("Id") DO UPDATE SET "Slug" = EXCLUDED."Slug", "Title" = EXCLUDED."Title", "DescriptionMd" = EXCLUDED."DescriptionMd", "Category" = EXCLUDED."Category", "Level" = EXCLUDED."Level", "Status" = 'PUBLISHED', "DurationMin" = EXCLUDED."DurationMin", "VisibilityScope" = 'PUBLIC', "UpdatedAt" = NOW();

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES ('41000000-0000-4000-8501-000000000005', '40000000-0000-4000-8501-000000000005', 1, 'Conditionals', 'Answer all 10 items. Identify whether the situation is real, unlikely, imaginary or impossible to change.')
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd") VALUES
('42000000-0000-4000-8501-000000000051', '41000000-0000-4000-8501-000000000005', 1, 1, 8, 'Choose the option that completes each sentence accurately.'),
('42000000-0000-4000-8501-000000000052', '41000000-0000-4000-8501-000000000005', 2, 9, 10, 'Type the missing word or form to complete each sentence.')
ON CONFLICT ("Id") DO UPDATE SET "StartIdx" = EXCLUDED."StartIdx", "EndIdx" = EXCLUDED."EndIdx", "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "ShortAnswerAcceptTexts") VALUES
('43000000-0000-4000-8501-000000000501', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best form: If the council ____ more funding, it would build a new library.', '**Rule:** Second conditional: *if* + past simple, *would* + base verb, for an unlikely or imagined situation.', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000502', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best form: If the ice caps melt completely, sea levels ____ dramatically.', '**Rule:** A real possibility: *if* + present simple, *will* + base verb (first conditional).', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000503', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best form: If she had left earlier, she ____ the train.', '**Rule:** Third conditional: *if* + past perfect, *would have* + past participle, for an imagined past result.', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000504', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 4, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best option: ____ you need further assistance, please contact the office.', '**Rule:** *Should* + subject can replace *If you should need*; it is a formal way to introduce a possible situation.', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000505', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 5, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best form: Had the engineers inspected the bridge, the accident ____ avoided.', '**Rule:** *Had* + subject + past participle is an inverted third conditional, so the result clause uses *would/could have* + past participle.', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000506', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 6, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best form (mixed conditional): If I had studied medicine, I ____ a doctor now.', '**Rule:** Mixed conditional: a past unreal condition (*had studied*) with a present result (*now*), so use *would* + base verb.', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000507', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 7, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best connector: The event will go ahead ____ it rains heavily.', '**Rule:** **Unless** means *if not*: the event goes ahead except in the case of heavy rain.', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000508', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000051', 8, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best connector: I will lend you the car ____ you drive carefully.', '**Rule:** *As long as* means *on the condition that*, so it fits a promise with a condition.', 'gram.conditional', NULL),
('43000000-0000-4000-8501-000000000509', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000052', 9, 'SHORT_ANSWER', 'GRAMMAR', 3, 'Complete with one word (formal subjunctive or past): If I ____ you, I would accept the offer.', '**Rule:** In an unreal present conditional, **were** is the standard form after *I* in formal English; *was* is accepted in informal use.', 'gram.conditional', ARRAY['were', 'was']),
('43000000-0000-4000-8501-000000000510', '41000000-0000-4000-8501-000000000005', '42000000-0000-4000-8501-000000000052', 10, 'SHORT_ANSWER', 'GRAMMAR', 3, 'Complete with one word: ____ it not been for the volunteers, the festival would have been cancelled.', '**Rule:** The inverted form **Had** + subject + *not been* replaces *If it had not been*.', 'gram.conditional', ARRAY['had'])
ON CONFLICT ("Id") DO UPDATE SET "SectionId" = EXCLUDED."SectionId", "GroupId" = EXCLUDED."GroupId", "Idx" = EXCLUDED."Idx", "Type" = EXCLUDED."Type", "Skill" = EXCLUDED."Skill", "Difficulty" = EXCLUDED."Difficulty", "PromptMd" = EXCLUDED."PromptMd", "ExplanationMd" = EXCLUDED."ExplanationMd", "KcTag" = EXCLUDED."KcTag", "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8501-000000005011', '43000000-0000-4000-8501-000000000501', 1, 'received', true),
('44000000-0000-4000-8501-000000005012', '43000000-0000-4000-8501-000000000501', 2, 'receives', false),
('44000000-0000-4000-8501-000000005013', '43000000-0000-4000-8501-000000000501', 3, 'will receive', false),
('44000000-0000-4000-8501-000000005014', '43000000-0000-4000-8501-000000000501', 4, 'would receive', false),
('44000000-0000-4000-8501-000000005021', '43000000-0000-4000-8501-000000000502', 1, 'will rise', true),
('44000000-0000-4000-8501-000000005022', '43000000-0000-4000-8501-000000000502', 2, 'would rise', false),
('44000000-0000-4000-8501-000000005023', '43000000-0000-4000-8501-000000000502', 3, 'would have risen', false),
('44000000-0000-4000-8501-000000005024', '43000000-0000-4000-8501-000000000502', 4, 'rose', false),
('44000000-0000-4000-8501-000000005031', '43000000-0000-4000-8501-000000000503', 1, 'would have caught', true),
('44000000-0000-4000-8501-000000005032', '43000000-0000-4000-8501-000000000503', 2, 'would catch', false),
('44000000-0000-4000-8501-000000005033', '43000000-0000-4000-8501-000000000503', 3, 'will catch', false),
('44000000-0000-4000-8501-000000005034', '43000000-0000-4000-8501-000000000503', 4, 'had caught', false),
('44000000-0000-4000-8501-000000005041', '43000000-0000-4000-8501-000000000504', 1, 'Should', true),
('44000000-0000-4000-8501-000000005042', '43000000-0000-4000-8501-000000000504', 2, 'Would', false),
('44000000-0000-4000-8501-000000005043', '43000000-0000-4000-8501-000000000504', 3, 'Did', false),
('44000000-0000-4000-8501-000000005044', '43000000-0000-4000-8501-000000000504', 4, 'Unless', false),
('44000000-0000-4000-8501-000000005051', '43000000-0000-4000-8501-000000000505', 1, 'could have been', true),
('44000000-0000-4000-8501-000000005052', '43000000-0000-4000-8501-000000000505', 2, 'could be', false),
('44000000-0000-4000-8501-000000005053', '43000000-0000-4000-8501-000000000505', 3, 'can be', false),
('44000000-0000-4000-8501-000000005054', '43000000-0000-4000-8501-000000000505', 4, 'will be', false),
('44000000-0000-4000-8501-000000005061', '43000000-0000-4000-8501-000000000506', 1, 'would be', true),
('44000000-0000-4000-8501-000000005062', '43000000-0000-4000-8501-000000000506', 2, 'would have been', false),
('44000000-0000-4000-8501-000000005063', '43000000-0000-4000-8501-000000000506', 3, 'will be', false),
('44000000-0000-4000-8501-000000005064', '43000000-0000-4000-8501-000000000506', 4, 'had been', false),
('44000000-0000-4000-8501-000000005071', '43000000-0000-4000-8501-000000000507', 1, 'unless', true),
('44000000-0000-4000-8501-000000005072', '43000000-0000-4000-8501-000000000507', 2, 'if', false),
('44000000-0000-4000-8501-000000005073', '43000000-0000-4000-8501-000000000507', 3, 'although', false),
('44000000-0000-4000-8501-000000005074', '43000000-0000-4000-8501-000000000507', 4, 'because', false),
('44000000-0000-4000-8501-000000005081', '43000000-0000-4000-8501-000000000508', 1, 'as long as', true),
('44000000-0000-4000-8501-000000005082', '43000000-0000-4000-8501-000000000508', 2, 'even though', false),
('44000000-0000-4000-8501-000000005083', '43000000-0000-4000-8501-000000000508', 3, 'unless', false),
('44000000-0000-4000-8501-000000005084', '43000000-0000-4000-8501-000000000508', 4, 'whereas', false)
ON CONFLICT ("Id") DO UPDATE SET "QuestionId" = EXCLUDED."QuestionId", "Idx" = EXCLUDED."Idx", "ContentMd" = EXCLUDED."ContentMd", "IsCorrect" = EXCLUDED."IsCorrect";

-- Drill 6: Grammar Drill: Passive Voice for Processes (B1)
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES ('40000000-0000-4000-8501-000000000006', 'grammar-drill-passive-voice-processes', 'Grammar Drill: Passive Voice for Processes', 'Form the passive in present, past, present perfect and continuous tenses, and avoid passives with intransitive verbs.', 'GRAMMAR', 'B1', 'PUBLISHED', 12, 'PUBLIC', NOW())
ON CONFLICT ("Id") DO UPDATE SET "Slug" = EXCLUDED."Slug", "Title" = EXCLUDED."Title", "DescriptionMd" = EXCLUDED."DescriptionMd", "Category" = EXCLUDED."Category", "Level" = EXCLUDED."Level", "Status" = 'PUBLISHED', "DurationMin" = EXCLUDED."DurationMin", "VisibilityScope" = 'PUBLIC', "UpdatedAt" = NOW();

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES ('41000000-0000-4000-8501-000000000006', '40000000-0000-4000-8501-000000000006', 1, 'Passive Voice', 'Answer all 10 items. Decide whether the subject does the action or receives it, and check the tense of the verb be.')
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd") VALUES
('42000000-0000-4000-8501-000000000061', '41000000-0000-4000-8501-000000000006', 1, 1, 7, 'Choose the option that completes each sentence accurately.'),
('42000000-0000-4000-8501-000000000062', '41000000-0000-4000-8501-000000000006', 2, 8, 10, 'Type the missing word or form to complete each sentence.')
ON CONFLICT ("Id") DO UPDATE SET "StartIdx" = EXCLUDED."StartIdx", "EndIdx" = EXCLUDED."EndIdx", "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "ShortAnswerAcceptTexts") VALUES
('43000000-0000-4000-8501-000000000601', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000061', 1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the correct form: The bridge ____ in 1990.', '**Rule:** A finished past event with the bridge receiving the action: *was* + past participle.', 'gram.passive_voice', NULL),
('43000000-0000-4000-8501-000000000602', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000061', 2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the correct form: Plastic bottles ____ at the recycling plant every day.', '**Rule:** Present simple passive with a plural subject: *are* + past participle.', 'gram.passive_voice', NULL),
('43000000-0000-4000-8501-000000000603', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000061', 3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the correct form: The results have not ____ yet.', '**Rule:** Present perfect passive: *have/has* + *been* + past participle.', 'gram.passive_voice', NULL),
('43000000-0000-4000-8501-000000000604', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000061', 4, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Which sentence is correct?', '**Rule:** *Happen* is intransitive, so it has no passive form.', 'gram.passive_voice', NULL),
('43000000-0000-4000-8501-000000000605', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000061', 5, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the correct form: The new stadium ____ at the moment.', '**Rule:** Present continuous passive: *is/are* + *being* + past participle.', 'gram.passive_voice', NULL),
('43000000-0000-4000-8501-000000000606', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000061', 6, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the correct form: Millions of tonnes of coffee ____ every year.', '**Rule:** The plural subject *millions of tonnes* takes *are*, and *coffee* receives the action of producing.', 'gram.passive_voice', NULL),
('43000000-0000-4000-8501-000000000607', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000061', 7, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 1, 'Choose the correct form: The letter ____ by the manager yesterday.', '**Rule:** The past time marker *yesterday* needs past simple passive: *was signed*.', 'gram.passive_voice', NULL),
('43000000-0000-4000-8501-000000000608', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000062', 8, 'SHORT_ANSWER', 'GRAMMAR', 1, 'Write the past participle of *collect* (one word): The samples were ____ in 2021.', '**Rule:** The passive uses *be* + past participle; the regular past participle of *collect* is **collected**.', 'gram.passive_voice', ARRAY['collected']),
('43000000-0000-4000-8501-000000000609', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000062', 9, 'SHORT_ANSWER', 'GRAMMAR', 1, 'Complete with one word: The documents must ____ submitted before Friday.', '**Rule:** A passive after a modal verb uses *be* + past participle: *must be submitted*.', 'gram.passive_voice', ARRAY['be']),
('43000000-0000-4000-8501-000000000610', '41000000-0000-4000-8501-000000000006', '42000000-0000-4000-8501-000000000062', 10, 'SHORT_ANSWER', 'GRAMMAR', 1, 'Complete with one word: This room ____ cleaned every morning.', '**Rule:** Present simple passive with a singular subject: **is** + past participle.', 'gram.passive_voice', ARRAY['is'])
ON CONFLICT ("Id") DO UPDATE SET "SectionId" = EXCLUDED."SectionId", "GroupId" = EXCLUDED."GroupId", "Idx" = EXCLUDED."Idx", "Type" = EXCLUDED."Type", "Skill" = EXCLUDED."Skill", "Difficulty" = EXCLUDED."Difficulty", "PromptMd" = EXCLUDED."PromptMd", "ExplanationMd" = EXCLUDED."ExplanationMd", "KcTag" = EXCLUDED."KcTag", "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8501-000000006011', '43000000-0000-4000-8501-000000000601', 1, 'was built', true),
('44000000-0000-4000-8501-000000006012', '43000000-0000-4000-8501-000000000601', 2, 'is built', false),
('44000000-0000-4000-8501-000000006013', '43000000-0000-4000-8501-000000000601', 3, 'has built', false),
('44000000-0000-4000-8501-000000006014', '43000000-0000-4000-8501-000000000601', 4, 'built', false),
('44000000-0000-4000-8501-000000006021', '43000000-0000-4000-8501-000000000602', 1, 'are sorted', true),
('44000000-0000-4000-8501-000000006022', '43000000-0000-4000-8501-000000000602', 2, 'sort', false),
('44000000-0000-4000-8501-000000006023', '43000000-0000-4000-8501-000000000602', 3, 'sorted', false),
('44000000-0000-4000-8501-000000006024', '43000000-0000-4000-8501-000000000602', 4, 'is sorted', false),
('44000000-0000-4000-8501-000000006031', '43000000-0000-4000-8501-000000000603', 1, 'been announced', true),
('44000000-0000-4000-8501-000000006032', '43000000-0000-4000-8501-000000000603', 2, 'announced', false),
('44000000-0000-4000-8501-000000006033', '43000000-0000-4000-8501-000000000603', 3, 'being announced', false),
('44000000-0000-4000-8501-000000006034', '43000000-0000-4000-8501-000000000603', 4, 'announce', false),
('44000000-0000-4000-8501-000000006041', '43000000-0000-4000-8501-000000000604', 1, 'The accident was happened yesterday.', false),
('44000000-0000-4000-8501-000000006042', '43000000-0000-4000-8501-000000000604', 2, 'The accident happened yesterday.', true),
('44000000-0000-4000-8501-000000006043', '43000000-0000-4000-8501-000000000604', 3, 'The accident has been happen yesterday.', false),
('44000000-0000-4000-8501-000000006044', '43000000-0000-4000-8501-000000000604', 4, 'The accident was happening by a car.', false),
('44000000-0000-4000-8501-000000006051', '43000000-0000-4000-8501-000000000605', 1, 'is being built', true),
('44000000-0000-4000-8501-000000006052', '43000000-0000-4000-8501-000000000605', 2, 'is building', false),
('44000000-0000-4000-8501-000000006053', '43000000-0000-4000-8501-000000000605', 3, 'builds', false),
('44000000-0000-4000-8501-000000006054', '43000000-0000-4000-8501-000000000605', 4, 'has built', false),
('44000000-0000-4000-8501-000000006061', '43000000-0000-4000-8501-000000000606', 1, 'are produced', true),
('44000000-0000-4000-8501-000000006062', '43000000-0000-4000-8501-000000000606', 2, 'produce', false),
('44000000-0000-4000-8501-000000006063', '43000000-0000-4000-8501-000000000606', 3, 'is produced', false),
('44000000-0000-4000-8501-000000006064', '43000000-0000-4000-8501-000000000606', 4, 'producing', false),
('44000000-0000-4000-8501-000000006071', '43000000-0000-4000-8501-000000000607', 1, 'was signed', true),
('44000000-0000-4000-8501-000000006072', '43000000-0000-4000-8501-000000000607', 2, 'signed', false),
('44000000-0000-4000-8501-000000006073', '43000000-0000-4000-8501-000000000607', 3, 'is signed', false),
('44000000-0000-4000-8501-000000006074', '43000000-0000-4000-8501-000000000607', 4, 'has signed', false)
ON CONFLICT ("Id") DO UPDATE SET "QuestionId" = EXCLUDED."QuestionId", "Idx" = EXCLUDED."Idx", "ContentMd" = EXCLUDED."ContentMd", "IsCorrect" = EXCLUDED."IsCorrect";

-- Drill 7: Grammar Drill: Articles & Prepositions (B2)
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES ('40000000-0000-4000-8501-000000000007', 'grammar-drill-articles-prepositions', 'Grammar Drill: Articles & Prepositions', 'Choose a, an, the or no article, and select accurate prepositions with time expressions, numbers and common verb or adjective patterns.', 'GRAMMAR', 'B2', 'PUBLISHED', 12, 'PUBLIC', NOW())
ON CONFLICT ("Id") DO UPDATE SET "Slug" = EXCLUDED."Slug", "Title" = EXCLUDED."Title", "DescriptionMd" = EXCLUDED."DescriptionMd", "Category" = EXCLUDED."Category", "Level" = EXCLUDED."Level", "Status" = 'PUBLISHED', "DurationMin" = EXCLUDED."DurationMin", "VisibilityScope" = 'PUBLIC', "UpdatedAt" = NOW();

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES ('41000000-0000-4000-8501-000000000007', '40000000-0000-4000-8501-000000000007', 1, 'Articles & Prepositions', 'Answer all 10 items. Check whether the noun is known, general or new, and which preposition the phrase normally takes.')
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd") VALUES
('42000000-0000-4000-8501-000000000071', '41000000-0000-4000-8501-000000000007', 1, 1, 8, 'Choose the option that completes each sentence accurately.'),
('42000000-0000-4000-8501-000000000072', '41000000-0000-4000-8501-000000000007', 2, 9, 10, 'Type the missing word or form to complete each sentence.')
ON CONFLICT ("Id") DO UPDATE SET "StartIdx" = EXCLUDED."StartIdx", "EndIdx" = EXCLUDED."EndIdx", "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "ShortAnswerAcceptTexts") VALUES
('43000000-0000-4000-8501-000000000701', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct article: She wants to become ____ engineer.', '**Rule:** Use **an** before a vowel sound (*engineer*) with a singular countable noun mentioned for the first time.', 'gram.article', NULL),
('43000000-0000-4000-8501-000000000702', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct option: ____ unemployment has risen sharply in many regions.', '**Rule:** Use no article with uncountable nouns used in a general sense.', 'gram.article', NULL),
('43000000-0000-4000-8501-000000000703', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct article: We visited ____ Netherlands last summer.', '**Rule:** A few country names that are plural or contain a common noun take *the*: *the Netherlands*.', 'gram.article', NULL),
('43000000-0000-4000-8501-000000000704', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 4, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct article: He is one of ____ most respected scientists in the field.', '**Rule:** Use **the** with superlatives (*the most respected*).', 'gram.article', NULL),
('43000000-0000-4000-8501-000000000705', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 5, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct preposition: The workshop starts ____ Monday at 9.30.', '**Rule:** Use **on** with days of the week.', 'gram.preposition', NULL),
('43000000-0000-4000-8501-000000000706', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 6, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct preposition: She has been interested ____ marine biology since childhood.', '**Rule:** The adjective *interested* takes the preposition **in**.', 'gram.preposition', NULL),
('43000000-0000-4000-8501-000000000707', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 7, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct preposition: Prices increased ____ 12 per cent, from 50 to 56 dollars.', '**Rule:** Use **by** for the size of a change; *to* shows the final level.', 'gram.preposition', NULL),
('43000000-0000-4000-8501-000000000708', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000071', 8, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 2, 'Choose the correct preposition: The study depends ____ data collected from many households.', '**Rule:** The verb *depend* takes **on**.', 'gram.preposition', NULL),
('43000000-0000-4000-8501-000000000709', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000072', 9, 'SHORT_ANSWER', 'GRAMMAR', 2, 'Complete with one word: The government is responsible ____ funding public libraries.', '**Rule:** The adjective *responsible* is followed by **for** (+ gerund).', 'gram.preposition', ARRAY['for']),
('43000000-0000-4000-8501-000000000710', '41000000-0000-4000-8501-000000000007', '42000000-0000-4000-8501-000000000072', 10, 'SHORT_ANSWER', 'GRAMMAR', 2, 'Complete with one word: ____ sun rises in the east.', '**Rule:** Use **the** with unique things such as *the sun*, *the moon* and *the sky*.', 'gram.article', ARRAY['the'])
ON CONFLICT ("Id") DO UPDATE SET "SectionId" = EXCLUDED."SectionId", "GroupId" = EXCLUDED."GroupId", "Idx" = EXCLUDED."Idx", "Type" = EXCLUDED."Type", "Skill" = EXCLUDED."Skill", "Difficulty" = EXCLUDED."Difficulty", "PromptMd" = EXCLUDED."PromptMd", "ExplanationMd" = EXCLUDED."ExplanationMd", "KcTag" = EXCLUDED."KcTag", "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8501-000000007011', '43000000-0000-4000-8501-000000000701', 1, 'an', true),
('44000000-0000-4000-8501-000000007012', '43000000-0000-4000-8501-000000000701', 2, 'a', false),
('44000000-0000-4000-8501-000000007013', '43000000-0000-4000-8501-000000000701', 3, 'the', false),
('44000000-0000-4000-8501-000000007014', '43000000-0000-4000-8501-000000000701', 4, 'no article', false),
('44000000-0000-4000-8501-000000007021', '43000000-0000-4000-8501-000000000702', 1, 'No article', true),
('44000000-0000-4000-8501-000000007022', '43000000-0000-4000-8501-000000000702', 2, 'The', false),
('44000000-0000-4000-8501-000000007023', '43000000-0000-4000-8501-000000000702', 3, 'An', false),
('44000000-0000-4000-8501-000000007024', '43000000-0000-4000-8501-000000000702', 4, 'A', false),
('44000000-0000-4000-8501-000000007031', '43000000-0000-4000-8501-000000000703', 1, 'the', true),
('44000000-0000-4000-8501-000000007032', '43000000-0000-4000-8501-000000000703', 2, 'a', false),
('44000000-0000-4000-8501-000000007033', '43000000-0000-4000-8501-000000000703', 3, 'no article', false),
('44000000-0000-4000-8501-000000007034', '43000000-0000-4000-8501-000000000703', 4, 'an', false),
('44000000-0000-4000-8501-000000007041', '43000000-0000-4000-8501-000000000704', 1, 'the', true),
('44000000-0000-4000-8501-000000007042', '43000000-0000-4000-8501-000000000704', 2, 'a', false),
('44000000-0000-4000-8501-000000007043', '43000000-0000-4000-8501-000000000704', 3, 'an', false),
('44000000-0000-4000-8501-000000007044', '43000000-0000-4000-8501-000000000704', 4, 'no article', false),
('44000000-0000-4000-8501-000000007051', '43000000-0000-4000-8501-000000000705', 1, 'on', true),
('44000000-0000-4000-8501-000000007052', '43000000-0000-4000-8501-000000000705', 2, 'in', false),
('44000000-0000-4000-8501-000000007053', '43000000-0000-4000-8501-000000000705', 3, 'at', false),
('44000000-0000-4000-8501-000000007054', '43000000-0000-4000-8501-000000000705', 4, 'by', false),
('44000000-0000-4000-8501-000000007061', '43000000-0000-4000-8501-000000000706', 1, 'in', true),
('44000000-0000-4000-8501-000000007062', '43000000-0000-4000-8501-000000000706', 2, 'on', false),
('44000000-0000-4000-8501-000000007063', '43000000-0000-4000-8501-000000000706', 3, 'at', false),
('44000000-0000-4000-8501-000000007064', '43000000-0000-4000-8501-000000000706', 4, 'for', false),
('44000000-0000-4000-8501-000000007071', '43000000-0000-4000-8501-000000000707', 1, 'by', true),
('44000000-0000-4000-8501-000000007072', '43000000-0000-4000-8501-000000000707', 2, 'to', false),
('44000000-0000-4000-8501-000000007073', '43000000-0000-4000-8501-000000000707', 3, 'at', false),
('44000000-0000-4000-8501-000000007074', '43000000-0000-4000-8501-000000000707', 4, 'with', false),
('44000000-0000-4000-8501-000000007081', '43000000-0000-4000-8501-000000000708', 1, 'on', true),
('44000000-0000-4000-8501-000000007082', '43000000-0000-4000-8501-000000000708', 2, 'of', false),
('44000000-0000-4000-8501-000000007083', '43000000-0000-4000-8501-000000000708', 3, 'from', false),
('44000000-0000-4000-8501-000000007084', '43000000-0000-4000-8501-000000000708', 4, 'to', false)
ON CONFLICT ("Id") DO UPDATE SET "QuestionId" = EXCLUDED."QuestionId", "Idx" = EXCLUDED."Idx", "ContentMd" = EXCLUDED."ContentMd", "IsCorrect" = EXCLUDED."IsCorrect";

-- Drill 8: Grammar Drill: Parallelism, Agreement & Tense Control (C1)
INSERT INTO exams ("Id", "Slug", "Title", "DescriptionMd", "Category", "Level", "Status", "DurationMin", "VisibilityScope", "CreatedAt")
VALUES ('40000000-0000-4000-8501-000000000008', 'grammar-drill-parallelism-agreement-tense', 'Grammar Drill: Parallelism, Agreement & Tense Control', 'Keep lists and paired structures parallel, solve tricky subject-verb agreement cases, and control past perfect and present perfect.', 'GRAMMAR', 'C1', 'PUBLISHED', 14, 'PUBLIC', NOW())
ON CONFLICT ("Id") DO UPDATE SET "Slug" = EXCLUDED."Slug", "Title" = EXCLUDED."Title", "DescriptionMd" = EXCLUDED."DescriptionMd", "Category" = EXCLUDED."Category", "Level" = EXCLUDED."Level", "Status" = 'PUBLISHED', "DurationMin" = EXCLUDED."DurationMin", "VisibilityScope" = 'PUBLIC', "UpdatedAt" = NOW();

INSERT INTO exam_sections ("Id", "ExamId", "Idx", "Title", "InstructionsMd")
VALUES ('41000000-0000-4000-8501-000000000008', '40000000-0000-4000-8501-000000000008', 1, 'Parallelism, Agreement & Tense', 'Answer all 10 items. Check the form of each list item, the true head of each subject and the time reference.')
ON CONFLICT ("Id") DO UPDATE SET "Title" = EXCLUDED."Title", "InstructionsMd" = EXCLUDED."InstructionsMd";

INSERT INTO exam_question_groups ("Id", "SectionId", "Idx", "StartIdx", "EndIdx", "InstructionMd") VALUES
('42000000-0000-4000-8501-000000000081', '41000000-0000-4000-8501-000000000008', 1, 1, 8, 'Choose the option that completes each sentence accurately.'),
('42000000-0000-4000-8501-000000000082', '41000000-0000-4000-8501-000000000008', 2, 9, 10, 'Type the missing word or form to complete each sentence.')
ON CONFLICT ("Id") DO UPDATE SET "StartIdx" = EXCLUDED."StartIdx", "EndIdx" = EXCLUDED."EndIdx", "InstructionMd" = EXCLUDED."InstructionMd";

INSERT INTO exam_questions ("Id", "SectionId", "GroupId", "Idx", "Type", "Skill", "Difficulty", "PromptMd", "ExplanationMd", "KcTag", "ShortAnswerAcceptTexts") VALUES
('43000000-0000-4000-8501-000000000801', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 1, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the best form: The policy aims to cut emissions, ____ public transport and protect green space.', '**Rule:** Items in a list must share a form. *To cut, improve and protect* are all base verbs after *to*.', 'gram.parallelism', NULL),
('43000000-0000-4000-8501-000000000802', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 2, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the parallel completion: She is not only a talented writer but also ____.', '**Rule:** After *not only… but also*, the two parts must match: *a talented writer* and *a gifted teacher* are both noun phrases.', 'gram.parallelism', NULL),
('43000000-0000-4000-8501-000000000803', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 3, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the correct verb: The number of students taking online courses ____ risen steadily.', '**Rule:** *The number of* takes a singular verb.', 'gram.subject_verb', NULL),
('43000000-0000-4000-8501-000000000804', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 4, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the correct verb: A number of residents ____ complained about the noise.', '**Rule:** *A number of* means *several* and takes a plural verb.', 'gram.subject_verb', NULL),
('43000000-0000-4000-8501-000000000805', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 5, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the correct verb: Neither the director nor the engineers ____ aware of the fault.', '**Rule:** With *neither… nor*, the verb agrees with the nearer subject (*engineers*, plural).', 'gram.subject_verb', NULL),
('43000000-0000-4000-8501-000000000806', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 6, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the correct verb: Each of the proposals ____ been reviewed.', '**Rule:** *Each* is singular, even when followed by *of* + a plural noun.', 'gram.subject_verb', NULL),
('43000000-0000-4000-8501-000000000807', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 7, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Choose the correct form: By the time the inspectors arrived, the factory ____ the waste.', '**Rule:** The past perfect shows that one past action was completed before another past action.', 'gram.tense', NULL),
('43000000-0000-4000-8501-000000000808', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000081', 8, 'MULTIPLE_CHOICE_SINGLE', 'GRAMMAR', 3, 'Which sentence is parallel?', '**Rule:** All items in the list are noun phrases in the second sentence. The others mix nouns, infinitives, gerunds and clauses.', 'gram.parallelism', NULL),
('43000000-0000-4000-8501-000000000809', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000082', 9, 'SHORT_ANSWER', 'GRAMMAR', 3, 'Complete with one word: Not only did the experiment fail, ____ it also wasted a month of funding.', '**Rule:** The paired structure is *not only… but also*; the second half needs **but**.', 'gram.parallelism', ARRAY['but']),
('43000000-0000-4000-8501-000000000810', '41000000-0000-4000-8501-000000000008', '42000000-0000-4000-8501-000000000082', 10, 'SHORT_ANSWER', 'GRAMMAR', 3, 'Complete with one word: The proportion of young adults living alone ____ increased over the past decade.', '**Rule:** The head noun is *proportion* (singular), and *over the past decade* needs present perfect: **has** increased.', 'gram.subject_verb', ARRAY['has'])
ON CONFLICT ("Id") DO UPDATE SET "SectionId" = EXCLUDED."SectionId", "GroupId" = EXCLUDED."GroupId", "Idx" = EXCLUDED."Idx", "Type" = EXCLUDED."Type", "Skill" = EXCLUDED."Skill", "Difficulty" = EXCLUDED."Difficulty", "PromptMd" = EXCLUDED."PromptMd", "ExplanationMd" = EXCLUDED."ExplanationMd", "KcTag" = EXCLUDED."KcTag", "ShortAnswerAcceptTexts" = EXCLUDED."ShortAnswerAcceptTexts";

INSERT INTO exam_options ("Id", "QuestionId", "Idx", "ContentMd", "IsCorrect") VALUES
('44000000-0000-4000-8501-000000008011', '43000000-0000-4000-8501-000000000801', 1, 'improve', true),
('44000000-0000-4000-8501-000000008012', '43000000-0000-4000-8501-000000000801', 2, 'improving', false),
('44000000-0000-4000-8501-000000008013', '43000000-0000-4000-8501-000000000801', 3, 'improved', false),
('44000000-0000-4000-8501-000000008014', '43000000-0000-4000-8501-000000000801', 4, 'to improving', false),
('44000000-0000-4000-8501-000000008021', '43000000-0000-4000-8501-000000000802', 1, 'a gifted teacher', true),
('44000000-0000-4000-8501-000000008022', '43000000-0000-4000-8501-000000000802', 2, 'teaches brilliantly', false),
('44000000-0000-4000-8501-000000008023', '43000000-0000-4000-8501-000000000802', 3, 'teaching well', false),
('44000000-0000-4000-8501-000000008024', '43000000-0000-4000-8501-000000000802', 4, 'has taught many students', false),
('44000000-0000-4000-8501-000000008031', '43000000-0000-4000-8501-000000000803', 1, 'has', true),
('44000000-0000-4000-8501-000000008032', '43000000-0000-4000-8501-000000000803', 2, 'have', false),
('44000000-0000-4000-8501-000000008033', '43000000-0000-4000-8501-000000000803', 3, 'are', false),
('44000000-0000-4000-8501-000000008034', '43000000-0000-4000-8501-000000000803', 4, 'were', false),
('44000000-0000-4000-8501-000000008041', '43000000-0000-4000-8501-000000000804', 1, 'have', true),
('44000000-0000-4000-8501-000000008042', '43000000-0000-4000-8501-000000000804', 2, 'has', false),
('44000000-0000-4000-8501-000000008043', '43000000-0000-4000-8501-000000000804', 3, 'is', false),
('44000000-0000-4000-8501-000000008044', '43000000-0000-4000-8501-000000000804', 4, 'was', false),
('44000000-0000-4000-8501-000000008051', '43000000-0000-4000-8501-000000000805', 1, 'were', true),
('44000000-0000-4000-8501-000000008052', '43000000-0000-4000-8501-000000000805', 2, 'was', false),
('44000000-0000-4000-8501-000000008053', '43000000-0000-4000-8501-000000000805', 3, 'is', false),
('44000000-0000-4000-8501-000000008054', '43000000-0000-4000-8501-000000000805', 4, 'has been', false),
('44000000-0000-4000-8501-000000008061', '43000000-0000-4000-8501-000000000806', 1, 'has', true),
('44000000-0000-4000-8501-000000008062', '43000000-0000-4000-8501-000000000806', 2, 'have', false),
('44000000-0000-4000-8501-000000008063', '43000000-0000-4000-8501-000000000806', 3, 'are', false),
('44000000-0000-4000-8501-000000008064', '43000000-0000-4000-8501-000000000806', 4, 'were', false),
('44000000-0000-4000-8501-000000008071', '43000000-0000-4000-8501-000000000807', 1, 'had already removed', true),
('44000000-0000-4000-8501-000000008072', '43000000-0000-4000-8501-000000000807', 2, 'has already removed', false),
('44000000-0000-4000-8501-000000008073', '43000000-0000-4000-8501-000000000807', 3, 'already removes', false),
('44000000-0000-4000-8501-000000008074', '43000000-0000-4000-8501-000000000807', 4, 'was already remove', false),
('44000000-0000-4000-8501-000000008081', '43000000-0000-4000-8501-000000000808', 1, 'Employees value flexible hours, a good salary and to work with friendly colleagues.', false),
('44000000-0000-4000-8501-000000008082', '43000000-0000-4000-8501-000000000808', 2, 'Employees value flexible hours, a good salary and friendly colleagues.', true),
('44000000-0000-4000-8501-000000008083', '43000000-0000-4000-8501-000000000808', 3, 'Employees value flexible hours, earning a good salary and friendly colleagues.', false),
('44000000-0000-4000-8501-000000008084', '43000000-0000-4000-8501-000000000808', 4, 'Employees value flexible hours, that the salary is good and friendly colleagues.', false)
ON CONFLICT ("Id") DO UPDATE SET "QuestionId" = EXCLUDED."QuestionId", "Idx" = EXCLUDED."Idx", "ContentMd" = EXCLUDED."ContentMd", "IsCorrect" = EXCLUDED."IsCorrect";

COMMIT;
