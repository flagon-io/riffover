import { beforeAll, describe, expect, it } from "vitest";
import { resetAuth } from "@/lib/server/auth";
import { setEmailSender } from "@/lib/server/email";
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
});
