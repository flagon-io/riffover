-- Accounts made before badges existed never got PRE-ALPHA PLAYER (new accounts get it as they're made). Riffover is
-- still in pre-alpha, so every account there is qualifies. Dated when the account was made; safe to run again.
INSERT INTO "user_badge" ("user_id", "badge_id", "awarded_at", "source")
SELECT "id", 'pre-alpha', "created_at", 'account' FROM "user"
ON CONFLICT DO NOTHING;
