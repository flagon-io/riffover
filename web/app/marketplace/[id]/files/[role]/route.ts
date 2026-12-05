import { roleNames, type FileRole } from "@/lib/marketplace/package";
import { error } from "@/lib/server/http";
import { getCurrentUser, isActiveAdmin } from "@/lib/server/session";
import { canView, downloadUrl, getListing, ownerOf } from "@/lib/server/submissions";

/**
 * GET /marketplace/:id/files/:role: download one file of a package. Approved packages are open to
 * everyone; pending and rejected ones only to their uploader and admins. The bucket is private, so this
 * redirects to a URL that works for a few minutes.
 */
export async function GET(request: Request, { params }: { params: Promise<{ id: string; role: string }> }) {
  const { id, role } = await params;
  if (!roleNames.includes(role as FileRole)) return error(404, "Not Found");
  const listing = await getListing(id).catch(() => null);
  if (!listing) return error(404, "Not Found");
  const viewer = listing.status === "approved" ? null : await getCurrentUser(request.headers);
  if (!canView(listing, await ownerOf(id), viewer, isActiveAdmin(viewer))) return error(404, "Not Found");
  const url = await downloadUrl(id, role as FileRole, listing.status === "approved");
  if (!url) return error(404, "Not Found");
  return new Response(null, { status: 302, headers: { location: url, "cache-control": "private, no-store" } });
}
