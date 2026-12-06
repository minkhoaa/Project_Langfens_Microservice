-- ============================================
-- IELTS Writing Exam Pack — 16 popular prompts
-- Task 1 (Academic + GT) + Task 2 (opinion / discuss / problem-solution)
-- Idempotent: upserts by Slug without breaking FK references in writing_submissions.
-- ============================================

BEGIN;
CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- ponytail: writing_exams has no UNIQUE constraint on Slug, so stage into a temp table and UPDATE + INSERT WHERE NOT EXISTS (preserves existing Ids & FK references)
CREATE TEMP TABLE _seed_writing_exams (
  title text NOT NULL,
  slug text NOT NULL,
  task_text text NOT NULL,
  exam_type integer NOT NULL,
  level text,
  tags text,
  image_url text NOT NULL,
  chart_description text,
  chart_data_spec_json text,
  id uuid -- fixed Id for rows added after the original 12 (NULL = keep existing row's Id / gen_random_uuid)
) ON COMMIT DROP;

-- ============================================
-- TASK 1 — Academic (ExamType: 1 = Task 1)
-- ============================================
INSERT INTO _seed_writing_exams (
  title, slug, task_text, exam_type, level, tags, image_url, chart_description, chart_data_spec_json
) VALUES
(
  E'Population by Age Group — Bar Chart',
  'task1-academic-bar-chart-population-by-age',
  E'The chart below shows the percentage of the population in different age groups in three countries (UK, Japan, India) in 2020 and projected for 2050.\n\nSummarise the information by selecting and reporting the main features, and make comparisons where relevant.\n\nWrite at least 150 words.',
  1, 'B2', 'ielts,task1,academic,bar-chart',
  '/media/writing/task1-bar-chart.svg',
  E'Grouped bar chart showing population share (%) across three age groups (0-14, 15-64, 65+) in 2020 vs. 2050 projection: UK 2020 (0-14: 18%, 15-64: 63%, 65+: 19%) vs 2050 (15%, 59%, 26%); Japan 2020 (12%, 59%, 29%) vs 2050 (10%, 52%, 38%); India 2020 (26%, 67%, 7%) vs 2050 (18%, 67%, 15%).',
  '{"unit":"%","years":[2020,2050],"UK":{"2020":{"0-14":18,"15-64":63,"65+":19},"2050":{"0-14":15,"15-64":59,"65+":26}},"Japan":{"2020":{"0-14":12,"15-64":59,"65+":29},"2050":{"0-14":10,"15-64":52,"65+":38}},"India":{"2020":{"0-14":26,"15-64":67,"65+":7},"2050":{"0-14":18,"15-64":67,"65+":15}}}'
),
(
  E'Internet Users by Region — Line Graph',
  'task1-academic-line-graph-internet-users',
  E'The line graph below shows the number of internet users (in millions) in four regions of the world (North America, Europe, Asia, Africa) between 2000 and 2020.\n\nSummarise the information by selecting and reporting the main features, and make comparisons where relevant.\n\nWrite at least 150 words.',
  1, 'B2', 'ielts,task1,academic,line-graph',
  '/media/writing/task1-line-graph.svg',
  E'Line graph showing internet users (millions) from 2000 to 2020 at 5-year intervals: Asia rose sharply from 110 (2000) to 360 (2005), 820 (2010), 1620 (2015), and 2520 (2020). Europe grew from 105 to 290, 475, 605, and 730. Africa increased from 5 to 25, 110, 330, and 570 (overtaking North America). North America rose steadily from 110 to 225, 265, 315, and 350.',
  '{"unit":"millions","years":[2000,2005,2010,2015,2020],"Asia":[110,360,820,1620,2520],"Europe":[105,290,475,605,730],"Africa":[5,25,110,330,570],"NorthAmerica":[110,225,265,315,350]}'
),
(
  E'Sources of Energy in Australia — Pie Chart',
  'task1-academic-pie-chart-energy-sources',
  E'The two pie charts below show the main sources of energy used in Australia in 1990 and in 2020.\n\nSummarise the information by selecting and reporting the main features, and make comparisons where relevant.\n\nWrite at least 150 words.',
  1, 'B2', 'ielts,task1,academic,pie-chart',
  '/media/writing/task1-pie-chart.svg',
  E'Two pie charts showing primary energy consumption share (%) in Australia: 1990 — Coal 44%, Oil 35%, Natural Gas 16%, Renewables (Solar, Wind & Hydro) 5%. 2020 — Coal 29%, Oil 36%, Natural Gas 22%, Renewables 13%.',
  '{"unit":"%","years":[1990,2020],"1990":{"Coal":44,"Oil":35,"NaturalGas":16,"Renewables":5},"2020":{"Coal":29,"Oil":36,"NaturalGas":22,"Renewables":13}}'
),
(
  E'Plastic Bottle Recycling Process',
  'task1-academic-process-bottle-recycling',
  E'The diagram below shows the process by which used plastic bottles are recycled into new products.\n\nSummarise the information by selecting and reporting the main features, and make comparisons where relevant.\n\nWrite at least 150 words.',
  1, 'B2', 'ielts,task1,academic,process',
  '/media/writing/task1-process-diagram.svg',
  E'Eight-stage closed-loop recycling process diagram: 1. Collection (used bottles placed in recycling bins), 2. Sorting (sorted by plastic type and colour), 3. Compressing (compressed into dense square blocks), 4. Crushing (crushed into small plastic flakes), 5. Washing (flakes washed to remove impurities), 6. Pelletising (melted and extruded into raw pellets), 7. Heating & Moulding (heated to form sheets and fibres), 8. End Products (manufactured into new bottles, clothes, bags and containers), with a return loop showing the cycle repeats.',
  NULL
),

-- ============================================
-- TASK 1 — General Training (letters)
-- ============================================
(
  E'Letter of Complaint — Noisy Neighbour',
  'task1-gt-letter-complaint-noisy-neighbour',
  E'You live in a flat. You have been having problems with the noise from a neighbour''s flat above you.\n\nWrite a letter to your neighbour. In your letter,\n- explain who you are\n- describe the problem\n- suggest what could be done\n\nWrite at least 150 words.\n\nYou do NOT need to write any addresses.\n\nBegin your letter as follows:\nDear .......................,',
  1, 'B1', 'ielts,task1,gt,letter,complaint',
  '', NULL, NULL
),
(
  E'Letter of Application — Receptionist Position',
  'task1-gt-letter-job-application-receptionist',
  E'You have seen an advertisement for a part-time receptionist position at a hotel near where you live. You would like to apply for this job.\n\nWrite a letter to the hotel manager. In your letter,\n- explain why you would like to work at this hotel\n- describe the experience and skills you have\n- give details of when you would be available to start\n\nWrite at least 150 words.\n\nYou do NOT need to write any addresses.\n\nBegin your letter as follows:\nDear Sir or Madam,',
  1, 'B1', 'ielts,task1,gt,letter,application',
  '', NULL, NULL
),

-- ============================================
-- TASK 2 — Opinion (Agree/Disagree) (ExamType: 2 = Task 2)
-- ============================================
(
  E'Children and Screen Time',
  'task2-opinion-children-screen-time',
  E'Some people believe that children today spend too much time on smartphones, tablets and computers, and this is harming their development.\n\nTo what extent do you agree or disagree?\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'B2', 'ielts,task2,opinion,technology',
  '', NULL, NULL
),
(
  E'Free University Tuition',
  'task2-opinion-university-tuition-free',
  E'Some people think that all university education should be free for everyone, while others believe that students or their families should pay for it.\n\nDiscuss both views and give your own opinion.\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'C1', 'ielts,task2,discussion,education',
  '', NULL, NULL
),

-- ============================================
-- TASK 2 — Discuss both views
-- ============================================
(
  E'Cars vs Public Transport',
  'task2-discuss-cars-vs-public-transport',
  E'Some people think that the government should encourage people to use public transport instead of private cars to reduce traffic and pollution. Others believe that owning a private car is a personal right.\n\nDiscuss both views and give your own opinion.\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'B2', 'ielts,task2,discussion,transport,environment',
  '', NULL, NULL
),
(
  E'Traditional vs Modern Buildings',
  'task2-discuss-traditional-vs-modern-buildings',
  E'Some people think that historical buildings should be preserved at all costs. Others believe that they should be replaced with modern buildings that are more efficient and useful.\n\nDiscuss both views and give your own opinion.\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'C1', 'ielts,task2,discussion,architecture,culture',
  '', NULL, NULL
),

-- ============================================
-- TASK 2 — Problem & Solution
-- ============================================
(
  E'Solving Traffic Congestion',
  'task2-problem-solution-traffic-congestion',
  E'In many large cities around the world, traffic congestion is becoming a serious problem.\n\nWhat are the main causes of this problem, and what measures could be taken to solve it?\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'B2', 'ielts,task2,problem-solution,transport',
  '', NULL, NULL
),
(
  E'Air Pollution in Cities',
  'task2-problem-solution-air-pollution-cities',
  E'Air pollution is a major problem in many cities today. Vehicles, factories and rapid urbanisation are all contributing to declining air quality.\n\nWhat problems does this cause, and what solutions can governments and individuals adopt?\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'B2', 'ielts,task2,problem-solution,environment,health',
  '', NULL, NULL
);

-- ============================================
-- Added prompts (fixed Ids): Academic table + map, Task 2 advantages/disadvantages + two-part question
-- ============================================
INSERT INTO _seed_writing_exams (
  title, slug, task_text, exam_type, level, tags, image_url, chart_description, chart_data_spec_json, id
) VALUES
(
  E'Annual Visitors to Five Attractions — Table',
  'task1-academic-table-attraction-visitors',
  E'The table below shows the number of visitors (in thousands) to five attractions in Harbour City in 2005, 2015 and 2025.\n\nSummarise the information by selecting and reporting the main features, and make comparisons where relevant.\n\nWrite at least 150 words.',
  1, 'B2', 'ielts,task1,academic,table',
  '/media/writing/task1-table.svg', E'Table of annual visitors (thousands) to five attractions in 2005, 2015 and 2025: Harbour Museum 320, 410, 385; Castle Gardens 540, 515, 620; Science Centre 150, 290, 455; Coastal Aquarium 210, 265, 240; Old Town Gallery 95, 120, 175. Totals: 1315, 1600, 1875.', E'{"unit":"thousands","years":[2005,2015,2025],"HarbourMuseum":[320,410,385],"CastleGardens":[540,515,620],"ScienceCentre":[150,290,455],"CoastalAquarium":[210,265,240],"OldTownGallery":[95,120,175],"Total":[1315,1600,1875]}',
  '30000000-0000-4000-8300-000000000001'
),
(
  E'Millbrook Town Development — Map Comparison',
  'task1-academic-map-town-development',
  E'The maps below show the town of Millbrook in 1995 and in 2025.\n\nSummarise the information by selecting and reporting the main features, and make comparisons where relevant.\n\nWrite at least 150 words.',
  1, 'B2', 'ielts,task1,academic,map',
  '/media/writing/task1-map-comparison.svg', E'Two maps of Millbrook. 1995: farmland across the north; primary school and old houses in the west; market square in the centre; station in the north-east; factory in the south-east; High Street running east-west; River Mill in the south crossed by a footbridge. 2025: a bypass runs along the north; half of the farmland is now a housing estate; a library stands next to the school; the factory is replaced by a shopping centre with a car park; a riverside park lies by the river; a road bridge replaces the footbridge. The school, old houses, market square and station are unchanged.', NULL,
  '30000000-0000-4000-8300-000000000002'
),
(
  E'Working From Home — Advantages and Disadvantages',
  'task2-adv-disadv-working-from-home',
  E'More and more employees are choosing to work from home instead of travelling to an office every day.\n\nDo the advantages of this trend outweigh the disadvantages?\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'B2', 'ielts,task2,advantages-disadvantages,work,technology',
  '', NULL, NULL,
  '30000000-0000-4000-8300-000000000003'
),
(
  E'Young Adults Living Alone — Two-Part Question',
  'task2-two-part-young-adults-living-alone',
  E'In many countries, a growing number of young adults are choosing to live alone rather than with their families or flatmates.\n\nWhy is this happening? Is this a positive or negative development?\n\nGive reasons for your answer and include any relevant examples from your own knowledge or experience.\n\nWrite at least 250 words.',
  2, 'C1', 'ielts,task2,two-part-question,society,housing',
  '', NULL, NULL,
  '30000000-0000-4000-8300-000000000004'
);

-- Update existing rows matched by Slug (including ImageUrl, ChartDescription, ChartDataSpecJson)
UPDATE "writing_exams" AS w
   SET "Title" = s.title,
       "TaskText" = s.task_text,
       "ExamType" = s.exam_type,
       "Level" = s.level,
       "Tags" = s.tags,
       "ImageUrl" = s.image_url,
       "ChartDescription" = s.chart_description,
       "ChartDataSpecJson" = s.chart_data_spec_json
  FROM _seed_writing_exams AS s
 WHERE w."Slug" = s.slug;

-- Insert any rows not yet present
INSERT INTO "writing_exams" (
  "Id", "Title", "Slug", "TaskText", "ExamType", "Level",
  "Tags", "ModelAnswers", "CreatedAt", "CreatedBy", "ImageUrl",
  "ChartDescription", "ChartDataSpecJson"
)
SELECT
  COALESCE(s.id, gen_random_uuid()), s.title, s.slug, s.task_text, s.exam_type, s.level,
  s.tags, NULL, now(), '00000000-0000-0000-0000-000000000000', s.image_url,
  s.chart_description, s.chart_data_spec_json
FROM _seed_writing_exams AS s
WHERE NOT EXISTS (
  SELECT 1 FROM "writing_exams" AS w WHERE w."Slug" = s.slug
);

COMMIT;

-- Verification: should print >= 16 rows (8 Task 1 + 8 Task 2) with 6 Academic Task 1 ImageUrl paths
SELECT COUNT(*) AS total_writing_exams FROM "writing_exams";
SELECT "ExamType",
       CASE "ExamType" WHEN 1 THEN 'Task 1' WHEN 2 THEN 'Task 2' ELSE 'Unknown' END AS task,
       COUNT(*) AS count
FROM "writing_exams" GROUP BY "ExamType" ORDER BY "ExamType";
SELECT "Slug", "ImageUrl" FROM "writing_exams" WHERE "ImageUrl" <> '' ORDER BY "Slug";
