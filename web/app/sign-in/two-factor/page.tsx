import type { Metadata } from "next";
import { Suspense } from "react";
import { TwoFactorForm } from "@/components/account/AuthForms";
import { TwoFactorSkeleton } from "@/components/account/AuthFormSkeletons";
import { CardPage } from "@/components/forms";

export const metadata: Metadata = { title: "Two-factor check", robots: { index: false } };

export default function TwoFactor() {
  return (
    <CardPage eyebrow="Sign in" title="One more step" intro={<p>Your account has two-factor authentication turned on.</p>}>
      <Suspense fallback={<TwoFactorSkeleton />}>
        <TwoFactorForm />
      </Suspense>
    </CardPage>
  );
}
