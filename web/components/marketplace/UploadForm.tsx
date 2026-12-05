"use client";

import Link from "next/link";
import { type FormEvent, useState } from "react";
import { type FileRole, fileRoles, formatBytes, issuesToErrors, licenseById, licenses, MAX_PACKAGE_SIZE, roleNames, uploadRequestSchema } from "@/lib/marketplace/package";
import { Field, Input, inputClass, Notice, SubmitButton } from "../forms";

type Errors = Record<string, string[]>;
type Stage = { kind: "idle" } | { kind: "uploading"; done: number; total: number; percent: number } | { kind: "checking" } | { kind: "done"; id: string };

/** PUT with upload progress, which fetch can't report. */
function put(url: string, headers: Record<string, string>, file: File, onProgress: (fraction: number) => void) {
  return new Promise<void>((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open("PUT", url);
    for (const [k, v] of Object.entries(headers)) xhr.setRequestHeader(k, v);
    xhr.upload.onprogress = (e) => e.lengthComputable && onProgress(e.loaded / e.total);
    xhr.onload = () => (xhr.status >= 200 && xhr.status < 300 ? resolve() : reject(new Error(`Upload failed (${xhr.status}).`)));
    xhr.onerror = () => reject(new Error("Upload failed. Check your connection and try again."));
    xhr.send(file);
  });
}

