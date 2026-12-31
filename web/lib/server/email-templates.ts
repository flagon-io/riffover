import { lanes, laneColors, site } from "@/lib/site";
import type { Email } from "./email";

/*
 * The emails the site sends, as HTML that looks like Riffover and the same words in plain text. Mail apps are
 * not browsers: layout is tables, styles are inline, and there are no images or web fonts, so nothing is missing
 * when an app blocks them. Every address is written out as well as linked, for apps that strip buttons.
 */

type Message = {
  /** The line mail apps show next to the subject. */
  preview: string;
  heading: string;
  body: string;
  action: { label: string; url: string };
  /** What to do if the email wasn't expected. */
  ignore: string;
};

const FONT = "'Helvetica Neue',Helvetica,Arial,sans-serif";
const DISPLAY = "Impact,'Arial Narrow Bold','Arial Narrow',Arial,sans-serif";
const EXPIRES = "The link expires in an hour.";

const escapeHtml = (s: string) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

function html({ preview, heading, body, action, ignore }: Message) {
  const url = escapeHtml(action.url);
  const bars = laneColors.map((c) => `<td width="20%" height="4" bgcolor="${c}" style="height:4px;line-height:4px;font-size:0;">&nbsp;</td>`).join("");
  return `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<meta name="color-scheme" content="dark">
<meta name="supported-color-schemes" content="dark">
<title>${escapeHtml(heading)}</title>
</head>
<body bgcolor="#06040a" style="margin:0;padding:0;background-color:#06040a;">
<div style="display:none;max-height:0;overflow:hidden;color:#06040a;">${escapeHtml(preview)}</div>
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="#06040a" style="background-color:#06040a;">
<tr><td align="center" style="padding:40px 16px;">
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:520px;">
<tr><td style="padding:0 0 20px;font-family:${DISPLAY};font-size:30px;line-height:1;letter-spacing:1px;">
<a href="${site.url}" style="color:#ffffff;text-decoration:none;">RIFF<span style="color:#ffb22e;">OVER</span></a>
</td></tr>
<tr><td bgcolor="#15111d" style="background-color:#15111d;">
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"><tr>${bars}</tr></table>
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
<tr><td style="padding:36px 32px 0;"><h1 style="margin:0;font-family:${DISPLAY};font-size:36px;line-height:1.1;font-weight:400;text-transform:uppercase;color:#ffffff;">${escapeHtml(heading)}</h1></td></tr>
<tr><td style="padding:16px 32px 0;font-family:${FONT};font-size:16px;line-height:1.6;color:#d3cedb;">${escapeHtml(body)}</td></tr>
<tr><td style="padding:28px 32px 0;">
<table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr><td bgcolor="#ffb22e" style="background-color:#ffb22e;">
<a href="${url}" style="display:inline-block;padding:14px 28px;font-family:${FONT};font-size:15px;line-height:1.3;font-weight:700;letter-spacing:1px;text-transform:uppercase;color:#0b0710;text-decoration:none;">${escapeHtml(action.label)}</a>
</td></tr></table>
</td></tr>
<tr><td style="padding:24px 32px 0;font-family:${FONT};font-size:14px;line-height:1.6;color:#b6afc0;">${EXPIRES} ${escapeHtml(ignore)}</td></tr>
<tr><td style="padding:24px 32px 32px;font-family:${FONT};font-size:12px;line-height:1.6;color:#b6afc0;">Button not working? Open this address:<br><a href="${url}" style="color:${lanes.blue};word-break:break-all;">${url}</a></td></tr>
</table>
</td></tr>
<tr><td style="padding:20px 0 0;font-family:${FONT};font-size:12px;line-height:1.6;color:#968fa3;">
<a href="${site.url}" style="color:#968fa3;">Riffover</a> is a product of ${site.company.name}<br>Questions? <a href="mailto:${site.company.email}" style="color:#968fa3;">${site.company.email}</a>
</td></tr>
</table>
</td></tr>
</table>
</body>
</html>`;
}

function text({ heading, body, action, ignore }: Message) {
  return `${heading}\n\n${body}\n\n${action.label}:\n${action.url}\n\n${EXPIRES} ${ignore}\n\n--\nRiffover is a product of ${site.company.name}\nQuestions? ${site.company.email}`;
}

const email = (to: string, subject: string, message: Message): Email => ({ to, subject, text: text(message), html: html(message) });

/** Sent at sign-up, when signing in with an unconfirmed address, and to a new address when it changes. */
export const verificationEmail = (to: string, url: string) =>
  email(to, "Confirm your email for Riffover", {
    preview: "One click and your account is ready to play.",
    heading: "Confirm your email",
    body: "Confirm that this address is yours, and your Riffover account is ready to play.",
    action: { label: "Confirm email", url },
    ignore: "If you don't have a Riffover account, ignore this email.",
  });

export const resetPasswordEmail = (to: string, url: string) =>
  email(to, "Reset your Riffover password", {
    preview: "Choose a new password for your account.",
    heading: "Reset your password",
    body: "Someone asked to reset the password for your Riffover account. If that was you, choose a new one here.",
    action: { label: "Choose a new password", url },
    ignore: "If it wasn't you, ignore this email; your password stays the same.",
  });
