"use client";

import { Analytics } from "@vercel/analytics/next";
import { withoutRoomCode } from "@/lib/rooms";

/** Vercel's page counts, with room codes taken out of the addresses first. */
export default function VisitorCounts() {
  return <Analytics beforeSend={(event) => ({ ...event, url: withoutRoomCode(event.url) })} />;
}
