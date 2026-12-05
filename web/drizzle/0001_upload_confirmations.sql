ALTER TABLE "submission" ADD COLUMN "license_confirmed" boolean DEFAULT false NOT NULL;--> statement-breakpoint
ALTER TABLE "submission" ADD COLUMN "infringement_acknowledged" boolean DEFAULT false NOT NULL;--> statement-breakpoint
ALTER TABLE "submission" ADD COLUMN "chart_origin" text DEFAULT 'authored' NOT NULL;