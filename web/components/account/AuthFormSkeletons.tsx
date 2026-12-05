import { Loading, SkeletonBlock, SkeletonButton, SkeletonField, SkeletonText } from "@/components/skeleton";
import { COUNTRY_HINT, PASSWORD_HINT, USERNAME_HINT } from "@/lib/account-rules";

/**
 * The account forms (AuthForms.tsx) before they're ready: they read the address, so they render in the
 * browser. Each skeleton has its form's fields, hints and links at their real sizes, so the card doesn't
 * grow when the form arrives. Keep them in step with the forms.
 */

function Links({ left, right }: { left: string; right: string }) {
  return (
    <div className="flex flex-col items-center gap-3 text-sm sm:flex-row sm:justify-between">
      <SkeletonText>{left}</SkeletonText>
      <SkeletonText>{right}</SkeletonText>
    </div>
  );
}

function Check({ children }: { children: string }) {
  return (
    <span className="flex gap-3 text-sm leading-relaxed">
      <SkeletonBlock className="mt-0.5 size-5 shrink-0" />
      <SkeletonText>{children}</SkeletonText>
    </span>
  );
}

export function SignInSkeleton() {
  return (
    <Loading className="space-y-6" label="Loading the sign-in form…">
      <SkeletonField label="Username or email" />
      <SkeletonField label="Password" />
      <SkeletonButton className="flex w-full">Sign in</SkeletonButton>
      <Links left="Forgot your password?" right="New here? Create an account" />
    </Loading>
  );
}

export function TwoFactorSkeleton() {
  return (
    <Loading className="space-y-6" label="Loading the code form…">
      <SkeletonField label="Code from your authenticator app" hint="The 6-digit code for Riffover." />
      <span className="flex items-center gap-3 text-sm">
        <SkeletonBlock className="size-5 shrink-0" />
        <SkeletonText>Trust this device for 30 days</SkeletonText>
      </span>
      <SkeletonButton className="flex w-full">Verify</SkeletonButton>
      <Links left="Use a backup code instead" right="Start over" />
    </Loading>
  );
}

export function ResetPasswordSkeleton() {
  return (
    <Loading className="space-y-6" label="Loading the password form…">
      <SkeletonField label="New password" hint={PASSWORD_HINT} />
      <SkeletonButton className="flex w-full">Set new password</SkeletonButton>
    </Loading>
  );
}

export function SignUpSkeleton() {
  return (
    <Loading className="space-y-6" label="Loading the sign-up form…">
      <SkeletonField label="Email" />
      <SkeletonField label="Password" hint={PASSWORD_HINT} />
      <SkeletonField label="Username" hint={USERNAME_HINT} />
      <SkeletonField label="Country or region" hint={COUNTRY_HINT} />
      <div className="space-y-2">
        <span className="block text-xs font-bold uppercase tracking-[0.14em]">
          <SkeletonText>Email preferences</SkeletonText>
        </span>
        <Check>Receive occasional product updates and announcements</Check>
      </div>
      <SkeletonButton className="flex w-full">Create account</SkeletonButton>
      <p className="text-xs leading-relaxed">
        <SkeletonText>
          By creating an account, you agree to the Terms of Service. For more information about our privacy practices, see the Privacy Statement.
        </SkeletonText>
      </p>
      <p className="text-center text-sm">
        <SkeletonText>Already have an account? Sign in</SkeletonText>
      </p>
    </Loading>
  );
}
