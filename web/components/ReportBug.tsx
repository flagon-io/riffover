"use client";

import * as Sentry from "@sentry/nextjs";
import { site } from "@/lib/site";

/**
 * "Report a bug": opens Sentry's feedback form (instrumentation-client.ts), so a report lands privately with the
 * page, browser and, when the visit hit an error, its masked replay. Reports are read there first and only become
 * public GitHub issues once checked. If Sentry didn't load (an ad blocker, a local build), it's a plain link to
 * GitHub's issues instead.
 */
export default function ReportBug({ className, label = "Report a bug" }: { className?: string; label?: string }) {
  return (
    <a
      href={`${site.repo}/issues`}
      rel="noopener"
      className={className}
      onClick={async (e) => {
        const feedback = Sentry.getFeedback();
        if (!feedback) return; // the link does the job
        e.preventDefault();
        const form = await feedback.createForm();
        form.appendToDom();
        form.open();
      }}
    >
      {label}
    </a>
  );
}
