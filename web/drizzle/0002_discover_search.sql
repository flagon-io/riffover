-- pg_trgm: typo-tolerant search (similarity). Neon and PGlite both ship it.
CREATE EXTENSION IF NOT EXISTS pg_trgm;--> statement-breakpoint
CREATE TABLE "discover_index_state" (
	"source" text PRIMARY KEY NOT NULL,
	"fingerprint" text NOT NULL,
	"count" integer NOT NULL,
	"synced_at" timestamp with time zone DEFAULT now() NOT NULL
);
--> statement-breakpoint
CREATE TABLE "discover_song" (
	"id" text PRIMARY KEY NOT NULL,
	"source" text NOT NULL,
	"ref_id" text NOT NULL,
	"title" text NOT NULL,
	"artist" text NOT NULL,
	"title_fold" text NOT NULL,
	"artist_fold" text NOT NULL,
	"extra_fold" text NOT NULL,
	"search_text" text NOT NULL,
	"search" "tsvector" GENERATED ALWAYS AS (setweight(to_tsvector('simple'::regconfig, title_fold), 'A') || setweight(to_tsvector('simple'::regconfig, artist_fold), 'B') || setweight(to_tsvector('simple'::regconfig, extra_fold), 'C')) STORED,
	"match_artist" text NOT NULL,
	"match_title" text NOT NULL,
	"duration_sec" real,
	"chart_origin" text,
	"license_id" text NOT NULL,
	"is_open" boolean NOT NULL,
	"has_audio" boolean NOT NULL,
	"instruments" text[] NOT NULL,
	"difficulties" text[] NOT NULL,
	"listed_at" timestamp with time zone,
	"song" jsonb NOT NULL
);
--> statement-breakpoint
CREATE INDEX "discover_song_search_idx" ON "discover_song" USING gin ("search");--> statement-breakpoint
CREATE INDEX "discover_song_trgm_idx" ON "discover_song" USING gin ("search_text" gin_trgm_ops);--> statement-breakpoint
CREATE INDEX "discover_song_match_idx" ON "discover_song" USING btree ("match_artist","match_title");--> statement-breakpoint
CREATE INDEX "discover_song_listed_idx" ON "discover_song" USING btree ("listed_at");