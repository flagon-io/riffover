"use client";

import QRCode from "qrcode";
import { useRouter } from "next/navigation";
import { type FormEvent, type ReactNode, useEffect, useState } from "react";
import { PASSWORD_HINT, PASSWORD_MAX, passwordOk, USERNAME_HINT, USERNAME_MAX, usernameProblem } from "@/lib/account-rules";
import { authClient, authError } from "@/lib/auth-client";
import { saveUsername } from "@/app/settings/actions";
import { SettingsSection as Section, Tag } from "@/components/settings/Section";
import { SkeletonBlock } from "@/components/skeleton";
import { Field, Input, Notice, SubmitButton } from "../forms";

/*
 * The forms on /settings/account and /settings/security. Each is its own export so a page can place it; they
 * talk to Better Auth from the browser, except the username, which goes through a server action so the old
 * name keeps redirecting to the new one.
 */

export type AccountUser = {
  email: string;
  emailVerified: boolean;
  username: string;
  displayUsername: string;
  twoFactorEnabled: boolean;
  role: "user" | "admin";
  marketingOptIn: boolean;
};

type Status = { tone: "error" | "success"; text: ReactNode } | null;

/** Wraps a form with pending state and a status line. */
function useAction() {
  const [pending, setPending] = useState(false);
  const [status, setStatus] = useState<Status>(null);
  async function run(fn: () => Promise<Status>) {
    setPending(true);
    setStatus(null);
    try {
      setStatus(await fn());
    } finally {
      setPending(false);
    }
  }
  return { pending, status, setStatus, run };
}

function StatusLine({ status }: { status: Status }) {
  return status ? <Notice tone={status.tone}>{status.text}</Notice> : null;
}

export function Username({ displayUsername }: { displayUsername: string }) {
  const router = useRouter();
  const { pending, status, run } = useAction();
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const username = String(new FormData(e.currentTarget).get("username")).trim();
    const problem = usernameProblem(username);
    if (problem) return run(async () => ({ tone: "error", text: problem }));
    run(async () => {
      const result = await saveUsername(username);
      if (!result.ok) return { tone: "error", text: result.message };
      router.refresh();
      return { tone: "success", text: result.message };
    });
  };
  return (
    <Section title="Username">
      <form onSubmit={onSubmit} className="space-y-5">
        <StatusLine status={status} />
        <Field label="Username" htmlFor="username" hint={`Shown on everything you share, and your profile address. ${USERNAME_HINT} After a change, your old address points to the new one for 90 days, and nobody else can take the old name meanwhile.`}>
          <Input id="username" name="username" defaultValue={displayUsername} required maxLength={USERNAME_MAX} autoCapitalize="none" spellCheck={false} />
        </Field>
        <SubmitButton pending={pending} variant="ghost">
          Save username
        </SubmitButton>
      </form>
    </Section>
  );
}

export function Email({ user, emailEnabled }: { user: Pick<AccountUser, "email" | "emailVerified">; emailEnabled: boolean }) {
  const router = useRouter();
  const { pending, status, run } = useAction();
  const resend = useAction();
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const newEmail = String(new FormData(e.currentTarget).get("email")).trim();
    if (newEmail.toLowerCase() === user.email.toLowerCase()) return;
    run(async () => {
      const { error } = await authClient.changeEmail({ newEmail, callbackURL: "/settings/account" });
      if (error) return { tone: "error", text: authError(error) };
      if (user.emailVerified && emailEnabled) return { tone: "success", text: `We sent a link to ${newEmail}. Your email changes once you open it.` };
      router.refresh();
      return { tone: "success", text: "Email changed." };
    });
  };
  return (
    <Section title="Email">
      <p className="text-sm text-white/70">
        {user.email}{" "}
        <span className="ml-2">
          <Tag tone={user.emailVerified ? "green" : "muted"}>{user.emailVerified ? "Confirmed" : "Not confirmed"}</Tag>
        </span>
      </p>
      {!user.emailVerified && emailEnabled && (
        <div className="space-y-3">
          <StatusLine status={resend.status} />
          <button
            type="button"
            disabled={resend.pending}
            onClick={() =>
              resend.run(async () => {
                const { error } = await authClient.sendVerificationEmail({ email: user.email, callbackURL: "/settings/account" });
                return error ? { tone: "error", text: authError(error) } : { tone: "success", text: "Sent. Check your inbox." };
              })
            }
            className="text-sm font-bold text-amber underline-offset-4 hover:underline disabled:opacity-50"
          >
            Send the confirmation link again
          </button>
        </div>
      )}
      <form onSubmit={onSubmit} className="space-y-5">
        <StatusLine status={status} />
        <Field label="New email" htmlFor="email">
          <Input id="email" name="email" type="email" autoComplete="email" required maxLength={254} />
        </Field>
        <SubmitButton pending={pending} variant="ghost">
          Change email
        </SubmitButton>
      </form>
    </Section>
  );
}

