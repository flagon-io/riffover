CREATE TABLE "chart" (
	"fingerprint" text PRIMARY KEY NOT NULL,
	"instrument" text NOT NULL,
	"difficulty" text NOT NULL,
	"canonical" text NOT NULL,
	"note_count" integer NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL
);
--> statement-breakpoint
CREATE TABLE "device_authorization" (
	"id" text PRIMARY KEY NOT NULL,
	"device_code_hash" text NOT NULL,
	"user_code" text NOT NULL,
	"device_name" text NOT NULL,
	"platform" text NOT NULL,
	"status" text DEFAULT 'pending' NOT NULL,
	"user_id" text,
	"expires_at" timestamp with time zone NOT NULL,
	"interval_sec" integer DEFAULT 5 NOT NULL,
	"last_polled_at" timestamp with time zone,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	CONSTRAINT "device_authorization_device_code_hash_unique" UNIQUE("device_code_hash"),
	CONSTRAINT "device_authorization_user_code_unique" UNIQUE("user_code")
);
--> statement-breakpoint
CREATE TABLE "device_session" (
	"id" text PRIMARY KEY NOT NULL,
	"user_id" text NOT NULL,
	"name" text NOT NULL,
	"platform" text NOT NULL,
	"kind" text DEFAULT 'device' NOT NULL,
	"scope" text NOT NULL,
	"refresh_hash" text NOT NULL,
	"access_hash" text NOT NULL,
	"access_expires_at" timestamp with time zone NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"last_used_at" timestamp with time zone DEFAULT now() NOT NULL,
	"last_location" text,
	"revoked_at" timestamp with time zone,
	"revoked_reason" text
);
--> statement-breakpoint
CREATE TABLE "follow" (
	"follower_id" text NOT NULL,
	"followee_id" text NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	CONSTRAINT "follow_follower_id_followee_id_pk" PRIMARY KEY("follower_id","followee_id")
);
--> statement-breakpoint
CREATE TABLE "play" (
	"id" text PRIMARY KEY NOT NULL,
	"user_id" text NOT NULL,
	"replay_id" text NOT NULL,
	"fingerprint" text NOT NULL,
	"instrument" text NOT NULL,
	"difficulty" text NOT NULL,
	"song_title" text NOT NULL,
	"song_artist" text NOT NULL,
	"song_source" text NOT NULL,
	"score" integer NOT NULL,
	"accuracy" real NOT NULL,
	"hits" integer NOT NULL,
	"misses" integer NOT NULL,
	"perfects" integer NOT NULL,
	"overstrums" integer NOT NULL,
	"max_streak" integer NOT NULL,
	"playable" integer NOT NULL,
	"notes" integer NOT NULL,
	"full_combo" boolean NOT NULL,
	"surge_activations" integer NOT NULL,
	"ghost_inputs" integer DEFAULT 0 NOT NULL,
	"completed" boolean NOT NULL,
	"duration_ms" integer NOT NULL,
	"leniency" text NOT NULL,
	"device" text NOT NULL,
	"tap_mode" boolean NOT NULL,
	"no_fail" boolean NOT NULL,
	"game" text NOT NULL,
	"ranked" boolean NOT NULL,
	"status" text DEFAULT 'ok' NOT NULL,
	"flags" text[] NOT NULL,
	"stats" jsonb NOT NULL,
	"claimed" jsonb,
	"replay_key" text,
	"played_at" timestamp with time zone NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"reviewed_by" text,
	"reviewed_at" timestamp with time zone
);
--> statement-breakpoint
CREATE TABLE "ranked_chart" (
	"fingerprint" text PRIMARY KEY NOT NULL,
	"song_ref" text NOT NULL,
	"title" text NOT NULL,
	"artist" text NOT NULL,
	"instrument" text NOT NULL,
	"difficulty" text NOT NULL,
	"added_by" text NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL
);
--> statement-breakpoint
CREATE TABLE "score_report" (
	"id" text PRIMARY KEY NOT NULL,
	"play_id" text NOT NULL,
	"reporter_id" text NOT NULL,
	"reason" text NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"resolved_at" timestamp with time zone
);
--> statement-breakpoint
CREATE TABLE "username_redirect" (
	"old_username" text PRIMARY KEY NOT NULL,
	"user_id" text NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL
);
--> statement-breakpoint
ALTER TABLE "user" ADD COLUMN "bio" text;--> statement-breakpoint
ALTER TABLE "user" ADD COLUMN "main_instrument" text;--> statement-breakpoint
ALTER TABLE "user" ADD COLUMN "profile_public" boolean DEFAULT true NOT NULL;--> statement-breakpoint
ALTER TABLE "device_authorization" ADD CONSTRAINT "device_authorization_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "device_session" ADD CONSTRAINT "device_session_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "follow" ADD CONSTRAINT "follow_follower_id_user_id_fk" FOREIGN KEY ("follower_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "follow" ADD CONSTRAINT "follow_followee_id_user_id_fk" FOREIGN KEY ("followee_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "play" ADD CONSTRAINT "play_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "play" ADD CONSTRAINT "play_fingerprint_chart_fingerprint_fk" FOREIGN KEY ("fingerprint") REFERENCES "public"."chart"("fingerprint") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "play" ADD CONSTRAINT "play_reviewed_by_user_id_fk" FOREIGN KEY ("reviewed_by") REFERENCES "public"."user"("id") ON DELETE set null ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "score_report" ADD CONSTRAINT "score_report_play_id_play_id_fk" FOREIGN KEY ("play_id") REFERENCES "public"."play"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "score_report" ADD CONSTRAINT "score_report_reporter_id_user_id_fk" FOREIGN KEY ("reporter_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "username_redirect" ADD CONSTRAINT "username_redirect_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
CREATE INDEX "device_authorization_expires_idx" ON "device_authorization" USING btree ("expires_at");--> statement-breakpoint
CREATE INDEX "device_session_user_id_idx" ON "device_session" USING btree ("user_id");--> statement-breakpoint
CREATE INDEX "follow_followee_idx" ON "follow" USING btree ("followee_id");--> statement-breakpoint
CREATE UNIQUE INDEX "play_user_replay_idx" ON "play" USING btree ("user_id","replay_id");--> statement-breakpoint
CREATE INDEX "play_board_idx" ON "play" USING btree ("fingerprint","score");--> statement-breakpoint
CREATE INDEX "play_user_played_idx" ON "play" USING btree ("user_id","played_at");--> statement-breakpoint
CREATE INDEX "play_status_idx" ON "play" USING btree ("status");--> statement-breakpoint
CREATE INDEX "ranked_chart_song_idx" ON "ranked_chart" USING btree ("song_ref");--> statement-breakpoint
CREATE UNIQUE INDEX "score_report_once_idx" ON "score_report" USING btree ("play_id","reporter_id");--> statement-breakpoint
CREATE INDEX "username_redirect_user_id_idx" ON "username_redirect" USING btree ("user_id");