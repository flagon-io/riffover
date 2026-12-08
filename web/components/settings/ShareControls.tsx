"use client";

import { useRouter } from "next/navigation";
import { useId, useState, useTransition } from "react";
import { type ActionResult, newShareCode, saveShare } from "@/app/settings/actions";
import CopyButton from "@/components/explore/CopyButton";
import { Field, inputClass, SubmitButton } from "@/components/forms";
import { rowButtonClass } from "./Section";

/*
 * Settings → Sharing. The code and link with copy buttons, and "Get a new code", which asks once more first;
 * then the name friends see and the followers switch. Rows keep their height in every state (h-9 buttons, a
 * status line with room reserved), so nothing below them moves.
 */

/** The code, large, and the link, each with a copy button. */
export function ShareCode({ displayCode, url }: { displayCode: string; url: string }) {
  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center gap-4">
        <p className="font-display text-5xl leading-none tracking-wide text-white sm:text-6xl">
          {displayCode}
        </p>
        <CopyButton text={displayCode} label="Copy code" announce="Code copied to the clipboard" />
      </div>
      <div className="space-y-2">
        <p className="text-xs font-bold tracking-[0.14em] text-white/70 uppercase">Link</p>
        <div className="flex flex-wrap items-center gap-3">
          <code className="min-w-0 font-mono text-sm break-all text-white/80">{url}</code>
          <CopyButton text={url} label="Copy link" announce="Link copied to the clipboard" />
        </div>
      </div>
    </div>
  );
}

/** "Get a new code", then a confirm that says the old one stops working. */
export function NewShareCode() {
  const router = useRouter();
  const [confirming, setConfirming] = useState(false);
  const [pending, start] = useTransition();
  const [result, setResult] = useState<ActionResult | null>(null);
  return (
    <div className="space-y-2">
      {confirming ? (
        <div className="flex flex-wrap items-center gap-2">
          <p className="text-sm text-white/80">Your current code and link stop working. Friends need the new code to see your songs.</p>
          <button
            type="button"
            disabled={pending}
            onClick={() =>
              start(async () => {
                const r = await newShareCode();
                setResult(r);
                if (r.ok) setConfirming(false);
                router.refresh();
              })
            }
            className="btn btn-danger btn-sm"
          >
            {pending ? "Working…" : "Get new code"}
          </button>
          <button type="button" disabled={pending} onClick={() => setConfirming(false)} className={rowButtonClass}>
            Cancel
          </button>
        </div>
      ) : (
        <button
          type="button"
          onClick={() => {
            setResult(null);
            setConfirming(true);
          }}
          className={rowButtonClass}
        >
          Get a new code
        </button>
      )}
      <p role="status" className={`min-h-5 text-sm ${result?.ok === false ? "text-lane-red" : "text-white/60"}`}>
        {result?.message}
      </p>
    </div>
  );
}

/** The name friends see, saved with its button; the followers switch saves when it changes. */
export function ShareSource({ name: initialName, followers: initialFollowers, max }: { name: string; followers: boolean; max: number }) {
  const router = useRouter();
  const ids = { name: useId(), followers: useId() };
  const [name, setName] = useState(initialName);
  const [followers, setFollowers] = useState(initialFollowers);
  const [pending, start] = useTransition();
  const [result, setResult] = useState<ActionResult | null>(null);
  const error = result && !result.ok ? (result.errors?.name ?? undefined) : undefined;

  const run = (input: { name?: string; followers?: boolean }) =>
    start(async () => {
      const r = await saveShare(input);
      setResult(r);
      if (!r.ok && input.followers !== undefined) setFollowers(!input.followers);
      router.refresh();
    });

  return (
    <div className="space-y-6">
      <form
        className="space-y-4"
        onSubmit={(e) => {
          e.preventDefault();
          run({ name });
        }}
      >
        <Field label="Name" htmlFor={ids.name} error={error} hint={`${name.length} of ${max} characters. What friends see your songs as in EXPLORE.`}>
          <input id={ids.name} value={name} maxLength={max} required onChange={(e) => setName(e.target.value)} aria-invalid={!!error} className={inputClass} />
        </Field>
        <SubmitButton pending={pending}>Save name</SubmitButton>
      </form>

      <div className="flex items-start gap-3 border-t border-white/10 pt-5">
        <input
          id={ids.followers}
          type="checkbox"
          checked={followers}
          disabled={pending}
          onChange={(e) => {
            setFollowers(e.target.checked);
            run({ followers: e.target.checked });
          }}
          className="mt-1 size-4 shrink-0 accent-amber"
        />
        <label htmlFor={ids.followers} className="text-sm">
          <span className="block font-semibold text-white">People who follow you see your songs</span>
          <span className="mt-1 block text-white/60">Off: only people you give your code to see them.</span>
        </label>
      </div>

      <p role="status" className={`min-h-5 text-sm ${result?.ok === false ? "text-lane-red" : "text-white/60"}`}>
        {result?.message}
      </p>
    </div>
  );
}
