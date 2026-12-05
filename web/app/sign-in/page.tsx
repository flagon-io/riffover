import type { Metadata } from "next";
import { Suspense } from "react";
import { SignInForm } from "@/components/account/AuthForms";
import { SignInSkeleton } from "@/components/account/AuthFormSkeletons";
import { CardPage } from "@/components/forms";

export const metadata: Metadata = { title: "Sign in", robots: { index: false } };

export default function SignIn() {
  return (
    <CardPage eyebrow="Riffover account" title="Sign in">
      <Suspense fallback={<SignInSkeleton />}>
        <SignInForm />
      </Suspense>
    </CardPage>
  );
}