export default function UploadForm({ username }: { username: string }) {
  const [files, setFiles] = useState<Partial<Record<FileRole, File>>>({});
  const [license, setLicense] = useState<string>("");
  const [errors, setErrors] = useState<Errors>({});
  const [message, setMessage] = useState<string | null>(null);
  const [stage, setStage] = useState<Stage>({ kind: "idle" });

  const hasAudio = roleNames.some((r) => fileRoles[r].audio && files[r]);
  const chosen = licenseById(license);
  const total = Object.values(files).reduce((n, f) => n + (f?.size ?? 0), 0);
  const busy = stage.kind === "uploading" || stage.kind === "checking";

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    const picked = roleNames.filter((r) => files[r]).map((r) => ({ role: r, file: files[r]! }));
    const body = {
      title: String(form.get("title") ?? ""),
      artist: String(form.get("artist") ?? ""),
      chartAuthor: String(form.get("chartAuthor") ?? ""),
      license,
      credit: String(form.get("credit") ?? ""),
      sourceUrl: String(form.get("sourceUrl") ?? ""),
      rightsConfirmed: form.get("rightsConfirmed") === "on",
      audioRightsConfirmed: form.get("audioRightsConfirmed") === "on",
      files: picked.map(({ role, file }) => ({ role, name: file.name, size: file.size })),
    };
    // The names of files.N errors, by role, so they show under the right picker.
    const byRole = (errs: Errors) => {
      const out: Errors = {};
      for (const [k, v] of Object.entries(errs)) {
        const m = k.match(/^files\.(\d+)/);
        const key = m ? `files.${picked[Number(m[1])]?.role}` : k;
        (out[key] ??= []).push(...v);
      }
      return out;
    };

    setMessage(null);
    const local = uploadRequestSchema.safeParse(body);
    if (!local.success) {
      setErrors(byRole(issuesToErrors(local.error)));
      setMessage("Some fields need fixing.");
      return;
    }
    setErrors({});

    try {
      setStage({ kind: "uploading", done: 0, total: picked.length, percent: 0 });
      const res = await fetch("/uploads", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify(body) });
      const started = await res.json();
      if (!res.ok) {
        setErrors(byRole(started.errors ?? {}));
        setMessage(started.message ?? "The upload couldn't start.");
        setStage({ kind: "idle" });
        return;
      }
      const sent = { bytes: 0 };
      const totalBytes = picked.reduce((n, p) => n + p.file.size, 0);
      for (const [i, u] of (started.uploads as { role: FileRole; url: string; headers: Record<string, string> }[]).entries()) {
        const file = files[u.role]!;
        await put(u.url, u.headers, file, (f) => setStage({ kind: "uploading", done: i, total: picked.length, percent: Math.round(((sent.bytes + f * file.size) / totalBytes) * 100) }));
        sent.bytes += file.size;
      }
      setStage({ kind: "checking" });
      const fin = await fetch(`/uploads/${started.id}/finalize`, { method: "POST" });
      const result = await fin.json();
      if (!fin.ok) {
        setErrors(result.errors ?? {});
        setMessage(result.message ?? "The files didn't pass the checks.");
        setStage({ kind: "idle" });
        return;
      }
      setStage({ kind: "done", id: started.id });
    } catch (err) {
      setMessage((err as Error).message || "Something went wrong. Try again.");
      setStage({ kind: "idle" });
    }
  }

  if (stage.kind === "done")
    return (
      <div className="space-y-5">
        <Notice tone="success">
          Thanks! Your package passed the checks and is waiting for review. Nobody else can see it until it&apos;s approved. You can follow it on your account page.
        </Notice>
        <div className="flex flex-wrap gap-3">
          <Link href="/account" className="inline-flex h-12 items-center rounded-md bg-amber px-6 text-sm font-bold uppercase tracking-[0.06em] text-black hover:bg-amber-hot">
            Your uploads
          </Link>
          <button type="button" onClick={() => window.location.reload()} className="inline-flex h-12 items-center rounded-md border border-white/25 px-6 text-sm font-bold uppercase tracking-[0.06em] hover:bg-white/5">
            Upload another
          </button>
        </div>
      </div>
    );

  return (
    <form onSubmit={onSubmit} className="space-y-10" noValidate>
      {message && <Notice tone="error">{message}{errors._ ? ` ${errors._.join(" ")}` : ""}</Notice>}

      <fieldset className="space-y-6" disabled={busy}>
        <legend className="mb-6 text-xl font-bold uppercase tracking-tight">The song</legend>
        <Field label="Title" htmlFor="title" error={errors.title}>
          <Input id="title" name="title" required maxLength={120} aria-invalid={!!errors.title} />
        </Field>
        <Field label="Artist" htmlFor="artist" error={errors.artist}>
          <Input id="artist" name="artist" required maxLength={120} aria-invalid={!!errors.artist} />
        </Field>
        <Field label="Chart author" htmlFor="chartAuthor" hint="Who made the chart. Your username unless someone else did." error={errors.chartAuthor}>
          <Input id="chartAuthor" name="chartAuthor" required maxLength={60} defaultValue={username} aria-invalid={!!errors.chartAuthor} />
        </Field>
        <Field label="Source link (optional)" htmlFor="sourceUrl" hint="Where the music comes from: the artist's page or the place you got the track." error={errors.sourceUrl}>
          <Input id="sourceUrl" name="sourceUrl" type="url" inputMode="url" placeholder="https://" maxLength={500} aria-invalid={!!errors.sourceUrl} />
        </Field>
      </fieldset>

      <fieldset className="space-y-6" disabled={busy}>
        <legend className="mb-6 text-xl font-bold uppercase tracking-tight">License and credit</legend>
        <Field
          label="License"
          htmlFor="license"
          error={errors.license}
          hint={
            chosen
              ? chosen.audio
                ? <>Everything in the package is shared under <a href={chosen.url} rel="noopener" target="_blank" className="underline underline-offset-4 hover:text-white">{chosen.name}</a>. The audio must already be available under this license.</>
                : "No audio: just the chart. Players play along to the song in their own music app."
              : "Audio can only be shared under one of these open licenses. Anything else: upload the chart on its own."
          }
        >
          <select id="license" name="license" required value={license} onChange={(e) => setLicense(e.target.value)} className={`${inputClass} appearance-none`} aria-invalid={!!errors.license}>
            <option value="" disabled>
              Pick a license
            </option>
            {licenses.map((l) => (
              <option key={l.id} value={l.id}>
                {l.name}
              </option>
            ))}
          </select>
        </Field>
        <Field label="Credit line" htmlFor="credit" hint={'How the song should be credited, as the license asks. For example: "Song" by Artist, CC BY 4.0.'} error={errors.credit}>
          <textarea id="credit" name="credit" required maxLength={500} rows={3} className={`${inputClass} h-auto py-3`} aria-invalid={!!errors.credit} />
        </Field>
      </fieldset>

      <fieldset className="space-y-6" disabled={busy}>
        <legend className="mb-2 text-xl font-bold uppercase tracking-tight">Files</legend>
        <p className="text-sm text-white/60">
          The same files the game uses for its free songs. A chart is required; audio is optional. Up to {formatBytes(MAX_PACKAGE_SIZE)} in all
          {total > 0 ? ` (${formatBytes(total)} picked)` : ""}.
        </p>
        {errors.files && <Notice tone="error">{errors.files.join(" ")}</Notice>}
        {roleNames.map((role) => {
          const r = fileRoles[role];
          const err = errors[`files.${role}`];
          return (
            <Field key={role} label={`${r.label}${r.required ? "" : " (optional)"}`} htmlFor={`file-${role}`} hint={`${r.hint}. Up to ${formatBytes(r.maxSize)}.`} error={err}>
              <input
                id={`file-${role}`}
                type="file"
                accept={r.accept}
                onChange={(e) => setFiles((f) => ({ ...f, [role]: e.target.files?.[0] }))}
                aria-invalid={!!err}
                className="block w-full text-sm text-white/70 file:mr-4 file:h-10 file:rounded-md file:border-0 file:bg-white/10 file:px-4 file:text-sm file:font-bold file:text-white hover:file:bg-white/20"
              />
            </Field>
          );
        })}
      </fieldset>

      <fieldset className="space-y-4" disabled={busy}>
        <legend className="mb-4 text-xl font-bold uppercase tracking-tight">Your confirmation</legend>
        <label className="flex gap-3 text-sm leading-relaxed text-white/80">
          <input type="checkbox" name="rightsConfirmed" className="mt-0.5 size-5 shrink-0 accent-amber" />
          <span>I made this chart, or I have permission to share it, and the attribution above is accurate.</span>
        </label>
        {errors.rightsConfirmed && <p className="text-sm text-lane-red">{errors.rightsConfirmed[0]}</p>}
        {hasAudio && (
          <>
            <label className="flex gap-3 text-sm leading-relaxed text-white/80">
              <input type="checkbox" name="audioRightsConfirmed" className="mt-0.5 size-5 shrink-0 accent-amber" />
              <span>
                I have the right to share this audio under the license I picked{chosen?.audio ? ` (${chosen.name})` : ""}, and anyone may redistribute it under that license.
              </span>
            </label>
            {errors.audioRightsConfirmed && <p className="text-sm text-lane-red">{errors.audioRightsConfirmed[0]}</p>}
          </>
        )}
        <p className="text-sm text-white/55">
          Every upload is reviewed before it&apos;s listed. Read the{" "}
          <Link href="/content-policy" className="font-bold text-amber underline-offset-4 hover:underline" target="_blank">
            content policy
          </Link>{" "}
          first.
        </p>
      </fieldset>

      <div className="space-y-4">
        {stage.kind === "uploading" && (
          <div className="space-y-2" role="status">
            <p className="text-sm text-white/70">
              Uploading file {Math.min(stage.done + 1, stage.total)} of {stage.total}… {stage.percent}%
            </p>
            <div className="h-2 overflow-hidden rounded-full bg-white/10">
              <div className="h-full bg-amber transition-[width]" style={{ width: `${stage.percent}%` }} />
            </div>
          </div>
        )}
        {stage.kind === "checking" && <p className="animate-pulse text-sm text-white/70" role="status">Checking your files…</p>}
        <SubmitButton pending={busy} className="w-full sm:w-auto">
          Submit for review
        </SubmitButton>
      </div>
    </form>
  );
}
