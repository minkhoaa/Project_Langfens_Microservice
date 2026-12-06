-- ============================================
-- IELTS Speaking Exam Pack — 15 mock speaking prompts (5 per part)
-- ExamType: 1 = Part 1, 2 = Part 2, 3 = Part 3
-- Idempotent: fixed Ids + ON CONFLICT ("Id") DO UPDATE. The first six Ids are the
-- Ids of the originally seeded live rows (kept unchanged); new rows use 31000000-0000-4000-8300-*.
-- "ImageUrl" is intentionally NOT updated on conflict: seed_speaking_exams_image_urls.sql owns it.
-- ============================================

BEGIN;

INSERT INTO "speaking_exams" (
  "Id", "Title", "TaskText", "ExamType", "Level",
  "Tags", "ImageUrl", "CreatedAt", "CreatedBy"
) VALUES
(
  'e7b9b24f-19d1-4d40-97c1-88d6ef51746f',
  E'Speaking Part 1: Hometown',
  E'Let’s talk about your hometown or village.\n\n- What kind of place is it?\n- What’s the most interesting part of your town/village?\n- What kind of jobs do the people in your town/village do?\n- Would you say it’s a good place to live? (Why?)',
  1, 'B1', 'ielts,speaking,part1,hometown',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '709dff3c-09c2-4b65-8fc7-8a910a9de42e',
  E'Speaking Part 1: Work or Studies',
  E'Let’s talk about your work or studies.\n\n- Do you work or are you a student?\n- Why did you choose that job/subject?\n- What is the most difficult part of your job/studies?\n- What do you like most about your job/studies?',
  1, 'B1', 'ielts,speaking,part1,work,studies',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000001',
  E'Speaking Part 1: Family and Friends',
  E'Let’s talk about your family and friends.\n\n- How many people are there in your family?\n- Who in your family are you closest to? (Why?)\n- How often do you meet your friends?\n- What do you usually do when you spend time with friends?',
  1, 'B1', 'ielts,speaking,part1,family,friends',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000002',
  E'Speaking Part 1: Hobbies',
  E'Let’s talk about your hobbies.\n\n- What do you like to do in your free time?\n- How did you first become interested in this hobby?\n- Do you prefer to do your hobbies alone or with other people? (Why?)\n- Is there a hobby you would like to try in the future?',
  1, 'B1', 'ielts,speaking,part1,hobbies,free-time',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000003',
  E'Speaking Part 1: Daily Routine',
  E'Let’s talk about your daily routine.\n\n- What does a typical day look like for you?\n- Which part of the day do you enjoy most? (Why?)\n- Do you prefer to plan your day or do things spontaneously?\n- Has your daily routine changed in the last few years?',
  1, 'B1', 'ielts,speaking,part1,daily-routine',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '0d0a6176-b321-47b3-9ac0-925e98e43a70',
  E'Speaking Part 2: Describe a book',
  E'Describe a book that you enjoyed reading because you had to think a lot.\n\nYou should say:\n- what this book was\n- why you decided to read it\n- what reading this book made you think about\n\nand explain why you enjoyed reading it.',
  2, 'B2', 'ielts,speaking,part2,book',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '7f1ff48d-04b9-41e9-9055-ea6477eeb2f7',
  E'Speaking Part 2: Describe a historical building',
  E'Describe a historical building you have visited.\n\nYou should say:\n- where it was\n- what it looked like\n- what you learned there\n\nand explain why you liked visiting this building.',
  2, 'B2', 'ielts,speaking,part2,building,history',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000004',
  E'Speaking Part 2: Describe a friend',
  E'Describe a friend who has had a positive influence on you.\n\nYou should say:\n- who this person is\n- how you met\n- what you often do together\n\nand explain why this friend has been a positive influence on you.',
  2, 'B2', 'ielts,speaking,part2,friend,people',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000005',
  E'Speaking Part 2: Describe a memorable event',
  E'Describe a memorable event that you attended.\n\nYou should say:\n- what the event was\n- where and when it took place\n- who you went with\n\nand explain why this event was memorable for you.',
  2, 'B2', 'ielts,speaking,part2,event',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000006',
  E'Speaking Part 2: Describe a place you would like to visit',
  E'Describe a place you would like to visit in the future.\n\nYou should say:\n- where this place is\n- how you first heard about it\n- what you would do there\n\nand explain why you would like to visit this place.',
  2, 'B2', 'ielts,speaking,part2,place,travel',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '07c8d7cd-ebc0-4b0c-a5bf-831a1d5ab091',
  E'Speaking Part 3: Reading and Books',
  E'Let’s consider reading and books in general.\n\n- Do people read more today than in the past?\n- Do you think printed books will eventually disappear completely?\n- What are the advantages of reading a book compared to watching a movie based on the book?',
  3, 'C1', 'ielts,speaking,part3,reading,books',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  'bafe1d22-f303-4297-964d-6f5f77a5e32d',
  E'Speaking Part 3: Historical Buildings',
  E'Let’s consider historical buildings in general.\n\n- Why do you think people like to visit historical buildings?\n- Should the government pay to preserve historical buildings, or should they be funded privately?\n- What impact does preserving historical buildings have on a city’s development?',
  3, 'C1', 'ielts,speaking,part3,building,history',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000007',
  E'Speaking Part 3: Technology',
  E'Let’s consider technology in everyday life.\n\n- How has technology changed the way people communicate?\n- Do you think people depend on technology too much? (Why?)\n- What are the possible effects of artificial intelligence on the jobs people do?',
  3, 'C1', 'ielts,speaking,part3,technology',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000008',
  E'Speaking Part 3: Environment',
  E'Let’s consider the environment in general.\n\n- What do you think are the most serious environmental problems today?\n- Who should take more responsibility for protecting the environment: governments, companies or individuals?\n- Can small changes in daily habits really make a difference?',
  3, 'C1', 'ielts,speaking,part3,environment',
  '', now(), '00000000-0000-0000-0000-000000000000'
),
(
  '31000000-0000-4000-8300-000000000009',
  E'Speaking Part 3: Tradition',
  E'Let’s consider traditions and customs in general.\n\n- Why do some people think it is important to keep traditions alive?\n- How have traditional celebrations changed in your country in recent years?\n- Do you think young people are less interested in traditions than older people? (Why?)',
  3, 'C1', 'ielts,speaking,part3,tradition,culture',
  '', now(), '00000000-0000-0000-0000-000000000000'
)
ON CONFLICT ("Id") DO UPDATE SET
  "Title" = EXCLUDED."Title",
  "TaskText" = EXCLUDED."TaskText",
  "ExamType" = EXCLUDED."ExamType",
  "Level" = EXCLUDED."Level",
  "Tags" = EXCLUDED."Tags";

COMMIT;
