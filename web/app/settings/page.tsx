import { redirect } from "next/navigation";

/** next.config.ts sends /settings to the first section before this runs; this covers anything that skips it. */
export default function SettingsIndex() {
  redirect("/settings/profile");
}
