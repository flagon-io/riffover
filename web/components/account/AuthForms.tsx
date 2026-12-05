"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { type FormEvent, useEffect, useState } from "react";
import { COUNTRY_HINT, isCountryCode, PASSWORD_HINT, PASSWORD_MAX, passwordChecks, passwordOk, USERNAME_HINT, USERNAME_MAX, usernameProblem } from "@/lib/account-rules";
import { authClient, authError, safeNext } from "@/lib/auth-client";
import { Field, Input, inputClass, Notice, SubmitButton } from "../forms";
import ChallengeSlot from "./ChallengeSlot";

const linkClass = "font-bold text-amber underline-offset-4 hover:underline";

type Availability = { name: string; state: "checking" | "available" | "taken" | "error" };

function Check({ ok, children }: { ok: boolean; children: React.ReactNode }) {
  return <span className={ok ? "text-lane-green" : "text-white/50"}>{ok ? "✓ " : ""}{children}</span>;
}

export function SignUpForm({ countries, defaultCountry }: { countries: { code: string; name: string }[]; defaultCountry: string | null }) {
  const [pending, setPending] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [general, setGeneral] = useState<string | null>(null);
  const [sentTo, setSentTo] = useState<string | null>(null);
  const [password, setPassword] = useState("");
  const [username, setUsername] = useState("");
  const [availability, setAvailability] = useState<Availability | null>(null);
  const next = safeNext(useSearchParams().get("next"));

  const usernameIssue = username ? usernameProblem(username) : null;
  const checks = passwordChecks(password);

  // Ask whether the username is free once typing pauses.
  useEffect(() => {
    if (!username || usernameProblem(username)) return;
    let live = true;
    const t = setTimeout(async () => {
      setAvailability({ name: username, state: "checking" });
      const { data, error } = await authClient.isUsernameAvailable({ username });
      if (!live) return;
      setAvailability({ name: username, state: error ? "error" : data?.available ? "available" : "taken" });
    }, 400);
    return () => {
      live = false;
      clearTimeout(t);
    };
  }, [username]);
  const shown = availability?.name === username ? availability.state : null;

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    const email = String(form.get("email") ?? "").trim();
    const country = String(form.get("country") ?? "");
    const marketingOptIn = form.get("marketingOptIn") === "on";
    const found: Record<string, string> = {};
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) found.email = "Enter a valid email address.";
    if (!passwordOk(password)) found.password = PASSWORD_HINT;
    const uProblem = usernameProblem(username);
    if (uProblem) found.username = uProblem;
    else if (shown === "taken") found.username = `Username ${username} is not available.`;
    if (!isCountryCode(country)) found.country = "Pick your country or region.";
    setErrors(found);
    setGeneral(null);
    if (Object.keys(found).length) return;

    setPending(true);
    const { data, error } = await authClient.signUp.email({ email, password, username, name: username, country, marketingOptIn, callbackURL: next });
    setPending(false);
    if (error) {
      const code = error.code ?? "";
      if (/USERNAME/.test(code)) return setErrors({ username: code === "USERNAME_IS_ALREADY_TAKEN" ? `Username ${username} is not available.` : authError(error) });
      if (/PASSWORD/.test(code)) return setErrors({ password: authError(error) });
      if (/COUNTRY/.test(code)) return setErrors({ country: authError(error) });
      if (/EMAIL|USER_ALREADY_EXISTS/.test(code)) return setErrors({ email: code.startsWith("USER_ALREADY_EXISTS") ? "That email is already in use. Sign in instead?" : authError(error) });
      return setGeneral(authError(error));
    }
    // With email verification on there's no session yet: the link in the email signs you in.
    if (data && "token" in data && data.token) window.location.assign(next);
    else setSentTo(email);
  }

  if (sentTo)
    return (
      <Notice tone="success">
        Almost there. We sent a link to <strong>{sentTo}</strong>. Open it to confirm your email and sign in.
      </Notice>
    );

  return (
    <form onSubmit={onSubmit} className="space-y-6" noValidate>
      {general && <Notice tone="error">{general}</Notice>}
      <Field label="Email" htmlFor="email" error={errors.email}>
        <Input id="email" name="email" type="email" autoComplete="email" required maxLength={254} aria-invalid={!!errors.email} />
      </Field>
      <Field
        label="Password"
        htmlFor="password"
        error={errors.password}
        hint={
          <>
            {PASSWORD_HINT}
            {password && (
              <span className="mt-1 flex flex-wrap gap-x-3 text-xs" aria-live="polite">
                <Check ok={checks.long}>15+ characters</Check>
                <span className="text-white/35">or</span>
                <Check ok={checks.min}>8+ characters</Check>
                <Check ok={checks.number}>a number</Check>
                <Check ok={checks.lowercase}>a lowercase letter</Check>
              </span>
            )}
          </>
        }
      >
        <Input
          id="password"
          name="password"
          type="password"
          autoComplete="new-password"
          required
          maxLength={PASSWORD_MAX}
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          aria-invalid={!!errors.password}
        />
      </Field>
      <Field
        label="Username"
        htmlFor="username"
        error={errors.username ?? usernameIssue ?? (shown === "taken" ? `Username ${username} is not available.` : undefined)}
        hint={
          <>
            {USERNAME_HINT}
            {shown && (
              <span className={`mt-1 block text-xs ${shown === "available" ? "text-lane-green" : "text-white/50"}`} aria-live="polite">
                {shown === "checking" ? "Checking…" : shown === "available" ? `${username} is available.` : shown === "error" ? "Couldn't check right now." : ""}
              </span>
            )}
          </>
        }
      >
        <Input
          id="username"
          name="username"
          autoComplete="username"
          required
          maxLength={USERNAME_MAX}
          autoCapitalize="none"
          spellCheck={false}
          value={username}
          onChange={(e) => setUsername(e.target.value.trim())}
          aria-invalid={!!(errors.username || usernameIssue || shown === "taken")}
        />
      </Field>
      <Field label="Your Country/Region" htmlFor="country" hint={COUNTRY_HINT} error={errors.country}>
        <select id="country" name="country" required defaultValue={defaultCountry ?? ""} className={`${inputClass} appearance-none`} aria-invalid={!!errors.country}>
          <option value="" disabled>
            Select your country or region
          </option>
          {countries.map((c) => (
            <option key={c.code} value={c.code}>
              {c.name}
            </option>
          ))}
        </select>
      </Field>
      <fieldset className="space-y-2">
        <legend className="text-xs font-bold uppercase tracking-[0.14em] text-white/70">Email preferences</legend>
        <label className="flex gap-3 text-sm leading-relaxed text-white/80">
          <input type="checkbox" name="marketingOptIn" className="mt-0.5 size-5 shrink-0 accent-amber" />
          Receive occasional product updates and announcements
        </label>
      </fieldset>
      <ChallengeSlot />
      <SubmitButton pending={pending} className="w-full">
        Create account
      </SubmitButton>
      <p className="text-xs leading-relaxed text-white/50">
        By creating an account, you agree to the{" "}
        <Link href="/terms" className="underline underline-offset-2 hover:text-white">
          Terms of Service
        </Link>
        . For more information about our privacy practices, see the{" "}
        <Link href="/privacy" className="underline underline-offset-2 hover:text-white">
          Privacy Statement
        </Link>
        .
      </p>
      <p className="text-center text-sm text-white/60">
        Already have an account?{" "}
        <Link href={`/sign-in${next !== "/account" ? `?next=${encodeURIComponent(next)}` : ""}`} className={linkClass}>
          Sign in
        </Link>
      </p>
    </form>
  );
}

