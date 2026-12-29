-- Before running an image older than 8413696: set aside direct grants that it cannot read. Nothing is discarded.
BEGIN;
SET LOCAL lock_timeout='5s';
CREATE SCHEMA IF NOT EXISTS rollback_hold;
REVOKE ALL ON SCHEMA rollback_hold FROM PUBLIC;
CREATE TABLE rollback_hold.project_action_grants AS
SELECT g.*, EXISTS(SELECT 1 FROM procurement.project_action_grants t WHERE t."UserId"=g."UserId" AND t."ProjectId"=g."ProjectId"
  AND t."Action"='TrackingWrite' AND t."RevokedAt" IS NULL) AS had_tracking, now() AS held_at
FROM procurement.project_action_grants g WHERE g."Action" IN ('HandoverWrite','ContractValueRead');
DELETE FROM procurement.project_action_grants g USING rollback_hold.project_action_grants h WHERE g."Id"=h."Id";
DO $$ BEGIN IF EXISTS(SELECT 1 FROM procurement.project_action_grants WHERE "Action" IN ('HandoverWrite','ContractValueRead')) THEN RAISE EXCEPTION 'hold_incomplete'; END IF; END $$;
COMMIT;