export function Password() {
  const { pending, status, run } = useAction();
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const form = e.currentTarget;
    const data = new FormData(form);
    if (!passwordOk(String(data.get("new")))) return run(async () => ({ tone: "error", text: PASSWORD_HINT }));
    run(async () => {
      const { error } = await authClient.changePassword({
        currentPassword: String(data.get("current")),
        newPassword: String(data.get("new")),
        revokeOtherSessions: true,
      });
      if (error) return { tone: "error", text: error.status === 400 || error.status === 401 ? "Your current password isn't right." : authError(error) };
      form.reset();
      return { tone: "success", text: "Password changed. You've been signed out on your other devices." };
    });
  };
  return (
    <Section title="Password">
      <form onSubmit={onSubmit} className="space-y-5">
        <StatusLine status={status} />
        <Field label="Current password" htmlFor="current">
          <Input id="current" name="current" type="password" autoComplete="current-password" required maxLength={128} />
        </Field>
        <Field label="New password" htmlFor="new" hint={PASSWORD_HINT}>
          <Input id="new" name="new" type="password" autoComplete="new-password" required maxLength={PASSWORD_MAX} />
        </Field>
        <SubmitButton pending={pending} variant="ghost">
          Change password
        </SubmitButton>
      </form>
    </Section>
  );
}

export function EmailPreferences({ optedIn }: { optedIn: boolean }) {
  const router = useRouter();
  const { pending, status, run } = useAction();
  return (
    <Section title="Email preferences">
      <StatusLine status={status} />
      <label className="flex gap-3 text-sm leading-relaxed text-white/80">
        <input
          type="checkbox"
          defaultChecked={optedIn}
          disabled={pending}
          className="mt-0.5 size-5 shrink-0 accent-amber"
          onChange={(e) => {
            const marketingOptIn = e.target.checked;
            run(async () => {
              const { error } = await authClient.updateUser({ marketingOptIn });
              if (error) return { tone: "error", text: authError(error) };
              router.refresh();
              return { tone: "success", text: marketingOptIn ? "You'll get occasional product updates." : "You won't get product updates." };
            });
          }}
        />
        Receive occasional product updates and announcements
      </label>
    </Section>
  );
}

function BackupCodes({ codes, onDone }: { codes: string[]; onDone: () => void }) {
  return (
    <div className="space-y-4">
      <Notice tone="success">
        Save these backup codes somewhere safe, like a password manager. Each one signs you in once if you lose your authenticator app. You won&apos;t see them again.
      </Notice>
      <ul className="grid grid-cols-2 gap-2 cut border border-white/10 bg-black/40 p-4 font-mono text-sm sm:grid-cols-3">
        {codes.map((c) => (
          <li key={c}>{c}</li>
        ))}
      </ul>
      <div className="flex flex-wrap gap-3">
        <button type="button" onClick={() => navigator.clipboard?.writeText(codes.join("\n"))} className="text-sm font-bold text-amber underline-offset-4 hover:underline">
          Copy codes
        </button>
      </div>
      <SubmitButton type="button" onClick={onDone}>
        I&apos;ve saved them
      </SubmitButton>
    </div>
  );
}

