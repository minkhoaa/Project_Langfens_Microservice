-- =============================================================================
-- Clean-Room Auth Seed: Roles + Admin / ContentReviewer / Learner Users
-- Target DB: auth-db
-- Password for all clean-room seed accounts: LangfensSeed!2026 (dev/local only)
-- =============================================================================

BEGIN;

INSERT INTO roles ("Id", "Name", "NormalizedName", "ConcurrencyStamp") VALUES
  ('10000000-0000-4000-8000-000000000001', 'ADMIN', 'ADMIN', 'role-admin-v1'),
  ('10000000-0000-4000-8000-000000000002', 'CONTENT_REVIEWER', 'CONTENT_REVIEWER', 'role-reviewer-v1'),
  ('10000000-0000-4000-8000-000000000003', 'USER', 'USER', 'role-user-v1')
ON CONFLICT ("NormalizedName") DO NOTHING;

INSERT INTO users (
  "Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail",
  "EmailConfirmed", "PasswordHash", "SecurityStamp", "ConcurrencyStamp",
  "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount"
) VALUES
(
  '20000000-0000-4000-8000-000000000001',
  'admin@langfens.local', 'ADMIN@LANGFENS.LOCAL',
  'admin@langfens.local', 'ADMIN@LANGFENS.LOCAL',
  true,
  'AQAAAAIAAYagAAAAEKZEmMSVf/WgPrrFDhdY4fME1Sj+y1aj0s/h+tteSwoTObTcq+Wu1NalpIZPta0E5g==',
  'SEC-ADMIN-V1', 'CONC-ADMIN-V1',
  false, false, true, 0
),
(
  '20000000-0000-4000-8000-000000000002',
  'reviewer@langfens.local', 'REVIEWER@LANGFENS.LOCAL',
  'reviewer@langfens.local', 'REVIEWER@LANGFENS.LOCAL',
  true,
  'AQAAAAIAAYagAAAAEKZEmMSVf/WgPrrFDhdY4fME1Sj+y1aj0s/h+tteSwoTObTcq+Wu1NalpIZPta0E5g==',
  'SEC-REVIEWER-V1', 'CONC-REVIEWER-V1',
  false, false, true, 0
),
(
  '20000000-0000-4000-8000-000000000003',
  'learner@langfens.local', 'LEARNER@LANGFENS.LOCAL',
  'learner@langfens.local', 'LEARNER@LANGFENS.LOCAL',
  true,
  'AQAAAAIAAYagAAAAEKZEmMSVf/WgPrrFDhdY4fME1Sj+y1aj0s/h+tteSwoTObTcq+Wu1NalpIZPta0E5g==',
  'SEC-LEARNER-V1', 'CONC-LEARNER-V1',
  false, false, true, 0
)
ON CONFLICT ("Id") DO UPDATE SET
  "Email" = EXCLUDED."Email",
  "NormalizedEmail" = EXCLUDED."NormalizedEmail",
  "EmailConfirmed" = true;

INSERT INTO user_roles ("UserId", "RoleId")
SELECT '20000000-0000-4000-8000-000000000001', r."Id" FROM roles r WHERE r."NormalizedName" IN ('ADMIN', 'USER')
ON CONFLICT ("UserId", "RoleId") DO NOTHING;

INSERT INTO user_roles ("UserId", "RoleId")
SELECT '20000000-0000-4000-8000-000000000002', r."Id" FROM roles r WHERE r."NormalizedName" IN ('CONTENT_REVIEWER', 'USER')
ON CONFLICT ("UserId", "RoleId") DO NOTHING;

INSERT INTO user_roles ("UserId", "RoleId")
SELECT '20000000-0000-4000-8000-000000000003', r."Id" FROM roles r WHERE r."NormalizedName" = 'USER'
ON CONFLICT ("UserId", "RoleId") DO NOTHING;

COMMIT;
