ALTER TABLE "submission" ADD COLUMN "track_key" text;--> statement-breakpoint
ALTER TABLE "submission" ADD COLUMN "chart_version" integer;--> statement-breakpoint
ALTER TABLE "submission" ADD COLUMN "chart_sha256" text;--> statement-breakpoint
ALTER TABLE "submission" ADD COLUMN "chart_how" text;--> statement-breakpoint
ALTER TABLE "submission" ADD COLUMN "revision" integer DEFAULT 1 NOT NULL;--> statement-breakpoint
CREATE UNIQUE INDEX "submission_user_track_idx" ON "submission" USING btree ("user_id","track_key");