export function TwoFactor({ enabled, isAdmin }: { enabled: boolean; isAdmin: boolean }) {
  const router = useRouter();
  const { pending, status, run } = useAction();
  const [setup, setSetup] = useState<{ uri: string; codes: string[] } | null>(null);
  const [qr, setQr] = useState<string | null>(null);
  const [codes, setCodes] = useState<string[] | null>(null);

  useEffect(() => {
    if (!setup) return;
    let live = true;
    QRCode.toDataURL(setup.uri, { margin: 1, width: 220, color: { dark: "#06040a", light: "#ffffff" } }).then((url) => live && setQr(url));
    return () => {
      live = false;
    };
  }, [setup]);

  const secret = setup ? new URL(setup.uri).searchParams.get("secret") : null;
  const finish = () => {
    setCodes(null);
    setSetup(null);
    setQr(null);
    router.refresh();
  };

  if (codes)
    return (
      <Section title="Two-factor authentication" id="two-factor">
        <BackupCodes codes={codes} onDone={finish} />
      </Section>
    );

  if (setup)
    return (
      <Section title="Two-factor authentication" id="two-factor">
        <ol className="list-decimal space-y-2 pl-5 text-sm leading-relaxed text-white/75">
          <li>Open an authenticator app on your phone and add an account by scanning this code.</li>
          <li>Type the 6-digit code it shows below.</li>
        </ol>
        <div className="flex flex-col items-start gap-4 sm:flex-row sm:items-center">
          {/* eslint-disable-next-line @next/next/no-img-element -- a data: URL made in the browser */}
          {qr ? <img src={qr} alt="QR code for your authenticator app" width={220} height={220} className="cut bg-white" /> : <SkeletonBlock className="size-[220px] shrink-0" />}
          <div className="min-w-0 text-sm text-white/60">
            <p>Can&apos;t scan? Enter this key instead:</p>
            <p className="mt-2 break-all font-mono text-white">{secret}</p>
          </div>
        </div>
        <form
          onSubmit={(e) => {
            e.preventDefault();
            const code = String(new FormData(e.currentTarget).get("code")).replace(/\s+/g, "");
            run(async () => {
              const { error } = await authClient.twoFactor.verifyTotp({ code });
              if (error) return { tone: "error", text: "That code didn't work. Try the newest one." };
              setCodes(setup.codes);
              return null;
            });
          }}
          className="space-y-5"
        >
          <StatusLine status={status} />
          <Field label="Code" htmlFor="totp">
            <Input id="totp" name="code" inputMode="numeric" autoComplete="one-time-code" required pattern="[0-9 ]{6,7}" maxLength={7} className="font-mono tracking-[0.3em]" />
          </Field>
          <div className="flex flex-wrap gap-3">
            <SubmitButton pending={pending}>Turn on</SubmitButton>
            <SubmitButton type="button" variant="ghost" onClick={() => setSetup(null)}>
              Cancel
            </SubmitButton>
          </div>
        </form>
      </Section>
    );

  const withPassword = (action: (password: string) => Promise<Status>) => (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const password = String(new FormData(e.currentTarget).get("password"));
    run(() => action(password));
  };

  return (
    <Section title="Two-factor authentication" id="two-factor">
      <p className="text-sm leading-relaxed text-white/70">
        {enabled
          ? "On. Signing in asks for a code from your authenticator app."
          : "Off. Turn it on to ask for a code from an authenticator app whenever you sign in."}
        {isAdmin && !enabled && " Admin tools need it on."}
      </p>
      {enabled ? (
        <TwoFactorManage
          pending={pending}
          status={status}
          onCodes={withPassword(async (password) => {
            const { data, error } = await authClient.twoFactor.generateBackupCodes({ password });
            if (error) return { tone: "error", text: authError(error) };
            setCodes(data.backupCodes);
            return null;
          })}
          onDisable={withPassword(async (password) => {
            const { error } = await authClient.twoFactor.disable({ password });
            if (error) return { tone: "error", text: authError(error) };
            router.refresh();
            return { tone: "success", text: "Two-factor authentication is off." };
          })}
        />
      ) : (
        <form
          onSubmit={withPassword(async (password) => {
            const { data, error } = await authClient.twoFactor.enable({ password });
            if (error) return { tone: "error", text: error.status === 400 || error.status === 401 ? "That password isn't right." : authError(error) };
            if (data.method !== "totp") return { tone: "error", text: "Authenticator apps aren't available right now." };
            setSetup({ uri: data.totpURI, codes: data.backupCodes });
            return null;
          })}
          className="space-y-5"
        >
          <StatusLine status={status} />
          <Field label="Your password" htmlFor="tfa-password">
            <Input id="tfa-password" name="password" type="password" autoComplete="current-password" required maxLength={128} />
          </Field>
          <SubmitButton pending={pending}>Set up two-factor</SubmitButton>
        </form>
      )}
    </Section>
  );
}

