import { createHmac } from "node:crypto";
import { GET as authGET, POST as authPOST } from "@/app/auth/[...all]/route";
import { setEmailSender, type Email } from "@/lib/server/email";

export const ORIGIN = "http://localhost:3100";

/** A tiny cookie jar: keeps name=value from every Set-Cookie it sees. */
export class Jar {
  cookies = new Map<string, string>();
  take(res: Response) {
    for (const c of res.headers.getSetCookie()) {
      const [pair, ...attrs] = c.split(";");
      const i = pair.indexOf("=");
      const name = pair.slice(0, i).trim();
      const value = pair.slice(i + 1).trim();
      const expired = attrs.some((a) => /max-age=0\b/i.test(a.trim())) || value === "";
      if (expired) this.cookies.delete(name);
      else this.cookies.set(name, value);
    }
    return res;
  }
  header() {
    return [...this.cookies].map(([k, v]) => `${k}=${v}`).join("; ");
  }
}

export function request(path: string, init: { method?: string; body?: unknown; jar?: Jar; origin?: string | null; headers?: Record<string, string> } = {}) {
  const headers: Record<string, string> = { ...init.headers };
  if (init.body !== undefined && !(init.body instanceof Uint8Array)) headers["content-type"] = "application/json";
  if (init.origin !== null) headers.origin = init.origin ?? ORIGIN;
  if (init.jar && init.jar.cookies.size) headers.cookie = init.jar.header();
  const body = init.body === undefined ? undefined : init.body instanceof Uint8Array ? (init.body as BodyInit) : JSON.stringify(init.body);
  return new Request(new URL(path, ORIGIN), { method: init.method ?? (body ? "POST" : "GET"), headers, body });
}

/** Calls Better Auth's route handler the way a browser would. */
export async function authCall(path: string, body?: unknown, jar?: Jar) {
  const req = request(`/auth${path}`, { body, jar, method: body === undefined ? "GET" : "POST" });
  const res = await (req.method === "GET" ? authGET(req) : authPOST(req));
  jar?.take(res);
  return res;
}

export const sentEmails: Email[] = [];
setEmailSender({
  async send(email) {
    sentEmails.push(email);
  },
});

/** Signs up, follows the verification link from the email, and returns a signed-in jar. */
export async function signUp(username: string, password = "correct horse battery") {
  const jar = new Jar();
  const email = `${username}@example.com`;
  const res = await authCall("/sign-up/email", { email, password, name: username, username, country: "US" }, jar);
  if (!res.ok) throw new Error(`sign-up failed: ${res.status} ${await res.text()}`);
  if (!jar.cookies.size) {
    const mail = [...sentEmails].reverse().find((m) => m.to === email);
    const link = mail?.text.match(/https?:\/\/\S+/)?.[0];
    if (!link) throw new Error("no verification email");
    const u = new URL(link);
    const verify = await authCall(`${u.pathname.replace(/^\/auth/, "")}${u.search}`, undefined, jar);
    if (verify.status >= 400) throw new Error(`verify failed: ${verify.status}`);
  }
  return { jar, email, password };
}

/* ---------- TOTP (RFC 6238), to complete two-factor flows in tests ---------- */

function base32Decode(s: string) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = "";
  for (const ch of s.replace(/=+$/, "").toUpperCase()) bits += alphabet.indexOf(ch).toString(2).padStart(5, "0");
  const out = new Uint8Array(Math.floor(bits.length / 8));
  for (let i = 0; i < out.length; i++) out[i] = parseInt(bits.slice(i * 8, i * 8 + 8), 2);
  return out;
}

export function totp(totpUri: string, at = Date.now()) {
  const secret = new URL(totpUri).searchParams.get("secret")!;
  const counter = Math.floor(at / 1000 / 30);
  const msg = Buffer.alloc(8);
  msg.writeBigUInt64BE(BigInt(counter));
  const h = createHmac("sha1", Buffer.from(base32Decode(secret))).update(msg).digest();
  const o = h[h.length - 1] & 0xf;
  const code = ((h.readUInt32BE(o) & 0x7fffffff) % 1_000_000).toString().padStart(6, "0");
  return code;
}
