CREATE TABLE "chart_vote" (
	"user_id" text NOT NULL,
	"song_ref" text NOT NULL,
	"vote" smallint NOT NULL,
	"fingerprint" text,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"updated_at" timestamp with time zone DEFAULT now() NOT NULL,
	CONSTRAINT "chart_vote_user_id_song_ref_pk" PRIMARY KEY("user_id","song_ref"),
	CONSTRAINT "chart_vote_vote_check" CHECK ("chart_vote"."vote" in (-1, 1))
);
--> statement-breakpoint
ALTER TABLE "chart_vote" ADD CONSTRAINT "chart_vote_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
CREATE INDEX "chart_vote_song_idx" ON "chart_vote" USING btree ("song_ref");