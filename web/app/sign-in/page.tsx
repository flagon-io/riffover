import type { Metadata } from "next";
import { Suspense } from "react";
import { SignInForm } from "@/components/account/AuthForms";
import { SignedOutOnly } from "@/components/account/SignedOutOnly";
import { SignInSkeleton } from "@/components/account/AuthFormSkeletons";
import { CardPage } from "@/components/forms";

export const metadata: Metadata = { title: "Sign in", robots: { index: false } };

export default function SignIn({ searchParams }: { searchParams: Promise<{ next?: string | string[] }> }) {
  return (
    <CardPage eyebrow="Riffover account" title="Sign in">
      <Suspense fallback={<SignInSkeleton />}>
        <SignedOutOnly searchParams={searchParams}>
          <SignInForm />
        </SignedOutOnly>
      </Suspense>
    </CardPage>
  );
}
