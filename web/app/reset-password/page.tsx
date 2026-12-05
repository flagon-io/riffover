import type { Metadata } from "next";
import { Suspense } from "react";
import { ResetPasswordForm } from "@/components/account/AuthForms";
import { ResetPasswordSkeleton } from "@/components/account/AuthFormSkeletons";
import { CardPage } from "@/components/forms";

export const metadata: Metadata = { title: "Choose a new password", robots: { index: false } };

export default function ResetPassword() {
  return (
    <CardPage eyebrow="Riffover account" title="New password">
      <Suspense fallback={<ResetPasswordSkeleton />}>
        <ResetPasswordForm />
      </Suspense>
    </CardPage>
  );
}
