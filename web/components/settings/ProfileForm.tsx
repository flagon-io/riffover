"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { saveProfile } from "@/app/settings/actions";
import { Field, Input, inputClass, Notice, SubmitButton } from "@/components/forms";

const INSTRUMENT_LABELS: Record<string, string> = { guitar: "Guitar", bass: "Bass", rhythm: "Rhythm guitar", keys: "Keys", drums: "Drums" };

export type ProfileValues = { bio: string; mainInstrument: string; avatarUrl: string; profilePublic: boolean };

/** Settings → Public profile: what riffover.com/u/<you> shows. */
export default function ProfileForm({ initial, instruments, bioMax }: { initial: ProfileValues; instruments: readonly string[]; bioMax: number }) {
  const router = useRouter();
  const [pending, setPending] = useState(false);
  const [status, setStatus] = useState<{ ok: boolean; message: string } | null>(null);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [bio, setBio] = useState(initial.bio);
  const [isPublic, setIsPublic] = useState(initial.profilePublic);

  return (
    <form
      className="space-y-6"
      onSubmit={async (e) => {
        e.preventDefault();
        const data = new FormData(e.currentTarget);
        setPending(true);
        setStatus(null);
        try {
          const result = await saveProfile({
            bio,
            mainInstrument: String(data.get("mainInstrument") ?? ""),
            avatarUrl: String(data.get("avatarUrl") ?? ""),
            profilePublic: isPublic,
          });
          setStatus(result);
          setErrors(result.ok ? {} : (result.errors ?? {}));
          if (result.ok) router.refresh();
        } finally {
          setPending(false);
        }
      }}
    >
      {status && <Notice tone={status.ok ? "success" : "error"}>{status.message}</Notice>}

      <fieldset className="space-y-3">
        <legend className="block text-xs font-bold uppercase tracking-[0.14em] text-white/70">Who can see it</legend>
        <div className="grid gap-px border border-white/10 bg-white/10 sm:grid-cols-2">
          {[
            { value: true, title: "Public", text: "Anyone can see your bio, main instrument, follows and scores on your profile." },
            { value: false, title: "Private", text: "Your profile shows only your name. Your scores stay off leaderboards for everyone but you." },
          ].map((o) => (
            <label key={o.title} className={`flex cursor-pointer gap-3 p-4 transition-colors ${isPublic === o.value ? "bg-amber/10" : "bg-night hover:bg-white/5"}`}>
              <input type="radio" name="visibility" checked={isPublic === o.value} onChange={() => setIsPublic(o.value)} className="mt-1 size-4 shrink-0 accent-amber" />
              <span>
                <span className="block font-semibold text-white">{o.title}</span>
                <span className="mt-1 block text-sm leading-relaxed text-white/60">{o.text}</span>
              </span>
            </label>
          ))}
        </div>
      </fieldset>

      <Field label="Bio" htmlFor="bio" error={errors.bio} hint={`${bio.length} of ${bioMax} characters. One line about you and what you play.`}>
        <textarea
          id="bio"
          name="bio"
          rows={3}
          value={bio}
          maxLength={bioMax}
          onChange={(e) => setBio(e.target.value)}
          aria-invalid={!!errors.bio}
          className={`${inputClass} h-auto resize-y py-3 leading-relaxed`}
        />
      </Field>

      <Field label="Main instrument" htmlFor="mainInstrument" error={errors.mainInstrument} hint="Shown next to your name on your profile.">
        <select id="mainInstrument" name="mainInstrument" defaultValue={initial.mainInstrument} aria-invalid={!!errors.mainInstrument} className={inputClass}>
          <option value="">Not set</option>
          {instruments.map((i) => (
            <option key={i} value={i}>
              {INSTRUMENT_LABELS[i] ?? i}
            </option>
          ))}
        </select>
      </Field>

      <Field label="Picture address" htmlFor="avatarUrl" error={errors.avatarUrl} hint="An https:// link to a square image. Leave it empty to show your first letter.">
        <Input id="avatarUrl" name="avatarUrl" type="url" inputMode="url" defaultValue={initial.avatarUrl} placeholder="https://example.com/me.png" maxLength={500} spellCheck={false} aria-invalid={!!errors.avatarUrl} />
      </Field>

      <SubmitButton pending={pending}>Save profile</SubmitButton>
    </form>
  );
}
