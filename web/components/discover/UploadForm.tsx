"use client";

import Link from "next/link";
import { type FormEvent, useState } from "react";
import { DIFFICULTIES, difficultyLabel, INSTRUMENTS } from "@/lib/discover/chart-stats";
import type { SongMeta } from "@/lib/discover/formats/ini";
import { type FileRole, fileRoles, formatBytes, issuesToErrors, licenseById, licenses, MAX_PACKAGE_SIZE, uploadRequestSchema } from "@/lib/discover/package";
import { previewChart, previewIni, previewPackage, type UploadPreview } from "@/lib/discover/read-upload";
import { Field, Input, inputClass, Notice, SubmitButton } from "../forms";

type Errors = Record<string, string[]>;
type Stage = { kind: "idle" } | { kind: "uploading"; done: number; total: number; percent: number } | { kind: "checking" } | { kind: "done"; id: string };
/** A song folder's loose files, or the whole song in one .sng or .zip. */
type Mode = "folder" | "package";

const MODE_ROLES: Record<Mode, FileRole[]> = {
  folder: ["chart", "ini", "song", "guitar", "cover", "license", "readme"],
  package: ["package", "cover", "license", "readme"],
};
const REQUIRED: Record<Mode, FileRole> = { folder: "chart", package: "package" };

/** The fields song.ini can fill in. */
type Prefill = { title: string; artist: string; chartAuthor: string };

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

const cap = (s: string) => s[0].toUpperCase() + s.slice(1);

/** "notes.mid · Guitar (Easy, Medium, Hard, Expert) · Drums (Expert, Expert+) · 120 BPM". */
function foundLine(p: Extract<UploadPreview, { ok: true }>) {
  const out: string[] = [];
  if (p.chart) out.push(p.chart === "mid" ? "notes.mid" : "notes.chart");
  if (p.parts)
    for (const inst of INSTRUMENTS) {
      const part = p.parts[inst];
      if (part) out.push(`${cap(inst)} (${DIFFICULTIES.filter((d) => part[d]).map(difficultyLabel).join(", ")})`);
    }
  if (p.bpm) out.push(`${p.bpm} BPM`);
  return out.join(" · ");
}