export function SignInForm() {
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const params = useSearchParams();
  const next = safeNext(params.get("next"));
  const verified = params.get("verified") === "1";

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    const id = String(form.get("identifier")).trim();
    const password = String(form.get("password"));
    setPending(true);
    setError(null);
    const { data, error } = id.includes("@")
      ? await authClient.signIn.email({ email: id, password, callbackURL: next })
      : await authClient.signIn.username({ username: id, password, callbackURL: next });
    if (error) {
      setPending(false);
      if (error.code === "EMAIL_NOT_VERIFIED") return setError("Confirm your email first. We've sent you a new link.");
      return setError(error.status === 401 ? "That username or email and password don't match." : authError(error));
    }
    // With two-factor auth on, the client plugin moves to the code page instead.
    if (data && "twoFactorRedirect" in data && data.twoFactorRedirect) return;
    window.location.assign(next);
  }

  return (
    <form onSubmit={onSubmit} className="space-y-6">
      {verified && <Notice tone="success">Your email is confirmed. Sign in to carry on.</Notice>}
      {error && <Notice tone="error">{error}</Notice>}
      <Field label="Username or email" htmlFor="identifier">
        <Input id="identifier" name="identifier" autoComplete="username" required autoCapitalize="none" spellCheck={false} maxLength={254} />
      </Field>
      <Field label="Password" htmlFor="password">
        <Input id="password" name="password" type="password" autoComplete="current-password" required maxLength={128} />
      </Field>
      <SubmitButton pending={pending} className="w-full">
        Sign in
      </SubmitButton>
      <div className="flex flex-col items-center gap-3 text-sm text-white/60 sm:flex-row sm:justify-between">
        <Link href="/forgot-password" className="hover:text-white">
          Forgot your password?
        </Link>
        <span>
          New here?{" "}
          <Link href={`/sign-up${next !== "/account" ? `?next=${encodeURIComponent(next)}` : ""}`} className={linkClass}>
            Create an account
          </Link>
        </span>
      </div>
    </form>
  );
}

