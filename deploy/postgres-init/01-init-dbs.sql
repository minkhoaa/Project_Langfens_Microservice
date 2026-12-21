-- Consolidated PostgreSQL server initialization for Langfens (9 logical DBs, 9 distinct least-privilege roles).
-- Executed automatically on first boot by postgres:16-alpine (/docker-entrypoint-initdb.d).

DO $$
DECLARE
    svc RECORD;
BEGIN
    FOR svc IN
        SELECT * FROM (VALUES
            ('auth', 'auth', 'auth-db'),
            ('exam', 'exam', 'exam-db'),
            ('attempt', 'attempt', 'attempt-db'),
            ('course', 'course', 'course-db'),
            ('vocabulary', 'vocabulary', 'vocabulary-db'),
            ('writing', 'writing', 'writing-db'),
            ('speaking', 'speaking', 'speaking-db'),
            ('dictionary', 'dictionary', 'dictionary-db'),
            ('gamification', 'gamification', 'gamification-db')
        ) AS t(role_name, role_pass, db_name)
    LOOP
        IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = svc.role_name) THEN
            EXECUTE format('CREATE ROLE %I WITH LOGIN PASSWORD %L NOSUPERUSER NOCREATEDB NOCREATEROLE', svc.role_name, svc.role_pass);
        END IF;
    END LOOP;
END $$;

CREATE DATABASE "auth-db" OWNER "auth";
CREATE DATABASE "exam-db" OWNER "exam";
CREATE DATABASE "attempt-db" OWNER "attempt";
CREATE DATABASE "course-db" OWNER "course";
CREATE DATABASE "vocabulary-db" OWNER "vocabulary";
CREATE DATABASE "writing-db" OWNER "writing";
CREATE DATABASE "speaking-db" OWNER "speaking";
CREATE DATABASE "dictionary-db" OWNER "dictionary";
CREATE DATABASE "gamification-db" OWNER "gamification";

REVOKE ALL ON DATABASE "auth-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "exam-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "attempt-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "course-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "vocabulary-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "writing-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "speaking-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "dictionary-db" FROM PUBLIC;
REVOKE ALL ON DATABASE "gamification-db" FROM PUBLIC;
