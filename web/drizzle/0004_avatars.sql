CREATE TABLE "avatar_report" (
	"id" text PRIMARY KEY NOT NULL,
	"user_id" text NOT NULL,
	"reporter_id" text NOT NULL,
	"avatar_id" text,
	"reason" text NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"resolved_at" timestamp with time zone
);
--> statement-breakpoint
ALTER TABLE "user" ADD COLUMN "avatar_id" text;--> statement-breakpoint
ALTER TABLE "user" ADD COLUMN "use_gravatar" boolean DEFAULT true NOT NULL;--> statement-breakpoint
ALTER TABLE "user" ADD COLUMN "gravatar_id" text;--> statement-breakpoint
ALTER TABLE "user" ADD COLUMN "gravatar_checked_at" timestamp with time zone;--> statement-breakpoint
ALTER TABLE "avatar_report" ADD CONSTRAINT "avatar_report_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "avatar_report" ADD CONSTRAINT "avatar_report_reporter_id_user_id_fk" FOREIGN KEY ("reporter_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
CREATE UNIQUE INDEX "avatar_report_once" ON "avatar_report" USING btree ("user_id","reporter_id","avatar_id");