export function TwoFactorForm() {
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [backup, setBackup] = useState(false);
  const next = safeNext(useSearchParams().get("next"));

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    const code = String(form.get("code")).replace(/\s+/g, "");
    const trustDevice = form.get("trust") === "on";
    setPending(true);
    setError(null);
    const { error } = backup ? await authClient.twoFactor.verifyBackupCode({ code, trustDevice }) : await authClient.twoFactor.verifyTotp({ code, trustDevice });
    if (error) {
      setPending(false);
      if (error.status === 401 && /session|expired/i.test(error.message ?? "")) return setError("This sign-in has timed out. Sign in again.");
      return setError(backup ? "That backup code didn't work. Each one works once." : "That code didn't work. Check your authenticator app's clock and try the newest code.");
    }
    window.location.assign(next);
  }

  return (
    <form onSubmit={onSubmit} className="space-y-6">
      {error && <Notice tone="error">{error}</Notice>}
      <Field
        label={backup ? "Backup code" : "Code from your authenticator app"}
        htmlFor="code"
        hint={backup ? "One of the codes you saved when you turned on two-factor auth." : "The 6-digit code for Riffover."}
      >
        <Input
          key={backup ? "backup" : "totp"}
          id="code"
          name="code"
          required
          autoFocus
          autoComplete="one-time-code"
          inputMode={backup ? "text" : "numeric"}
          pattern={backup ? undefined : "[0-9 ]{6,7}"}
          maxLength={backup ? 32 : 7}
          className="font-mono tracking-[0.3em]"
          autoCapitalize="none"
          spellCheck={false}
        />
      </Field>
      <label className="flex items-center gap-3 text-sm text-white/70">
        <input type="checkbox" name="trust" className="size-5 accent-amber" />
        Trust this device for 30 days
      </label>
      <SubmitButton pending={pending} className="w-full">
        Verify
      </SubmitButton>
      <div className="flex flex-col items-center gap-3 text-sm text-white/60 sm:flex-row sm:justify-between">
        <button type="button" onClick={() => setBackup(!backup)} className="hover:text-white">
          {backup ? "Use your authenticator app" : "Use a backup code instead"}
        </button>
        <Link href="/sign-in" className="hover:text-white">
          Start over
        </Link>
      </div>
    </form>
  );
}

export function ForgotPasswordForm({ available }: { available: boolean }) {
  const [pending, setPending] = useState(false);
  const [sent, setSent] = useState(false);
  const [error, setError] = useState<string | null>(null);

  if (!available)
    return (
      <Notice>
        Resetting a password by email isn&apos;t available yet. If you&apos;re signed in, you can change your password in your{" "}
        <Link href="/account" className={linkClass}>
          account settings
        </Link>
        .
      </Notice>
    );

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const email = String(new FormData(e.currentTarget).get("email")).trim();
    setPending(true);
    setError(null);
    const { error } = await authClient.requestPasswordReset({ email, redirectTo: "/reset-password" });
    setPending(false);
    if (error) return setError(authError(error));
    setSent(true);
  }

  if (sent) return <Notice tone="success">If there&apos;s an account with that email, a reset link is on its way. It works for an hour.</Notice>;

  return (
    <form onSubmit={onSubmit} className="space-y-6">
      {error && <Notice tone="error">{error}</Notice>}
      <Field label="Email" htmlFor="email">
        <Input id="email" name="email" type="email" autoComplete="email" required maxLength={254} />
      </Field>
      <SubmitButton pending={pending} className="w-full">
        Send reset link
      </SubmitButton>
    </form>
  );
}

export function ResetPasswordForm() {
  const params = useSearchParams();
  const token = params.get("token");
  const badToken = params.get("error") === "INVALID_TOKEN" || !token;
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState(false);

  if (badToken)
    return (
      <Notice tone="error">
        This reset link is invalid or has expired.{" "}
        <Link href="/forgot-password" className={linkClass}>
          Ask for a new one
        </Link>
        .
      </Notice>
    );

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const newPassword = String(new FormData(e.currentTarget).get("password"));
    if (!passwordOk(newPassword)) return setError(PASSWORD_HINT);
    setPending(true);
    setError(null);
    const { error } = await authClient.resetPassword({ newPassword, token: token! });
    setPending(false);
    if (error) return setError(authError(error));
    setDone(true);
  }

  if (done)
    return (
      <Notice tone="success">
        Your password is changed, and you&apos;ve been signed out everywhere.{" "}
        <Link href="/sign-in" className={linkClass}>
          Sign in
        </Link>
      </Notice>
    );

  return (
    <form onSubmit={onSubmit} className="space-y-6">
      {error && <Notice tone="error">{error}</Notice>}
      <Field label="New password" htmlFor="password" hint={PASSWORD_HINT}>
        <Input id="password" name="password" type="password" autoComplete="new-password" required maxLength={PASSWORD_MAX} />
      </Field>
      <SubmitButton pending={pending} className="w-full">
        Set new password
      </SubmitButton>
    </form>
  );
}
