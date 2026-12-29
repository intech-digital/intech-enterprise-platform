-- After the newer image is ready to start again. A held handover right whose tracking right was withdrawn meanwhile stays held for a decision.
BEGIN;
SET LOCAL lock_timeout='5s';
WITH back AS (
  DELETE FROM rollback_hold.project_action_grants h
  WHERE (h."RevokedAt" IS NOT NULL OR h."Action"<>'HandoverWrite' OR NOT h.had_tracking OR EXISTS(SELECT 1 FROM procurement.project_action_grants t
      WHERE t."UserId"=h."UserId" AND t."ProjectId"=h."ProjectId" AND t."Action"='TrackingWrite' AND t."RevokedAt" IS NULL))
  RETURNING "Id","UserId","ProjectId","CompanyId","BusinessUnitId","Action","Reach","GrantedBy","GrantedAt","RevokedBy","RevokedAt","Version")
INSERT INTO procurement.project_action_grants("Id","UserId","ProjectId","CompanyId","BusinessUnitId","Action","Reach","GrantedBy","GrantedAt","RevokedBy","RevokedAt","Version")
SELECT * FROM back;
COMMIT;
SELECT count(*) AS still_held FROM rollback_hold.project_action_grants;
