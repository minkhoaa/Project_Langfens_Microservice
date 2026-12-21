-- ============================================
-- Speaking Exams: seed ImageUrl for all rows
-- Generated: 2026-06-08
--
-- Idempotent UPDATEs — safe to re-run.
-- All URLs point to Cloudinary (consistent with the
-- reading/listening/writing convention).
-- ============================================

BEGIN;

-- Part 1 — Personal questions
UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935695/ielts/speaking/part1-introduce-yourself.png'
 WHERE "Title" = 'Introduce Yourself';

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935697/ielts/speaking/part1-family-and-friends.png'
 WHERE "Title" IN ('Family and Friends', 'Speaking Part 1: Family and Friends');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935699/ielts/speaking/part1-hometown.png'
 WHERE "Title" IN ('Hometown', 'Speaking Part 1: Hometown');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935702/ielts/speaking/part1-hobbies.png'
 WHERE "Title" IN ('Hobbies', 'Speaking Part 1: Hobbies');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935704/ielts/speaking/part1-work-or-study.png'
 WHERE "Title" IN ('Work or Study', 'Speaking Part 1: Work or Studies');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935706/ielts/speaking/part1-daily-routine.png'
 WHERE "Title" IN ('Daily Routine', 'Speaking Part 1: Daily Routine');

-- Part 2 — Cue cards
UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935709/ielts/speaking/part2-describe-friend.png'
 WHERE "Title" IN ('Describe a Friend', 'Speaking Part 2: Describe a friend');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935711/ielts/speaking/part2-describe-place.png'
 WHERE "Title" IN ('Describe a Place', 'Speaking Part 2: Describe a historical building', 'Speaking Part 2: Describe a place you would like to visit');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935714/ielts/speaking/part2-describe-object.png'
 WHERE "Title" IN ('Describe an Object', 'Speaking Part 2: Describe a book');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935717/ielts/speaking/part2-describe-event.png'
 WHERE "Title" IN ('Describe an Event', 'Speaking Part 2: Describe a memorable event');

-- Part 3 — Discussion
UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935719/ielts/speaking/part3-discuss-technology.png'
 WHERE "Title" IN ('Technology', 'Speaking Part 3: Historical Buildings', 'Speaking Part 3: Technology');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935785/ielts/speaking/part3-discuss-environment.png'
 WHERE "Title" IN ('Environment', 'Speaking Part 3: Environment');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935788/ielts/speaking/part3-discuss-education.png'
 WHERE "Title" IN ('Education', 'Speaking Part 3: Reading and Books');

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935790/ielts/speaking/part3-discuss-work.png'
 WHERE "Title" = 'Work and Career';

UPDATE speaking_exams
   SET "ImageUrl" = 'https://res.cloudinary.com/df41zs8il/image/upload/v1780935792/ielts/speaking/part3-discuss-tradition.png'
 WHERE "Title" IN ('Tradition', 'Speaking Part 3: Tradition');

COMMIT;

-- Verification
SELECT "Title", "ImageUrl"
  FROM speaking_exams
 WHERE "ImageUrl" != ''
 ORDER BY "ExamType", "Title";
