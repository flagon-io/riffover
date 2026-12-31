import { env } from "./env";

/** `text` is the whole message on its own, for mail apps that don't show HTML. */
export type Email = { to: string; subject: string; text: string; html: string };

/** Sends one email. Pick an implementation with EMAIL_DRIVER (see env.ts). */
export interface EmailSender {
  send(email: Email): Promise<void>;
}

/** Development: prints the message, links and codes included, to the server console. */
export const consoleSender: EmailSender = {
  async send({ to, subject, text }) {
    console.info(`\n[email] to: ${to}\n[email] subject: ${subject}\n${text}\n`);
  },
};

/** Resend's HTTP API (https://resend.com/docs/api-reference/emails/send-email). */
export function resendSender(apiKey: string, from: string): EmailSender {
  return {
    async send({ to, subject, text, html }) {
      const res = await fetch("https://api.resend.com/emails", {
        method: "POST",
        headers: { authorization: `Bearer ${apiKey}`, "content-type": "application/json" },
        body: JSON.stringify({ from, to: [to], subject, text, html }),
      });
      if (!res.ok) throw new Error(`Email provider answered ${res.status}: ${await res.text().catch(() => "")}`);
    },
  };
}

/** True when the site can send email. Without it, sign-up skips verification and reset by email is off. */
export function emailEnabled() {
  return env.email.driver() !== "none";
}

let override: EmailSender | null = null;

/** Tests swap the sender to capture messages. */
export function setEmailSender(sender: EmailSender | null) {
  override = sender;
}

export function getEmailSender(): EmailSender | null {
  if (override) return override;
  switch (env.email.driver()) {
    case "resend":
      return resendSender(env.email.resendApiKey(), env.email.from());
    case "console":
      return consoleSender;
    default:
      return null;
  }
}

export async function sendEmail(email: Email) {
  const sender = getEmailSender();
  if (!sender) return;
  await sender.send(email);
}
