import { afterEach, describe, expect, it, vi } from "vitest";
import { resendSender } from "@/lib/server/email";
import { resetPasswordEmail, verificationEmail } from "@/lib/server/email-templates";

const url = "https://www.riffover.com/auth/verify-email?token=abc&callbackURL=%2Fsettings";

describe("emails", () => {
  afterEach(() => vi.unstubAllGlobals());

  it.each([
    ["verification", verificationEmail],
    ["password reset", resetPasswordEmail],
  ])("%s: the link is the first address in the text, and escaped in the HTML", (_name, make) => {
    const mail = make("a@example.com", url);
    expect(mail.text.match(/https?:\/\/\S+/)?.[0]).toBe(url);
    expect(mail.html).toContain(`href="${url.replace("&", "&amp;")}"`);
    expect(mail.html).not.toContain("token=abc&callbackURL");
    expect(mail.html).not.toContain("<img"); // nothing for a mail app to block
  });

  it("escapes a link that tries to break out of the page", () => {
    expect(verificationEmail("a@example.com", 'https://x.test/"><script>').html).not.toContain("<script>");
  });

  it("sends both parts to Resend", async () => {
    const fetched = vi.fn<typeof fetch>(async () => new Response("{}"));
    vi.stubGlobal("fetch", fetched);
    const mail = verificationEmail("a@example.com", url);
    await resendSender("key", "Riffover <no-reply@example.com>").send(mail);
    expect(JSON.parse(String(fetched.mock.calls[0]![1]!.body))).toEqual({ from: "Riffover <no-reply@example.com>", to: ["a@example.com"], subject: mail.subject, text: mail.text, html: mail.html });
  });
});
