import type { Metadata } from "next";
import { headers } from "next/headers";
import { Suspense } from "react";
import { SignUpForm } from "@/components/account/AuthForms";
import { SignedOutOnly } from "@/components/account/SignedOutOnly";
import { SignUpSkeleton } from "@/components/account/AuthFormSkeletons";
import { CardPage } from "@/components/forms";
import { countryOptions, isCountryCode } from "@/lib/account-rules";

export const metadata: Metadata = { title: "Create an account", robots: { index: false } };

export default function SignUp({ searchParams }: { searchParams: Promise<{ next?: string | string[] }> }) {
  return (
    <CardPage
      eyebrow="Riffover account"
      title="Create an account"
      intro={<p>You don&apos;t need an account to play. It&apos;s for sharing songs and charts on Discover.</p>}
    >
      <Suspense fallback={<SignUpSkeleton />}>
        <SignedOutOnly searchParams={searchParams}>
          <Form />
        </SignedOutOnly>
      </Suspense>
    </CardPage>
  );
}

/** Preselects the country Vercel reports for the request, when there is one. */
async function Form() {
  const country = (await headers()).get("x-vercel-ip-country")?.toUpperCase() ?? null;
  return <SignUpForm countries={countryOptions()} defaultCountry={isCountryCode(country) ? country : null} />;
}
