import { beforeAll, describe, expect, it } from "vitest";
import { resetAuth } from "@/lib/server/auth";
import { setEmailSender } from "@/lib/server/email";
import { eq } from "drizzle-orm";
import { getDb } from "@/lib/server/db";
import { user } from "@/lib/server/db/schema";
import { authCall, Jar } from "./helpers";

/** Without an email provider (production today), sign-up doesn't wait for verification and reset by email is off. */
describe("without an email provider", () => {
  beforeAll(() => {
    process.env.EMAIL_DRIVER = "none";
    setEmailSender(null);
    resetAuth();
  });

  it("signs up straight into a session, with the address unverified", async () => {
    const jar = new Jar();
    const res = await authCall("/sign-up/email", { email: "noemail@example.com", password: "correct horse battery", name: "noemail", username: "noemail", country: "CA" }, jar);
    expect(res.status).toBe(200);
    const session = (await (await authCall("/get-session", undefined, jar)).json()) as { user: { emailVerified: boolean; username: string } };
    expect(session.user.username).toBe("noemail");
    expect(session.user.emailVerified).toBe(false);
  });

  it("signs in with a username or an email", async () => {
    expect((await authCall("/sign-in/username", { username: "NoEmail", password: "correct horse battery" }, new Jar())).status).toBe(200);
    expect((await authCall("/sign-in/email", { email: "noemail@example.com", password: "correct horse battery" }, new Jar())).status).toBe(200);
    expect((await authCall("/sign-in/username", { username: "noemail", password: "wrong password!!" }, new Jar())).status).toBe(401);
  });

  it("doesn't offer password reset by email", async () => {
    const res = await authCall("/request-password-reset", { email: "noemail@example.com", redirectTo: "/reset-password" });
    expect(res.ok).toBe(false);
  });

  it("deletes an account with just the password (Settings → Account), no email round trip", async () => {
    const jar = new Jar();
    expect((await authCall("/sign-up/email", { email: "leaving@example.com", password: "correct horse battery", name: "leaving", username: "leaving", country: "CA" }, jar)).status).toBe(200);
    expect((await authCall("/delete-user", { password: "wrong password!!" }, jar)).ok).toBe(false);
    const res = await authCall("/delete-user", { password: "correct horse battery" }, jar);
    expect(res.status).toBe(200);
    const db = await getDb();
    expect(await db.select().from(user).where(eq(user.email, "leaving@example.com"))).toHaveLength(0);
    expect((await authCall("/sign-in/email", { email: "leaving@example.com", password: "correct horse battery" }, new Jar())).ok).toBe(false);
  });
});