export default function UploadForm({ username }: { username: string }) {
  const [mode, setMode] = useState<Mode>("folder");
  const [files, setFiles] = useState<Partial<Record<FileRole, File>>>({});
  const [previews, setPreviews] = useState<Partial<Record<FileRole, UploadPreview>>>({});
  const [fields, setFields] = useState<Prefill>({ title: "", artist: "", chartAuthor: username });
  // Fields the person typed in themselves: song.ini never overwrites those.
  const [touched, setTouched] = useState<Partial<Record<keyof Prefill, boolean>>>({});
  const [filledFrom, setFilledFrom] = useState<string | null>(null);
  const [license, setLicense] = useState<string>("");
  const [errors, setErrors] = useState<Errors>({});
  const [message, setMessage] = useState<string | null>(null);
  const [stage, setStage] = useState<Stage>({ kind: "idle" });
  const [origin, setOrigin] = useState<"authored" | "generated">("authored");
  const [confirm, setConfirm] = useState({ rights: false, license: false, infringement: false, audio: false });

  const roles = MODE_ROLES[mode];
  const picked = roles.filter((r) => files[r]).map((r) => ({ role: r, file: files[r]! }));
  const pkgPreview = previews.package;
  const packageHasAudio = mode === "package" && pkgPreview?.ok === true && pkgPreview.audioFiles.length > 0;
  const hasAudio = picked.some(({ role }) => fileRoles[role].audio === true) || packageHasAudio;
  const chosen = licenseById(license);
  const total = picked.reduce((n, p) => n + p.file.size, 0);
  const busy = stage.kind === "uploading" || stage.kind === "checking";
  // No submit until every box is ticked (and the audio one, when there's audio).
  const confirmed = confirm.rights && confirm.license && confirm.infringement && (!hasAudio || confirm.audio);

  /** Fill the song fields from a song.ini (or a .chart's [Song] section), leaving anything typed alone. */
  function prefill(meta: SongMeta | null, from: string) {
    if (!meta) return;
    const next: Partial<Prefill> = {};
    if (meta.title && !touched.title) next.title = meta.title.slice(0, 120);
    if (meta.artist && !touched.artist) next.artist = meta.artist.slice(0, 120);
    if (meta.charter && !touched.chartAuthor && origin === "authored") next.chartAuthor = meta.charter.slice(0, 60);
    if (Object.keys(next).length) {
      setFields((f) => ({ ...f, ...next }));
      setFilledFrom(from);
    }
  }

  async function pick(role: FileRole, file: File | undefined) {
    setFiles((f) => ({ ...f, [role]: file }));
    setPreviews((p) => ({ ...p, [role]: undefined }));
    setErrors((e) => {
      const rest = { ...e };
      delete rest[`files.${role}`];
      return rest;
    });
    if (!file || (role !== "chart" && role !== "ini" && role !== "package")) return;
    const preview = role === "chart" ? await previewChart(file) : role === "ini" ? await previewIni(file) : await previewPackage(file);
    setPreviews((p) => ({ ...p, [role]: preview }));
    if (!preview.ok) {
      setErrors((e) => ({ ...e, [`files.${role}`]: [preview.error] }));
      return;
    }
    // A song.ini wins over a .chart's own [Song] section, as in the game.
    if (role === "chart" && files.ini) return;
    const from = role === "package" ? (file.name.toLowerCase().endsWith(".sng") ? "the .sng's metadata" : "the zip's song.ini") : role === "ini" ? "song.ini" : "notes.chart";
    prefill(preview.meta, from);
  }

  const setField = (k: keyof Prefill, v: string) => {
    setFields((f) => ({ ...f, [k]: v }));
    setTouched((t) => ({ ...t, [k]: true }));
  };

  async function onSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const form = new FormData(e.currentTarget);
    const body = {
      title: fields.title,
      artist: fields.artist,
      chartAuthor: fields.chartAuthor,
      license,
      credit: String(form.get("credit") ?? ""),
      sourceUrl: String(form.get("sourceUrl") ?? ""),
      chartOrigin: origin,
      rightsConfirmed: confirm.rights,
      licenseConfirmed: confirm.license,
      infringementAcknowledged: confirm.infringement,
      audioRightsConfirmed: hasAudio && confirm.audio,
      packageHasAudio,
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
    const unreadable = picked.filter(({ role }) => previews[role]?.ok === false);
    const local = uploadRequestSchema.safeParse(body);
    if (!local.success || unreadable.length) {
      const errs = local.success ? {} : byRole(issuesToErrors(local.error));
      for (const { role } of unreadable) errs[`files.${role}`] = [(previews[role] as { error: string }).error];
      setErrors(errs);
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
          Thanks! Your upload passed the checks and is waiting for review. Nobody else can see it until it&apos;s approved. You can follow it under Settings → Uploads.
        </Notice>
        <div className="flex flex-wrap gap-3">
          <Link href="/settings/uploads" className="cut cut-chip inline-flex h-12 items-center bg-amber px-6 text-sm font-bold uppercase tracking-[0.06em] text-black hover:bg-amber-hot">
            Your uploads
          </Link>
          <button type="button" onClick={() => window.location.reload()} className="cut inline-flex h-12 items-center border border-white/25 px-6 text-sm font-bold uppercase tracking-[0.06em] hover:bg-white/5">
            Upload another
          </button>
        </div>
      </div>
    );

  return (
    <form onSubmit={onSubmit} className="space-y-10" noValidate>
      {message && <Notice tone="error">{message}{errors._ ? ` ${errors._.join(" ")}` : ""}</Notice>}

      <fieldset className="space-y-6" disabled={busy}>
        <legend className="mb-2 text-xl font-bold uppercase tracking-tight">The files</legend>
        <p className="text-sm text-white/60">
          Songs in the formats charters already use: a song folder&apos;s files, or the whole song in one <span className="font-mono text-white/80">.sng</span> or{" "}
          <span className="font-mono text-white/80">.zip</span>. Pick them first: a song.ini fills in the title, artist and charter below. Up to {formatBytes(MAX_PACKAGE_SIZE)} in all
          {total > 0 ? ` (${formatBytes(total)} picked)` : ""}.
        </p>
        <div className="grid gap-3 sm:grid-cols-2" role="radiogroup" aria-label="How you're uploading the song">
          {(
            [
              ["folder", "Song folder files", "notes.mid or notes.chart, with song.ini, audio stems and cover art if you have them."],
              ["package", "One file: .sng or .zip", "A .sng package, or a zipped song folder (at the top of the zip or in one folder)."],
            ] as const
          ).map(([value, label, hint]) => (
            <label key={value} className={`cut flex gap-3 border p-4 text-sm leading-relaxed ${mode === value ? "border-amber bg-amber/10" : "border-white/15 hover:border-white/30"}`}>
              <input type="radio" name="mode" value={value} checked={mode === value} onChange={() => setMode(value)} className="mt-1 size-4 shrink-0 accent-amber" />
              <span>
                <span className="block font-bold text-white">{label}</span>
                <span className="text-white/60">{hint}</span>
              </span>
            </label>
          ))}
        </div>
        {errors.files && <Notice tone="error">{errors.files.join(" ")}</Notice>}
        {roles.map((role) => {
          const r = fileRoles[role];
          const err = errors[`files.${role}`];
          const preview = previews[role];
          return (
            <Field
              key={`${mode}-${role}`}
              label={`${r.label}${REQUIRED[mode] === role ? "" : " (optional)"}`}
              htmlFor={`file-${role}`}
              hint={`${r.hint}. Up to ${formatBytes(r.maxSize)}.`}
              reminder={
                r.audio === true
                  ? "Only your own recording, or audio released under an open license. Never ripped audio or a track from a commercial release."
                  : r.audio === "maybe"
                    ? "A package with audio in it counts as an audio upload, and the audio rules apply. For a song from a commercial release, share the chart on its own."
                    : undefined
              }
              error={err}
            >
              <input
                id={`file-${role}`}
                type="file"
                accept={r.accept}
                onChange={(e) => pick(role, e.target.files?.[0])}
                aria-invalid={!!err}
                className="block w-full text-sm text-white/70 file:mr-4 file:h-10 file:border-0 file:rounded-tl-[6px] file:rounded-br-[6px] file:[corner-shape:bevel] file:bg-white/10 file:px-4 file:text-sm file:font-bold file:text-white hover:file:bg-white/20"
              />
              {preview?.ok && (role === "chart" || role === "package") && (
                <p className="font-mono text-[12px] tracking-[0.06em] text-white/70" data-testid={`found-${role}`}>
                  <span className="eyebrow mr-2 text-[10px] text-amber">Found</span>
                  {foundLine(preview)}
                  {role === "package" && (
                    <span className="block text-white/55">
                      {preview.audioFiles.length ? `Audio: ${preview.audioFiles.join(", ")}` : "No audio: chart only"} · {preview.names.length} files
                    </span>
                  )}
                </p>
              )}
            </Field>
          );
        })}
      </fieldset>

      <fieldset className="space-y-6" disabled={busy}>
        <legend className="mb-6 text-xl font-bold uppercase tracking-tight">The song</legend>
        {filledFrom && <p className="border-l-2 border-amber/70 pl-3 text-sm text-white/70">Filled in from {filledFrom}. Check it, and change anything that&apos;s wrong.</p>}
        <Field label="Title" htmlFor="title" error={errors.title}>
          <Input id="title" name="title" required maxLength={120} value={fields.title} onChange={(e) => setField("title", e.target.value)} aria-invalid={!!errors.title} />
        </Field>
        <Field label="Artist" htmlFor="artist" error={errors.artist}>
          <Input id="artist" name="artist" required maxLength={120} value={fields.artist} onChange={(e) => setField("artist", e.target.value)} aria-invalid={!!errors.artist} />
        </Field>
        <fieldset>
          <legend className="text-sm font-bold uppercase tracking-[0.12em] text-white/80">How the chart was made</legend>
          <div className="mt-3 grid gap-3 sm:grid-cols-2">
            {(
              [
                ["authored", "Made by hand", "You (or the chart author below) charted it."],
                ["generated", "Generated by Riffover", "It came from LEARN in the game. Share it so others can skip learning the song: the listing says “Generated by Riffover”."],
              ] as const
            ).map(([value, label, hint]) => (
              <label key={value} className={`cut flex gap-3 border p-4 text-sm leading-relaxed ${origin === value ? "border-amber bg-amber/10" : "border-white/15 hover:border-white/30"}`}>
                <input type="radio" name="chartOrigin" value={value} checked={origin === value} onChange={() => setOrigin(value)} className="mt-1 size-4 shrink-0 accent-amber" />
                <span>
                  <span className="block font-bold text-white">{label}</span>
                  <span className="text-white/60">{hint}</span>
                </span>
              </label>
            ))}
          </div>
          {errors.chartOrigin && <p className="mt-2 text-sm text-lane-red">{errors.chartOrigin[0]}</p>}
        </fieldset>
        <Field
          label="Chart author"
          htmlFor="chartAuthor"
          hint={origin === "generated" ? "Who's sharing the generated chart: your username. The listing credits the chart to Riffover's charter." : "Who made the chart: the song.ini's charter, or your username if you made it."}
          error={errors.chartAuthor}
        >
          <Input id="chartAuthor" name="chartAuthor" required maxLength={60} value={fields.chartAuthor} onChange={(e) => setField("chartAuthor", e.target.value)} aria-invalid={!!errors.chartAuthor} />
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
            chosen ? (
              chosen.audio ? (
                <>
                  Everything in the upload is shared under{" "}
                  <a href={chosen.url} rel="noopener" target="_blank" className="underline underline-offset-4 hover:text-white">
                    {chosen.name}
                  </a>
                  . The audio must already be available under this license.
                </>
              ) : (
                "No audio: just the chart. Players play along to the song in their own music app."
              )
            ) : (
              "Audio can only be shared under one of these open licenses. Anything else: upload the chart on its own."
            )
          }
          reminder="Pick the license the music was actually released under. If the song is from a commercial release, or you aren't sure, pick “Chart only, no audio”."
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

      <fieldset className="space-y-4" disabled={busy}>
        <legend className="mb-2 text-xl font-bold uppercase tracking-tight">Your confirmation</legend>
        <p className="mb-4 text-sm text-white/60">Tick each one. Submit stays off until you do.</p>
        <Check checked={confirm.rights} onChange={(v) => setConfirm((c) => ({ ...c, rights: v }))} error={errors.rightsConfirmed?.[0]}>
          I own this, or it&apos;s licensed for redistribution. (A chart I made, or one Riffover generated for me, counts as mine.)
        </Check>
        <Check checked={confirm.license} onChange={(v) => setConfirm((c) => ({ ...c, license: v }))} error={errors.licenseConfirmed?.[0]}>
          The license I picked is accurate{chosen ? ` (${chosen.name})` : ""}.
        </Check>
        <Check checked={confirm.infringement} onChange={(v) => setConfirm((c) => ({ ...c, infringement: v }))} error={errors.infringementAcknowledged?.[0]}>
          I understand that infringing uploads are removed, and accounts that keep uploading them lose upload access.
        </Check>
        {hasAudio && (
          <div className="cut cut-flush-tl border-l-2 border-amber bg-amber/5 py-3 pr-3 pl-4">
            <p className="mb-3 text-xs font-bold uppercase tracking-[0.14em] text-amber">{packageHasAudio ? "This package includes audio" : "This upload includes audio"}</p>
            <Check checked={confirm.audio} onChange={(v) => setConfirm((c) => ({ ...c, audio: v }))} error={errors.audioRightsConfirmed?.[0]}>
              This audio is my own work or released under {chosen?.audio ? chosen.name : "the open license I picked"}, anyone may redistribute it under that license, and it is not ripped
              or taken from a commercial release.
            </Check>
          </div>
        )}
        <p className="text-sm text-white/55">
          Every upload is reviewed by a person before it&apos;s listed. Read the{" "}
          <Link href="/content-policy" className="font-bold text-amber underline-offset-4 hover:underline" target="_blank">
            content policy
          </Link>
          .
        </p>
      </fieldset>

      <div className="space-y-4">
        {stage.kind === "uploading" && (
          <div className="space-y-2" role="status">
            <p className="text-sm text-white/70">
              Uploading file {Math.min(stage.done + 1, stage.total)} of {stage.total}… {stage.percent}%
            </p>
            <div className="h-2 overflow-hidden bg-white/10">
              <div className="h-full bg-amber transition-[width]" style={{ width: `${stage.percent}%` }} />
            </div>
          </div>
        )}
        {stage.kind === "checking" && (
          <p className="animate-pulse text-sm text-white/70" role="status">
            Checking your files…
          </p>
        )}
        <SubmitButton pending={busy} disabled={!confirmed || busy} className="w-full sm:w-auto">
          Submit for review
        </SubmitButton>
      </div>
    </form>
  );
}

/** A required checkbox: unticked to start, with its error under it. */
function Check({ checked, onChange, error, children }: { checked: boolean; onChange: (v: boolean) => void; error?: string; children: React.ReactNode }) {
  return (
    <div>
      <label className="flex gap-3 text-sm leading-relaxed text-white/85">
        <input type="checkbox" required checked={checked} onChange={(e) => onChange(e.target.checked)} className="mt-0.5 size-5 shrink-0 accent-amber" />
        <span>{children}</span>
      </label>
      {error && <p className="mt-1 pl-8 text-sm text-lane-red">{error}</p>}
    </div>
  );
}
