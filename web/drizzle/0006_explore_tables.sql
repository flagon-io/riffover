ALTER TABLE "discover_song" RENAME TO "explore_song";--> statement-breakpoint
ALTER TABLE "discover_index_state" RENAME TO "explore_index_state";--> statement-breakpoint
ALTER TABLE "explore_song" RENAME CONSTRAINT "discover_song_pkey" TO "explore_song_pkey";--> statement-breakpoint
ALTER TABLE "explore_index_state" RENAME CONSTRAINT "discover_index_state_pkey" TO "explore_index_state_pkey";--> statement-breakpoint
ALTER INDEX "discover_song_search_idx" RENAME TO "explore_song_search_idx";--> statement-breakpoint
ALTER INDEX "discover_song_trgm_idx" RENAME TO "explore_song_trgm_idx";--> statement-breakpoint
ALTER INDEX "discover_song_match_idx" RENAME TO "explore_song_match_idx";--> statement-breakpoint
ALTER INDEX "discover_song_listed_idx" RENAME TO "explore_song_listed_idx";