function TwoFactorManage({
  pending,
  status,
  onCodes,
  onDisable,
}: {
  pending: boolean;
  status: Status;
  onCodes: (e: FormEvent<HTMLFormElement>) => void;
  onDisable: (e: FormEvent<HTMLFormElement>) => void;
}) {
  const [mode, setMode] = useState<"codes" | "disable" | null>(null);
  if (!mode)
    return (
      <div className="flex flex-wrap gap-3">
        <StatusLine status={status} />
        <SubmitButton type="button" variant="ghost" onClick={() => setMode("codes")}>
          New backup codes
        </SubmitButton>
        <SubmitButton type="button" variant="danger" onClick={() => setMode("disable")}>
          Turn off
        </SubmitButton>
      </div>
    );
  return (
    <form onSubmit={mode === "codes" ? onCodes : onDisable} className="space-y-5">
      <StatusLine status={status} />
      <p className="text-sm text-white/60">
        {mode === "codes" ? "New codes replace your old ones, which stop working." : "Turning it off makes your account easier to break into."}
      </p>
      <Field label="Your password" htmlFor="tfa-password">
        <Input id="tfa-password" name="password" type="password" autoComplete="current-password" required maxLength={128} />
      </Field>
      <div className="flex flex-wrap gap-3">
        <SubmitButton pending={pending} variant={mode === "codes" ? "gold" : "danger"}>
          {mode === "codes" ? "Make new codes" : "Turn off two-factor"}
        </SubmitButton>
        <SubmitButton type="button" variant="ghost" onClick={() => setMode(null)}>
          Cancel
        </SubmitButton>
      </div>
    </form>
  );
}

export function SignOut() {
  const router = useRouter();
  const [pending, setPending] = useState(false);
  return (
    <Section title="Sign out">
      <SubmitButton
        type="button"
        variant="ghost"
        pending={pending}
        onClick={async () => {
          setPending(true);
          await authClient.signOut();
          router.push("/");
          router.refresh();
        }}
      >
        Sign out
      </SubmitButton>
    </Section>
  );
}

/** Deletes the account for good, after the password (and the word DELETE) confirm it. */
export function DeleteAccount({ username }: { username: string }) {
  const router = useRouter();
  const { pending, status, run } = useAction();
  const [open, setOpen] = useState(false);
  return (
    <Section title="Delete account" tone="danger">
      <p className="max-w-2xl text-sm leading-relaxed text-white/70">
        Deletes your account, profile, follows, uploaded scores and their replays, and signs out every browser and game install. Songs and charts you shared that are
        already on Discover stay up under the license you chose. This can&apos;t be undone.
      </p>
      {!open ? (
        <SubmitButton type="button" variant="danger" onClick={() => setOpen(true)}>
          Delete my account
        </SubmitButton>
      ) : (
        <form
          onSubmit={(e) => {
            e.preventDefault();
            const data = new FormData(e.currentTarget);
            if (String(data.get("confirm")).trim() !== "DELETE") return run(async () => ({ tone: "error", text: "Type DELETE to confirm." }));
            run(async () => {
              const { error } = await authClient.deleteUser({ password: String(data.get("password")) });
              if (error) return { tone: "error", text: error.status === 400 || error.status === 401 ? "That password isn't right." : authError(error) };
              router.push("/");
              router.refresh();
              return null;
            });
          }}
          className="space-y-5"
        >
          <StatusLine status={status} />
          <Field label="Your password" htmlFor="delete-password">
            <Input id="delete-password" name="password" type="password" autoComplete="current-password" required maxLength={128} />
          </Field>
          <Field label={`Type DELETE to delete ${username}`} htmlFor="delete-confirm">
            <Input id="delete-confirm" name="confirm" required autoComplete="off" autoCapitalize="characters" spellCheck={false} />
          </Field>
          <div className="flex flex-wrap gap-3">
            <SubmitButton pending={pending} variant="danger">
              Delete my account for good
            </SubmitButton>
            <SubmitButton type="button" variant="ghost" onClick={() => setOpen(false)}>
              Cancel
            </SubmitButton>
          </div>
        </form>
      )}
    </Section>
  );
}
