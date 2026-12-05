import type { Metadata } from "next";
import { ForgotPasswordForm } from "@/components/account/AuthForms";
import { CardPage } from "@/components/forms";
import { emailEnabled } from "@/lib/server/email";

export const metadata: Metadata = { title: "Forgot your password?", robots: { index: false } };

export default function ForgotPassword() {
  return (
    <CardPage eyebrow="Riffover account" title="Reset your password">
      <ForgotPasswordForm available={emailEnabled()} />
    </CardPage>
  );
}
