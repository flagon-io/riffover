import { AVATAR_MAX_BYTES, AvatarError, type Crop, removeUploadedAvatar, setUploadedAvatar } from "@/lib/server/avatars";
import { error, json, limit, requireUser } from "@/lib/server/http";

/**
 * POST /settings/profile/avatar: a new avatar (multipart: `file`, and the square crop as fractions `x`, `y`,
 * `size`). DELETE: remove the upload. Signed in, same site, 10 uploads an hour.
 */
export async function POST(request: Request) {
  const g = await requireUser(request);
  if (!g.ok) return g.response;
  const limited = await limit(`avatar:${g.user.id}`, 10, 60 * 60);
  if (limited) return limited;
  const declared = Number(request.headers.get("content-length") ?? 0);
  if (declared > AVATAR_MAX_BYTES + 64 * 1024) return error(413, "Pick an image under 5 MB.");
  let form: FormData;
  try {
    form = await request.formData();
  } catch {
    return error(400, "Send the image as a form upload.");
  }
  const file = form.get("file");
  if (!(file instanceof File)) return error(422, "Choose an image.", { errors: { file: ["Choose an image."] } });
  if (file.size > AVATAR_MAX_BYTES) return error(413, "Pick an image under 5 MB.");
  const num = (k: string) => (form.get(k) === null ? NaN : Number(form.get(k)));
  const crop: Crop | undefined = Number.isFinite(num("size")) ? { x: num("x"), y: num("y"), size: num("size") } : undefined;
  try {
    const image = await setUploadedAvatar(g.user.id, new Uint8Array(await file.arrayBuffer()), crop);
    return json({ image });
  } catch (e) {
    if (e instanceof AvatarError) return error(422, e.message, { errors: { file: [e.message] } });
    throw e;
  }
}

export async function DELETE(request: Request) {
  const g = await requireUser(request);
  if (!g.ok) return g.response;
  return json({ image: await removeUploadedAvatar(g.user.id) });
}
