CREATE SEQUENCE "public"."songlist_rev" INCREMENT BY 1 MINVALUE 1 MAXVALUE 9223372036854775807 START WITH 1 CACHE 1;--> statement-breakpoint
CREATE TABLE "songlist" (
	"user_id" text NOT NULL,
	"id" text NOT NULL,
	"name" text NOT NULL,
	"kind" text DEFAULT 'list' NOT NULL,
	"updated_at" timestamp with time zone NOT NULL,
	"deleted" boolean DEFAULT false NOT NULL,
	"rev" bigint DEFAULT nextval('songlist_rev') NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	CONSTRAINT "songlist_user_id_id_pk" PRIMARY KEY("user_id","id")
);
--> statement-breakpoint
CREATE TABLE "songlist_item" (
	"user_id" text NOT NULL,
	"list_id" text NOT NULL,
	"song_key" text NOT NULL,
	"title" text NOT NULL,
	"artist" text NOT NULL,
	"added_at" timestamp with time zone NOT NULL,
	"updated_at" timestamp with time zone NOT NULL,
	"deleted" boolean DEFAULT false NOT NULL,
	"rev" bigint DEFAULT nextval('songlist_rev') NOT NULL,
	CONSTRAINT "songlist_item_user_id_list_id_song_key_pk" PRIMARY KEY("user_id","list_id","song_key")
);
--> statement-breakpoint
ALTER TABLE "songlist" ADD CONSTRAINT "songlist_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "songlist_item" ADD CONSTRAINT "songlist_item_user_id_user_id_fk" FOREIGN KEY ("user_id") REFERENCES "public"."user"("id") ON DELETE cascade ON UPDATE no action;--> statement-breakpoint
CREATE INDEX "songlist_user_rev_idx" ON "songlist" USING btree ("user_id","rev");--> statement-breakpoint
CREATE INDEX "songlist_item_user_rev_idx" ON "songlist_item" USING btree ("user_id","rev");