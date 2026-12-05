"use client";

import { useRouter } from "next/navigation";
import { useEffect, useId, useRef, useState, useTransition } from "react";
import { saveUseGravatar } from "@/app/settings/actions";
import { Notice } from "@/components/forms";
import Avatar from "./Avatar";
import { rowButtonClass } from "./Section";

const BOX = 288;
const MAX_BYTES = 5 * 1024 * 1024;
const TYPES = "image/png,image/jpeg,image/webp";

type Picked = { url: string; file: File; w: number; h: number };
type Square = { left: number; top: number; side: number };

/**
 * Settings → Public profile → Avatar: upload a picture and crop it square, remove it, and "Use my Gravatar".
 *
 * The crop works without a mouse: the square is a focusable control (arrow keys move it, Shift for bigger
 * steps, + and - resize), and the zoom slider is a plain range input, so a keyboard or a controller that
 * drives focus can do everything a pointer can. The server re-encodes whatever is sent (lib/server/avatars.ts).
 */
export default function AvatarEditor({ name, image, hasUpload, useGravatar }: { name: string; image: string | null; hasUpload: boolean; useGravatar: boolean }) {
  const router = useRouter();
  const [picked, setPicked] = useState<Picked | null>(null);
  const [sq, setSq] = useState<Square>({ left: 0, top: 0, side: 1 });
  const [status, setStatus] = useState<{ ok: boolean; message: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const [gravatar, setGravatar] = useState(useGravatar);
  const [pendingG, startG] = useTransition();
  const fileRef = useRef<HTMLInputElement>(null);
  const drag = useRef<{ x: number; y: number; left: number; top: number } | null>(null);
  const ids = { file: useId(), zoom: useId(), crop: useId(), grav: useId() };

  useEffect(() => () => (picked ? URL.revokeObjectURL(picked.url) : undefined), [picked]);

  const min = picked ? Math.min(picked.w, picked.h) : 1;
  const clamp = (s: Square): Square => {
    if (!picked) return s;
    const side = Math.min(min, Math.max(Math.round(min * 0.1), Math.round(s.side)));
    return { side, left: Math.min(picked.w - side, Math.max(0, Math.round(s.left))), top: Math.min(picked.h - side, Math.max(0, Math.round(s.top))) };
  };
  const scale = picked ? BOX / Math.max(picked.w, picked.h) : 1;

  function choose(file: File | undefined) {
    setStatus(null);
    if (!file) return;
    if (!TYPES.split(",").includes(file.type)) return setStatus({ ok: false, message: "Use a PNG, JPEG or WebP image." });
    if (file.size > MAX_BYTES) return setStatus({ ok: false, message: "Pick an image under 5 MB." });
    const url = URL.createObjectURL(file);
    const img = new Image();
    img.onload = () => {
      const side = Math.min(img.naturalWidth, img.naturalHeight);
      setPicked({ url, file, w: img.naturalWidth, h: img.naturalHeight });
      setSq({ side, left: (img.naturalWidth - side) / 2, top: (img.naturalHeight - side) / 2 });
    };
    img.onerror = () => {
      URL.revokeObjectURL(url);
      setStatus({ ok: false, message: "That file doesn't open as an image." });
    };
    img.src = url;
  }

  function resize(side: number) {
    setSq((s) => {
      const c = s.left + s.side / 2;
      const m = s.top + s.side / 2;
      return clamp({ side, left: c - side / 2, top: m - side / 2 });
    });
  }

  async function upload() {
    if (!picked) return;
    setBusy(true);
    setStatus(null);
    const form = new FormData();
    form.set("file", picked.file);
    form.set("x", String(sq.left / picked.w));
    form.set("y", String(sq.top / picked.h));
    form.set("size", String(sq.side / min));
    try {
      const res = await fetch("/settings/profile/avatar", { method: "POST", body: form });
      const body = (await res.json().catch(() => ({}))) as { message?: string };
      if (!res.ok) return setStatus({ ok: false, message: body.message ?? "Couldn't save that picture." });
      setPicked(null);
      setStatus({ ok: true, message: "Avatar saved." });
      router.refresh();
    } catch {
      setStatus({ ok: false, message: "Couldn't reach Riffover. Try again." });
    } finally {
      setBusy(false);
    }
  }

  async function remove() {
    setBusy(true);
    setStatus(null);
    try {
      const res = await fetch("/settings/profile/avatar", { method: "DELETE" });
      setStatus(res.ok ? { ok: true, message: gravatar ? "Removed. Your Gravatar shows if you have one." : "Removed. Your letter shows." } : { ok: false, message: "Couldn't remove it." });
      router.refresh();
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      {status && <Notice tone={status.ok ? "success" : "error"}>{status.message}</Notice>}
      {!picked ? (
        <div className="flex flex-wrap items-center gap-5">
          <Avatar url={image} name={name} size={96} />
          <div className="flex flex-wrap gap-3">
            <label htmlFor={ids.file} className={`${rowButtonClass} cursor-pointer focus-within:outline-2 focus-within:outline-amber`}>
              {hasUpload ? "Upload a new picture" : "Upload a picture"}
              <input
                ref={fileRef}
                id={ids.file}
                type="file"
                accept={TYPES}
                className="sr-only"
                onChange={(e) => {
                  choose(e.target.files?.[0]);
                  e.target.value = "";
                }}
              />
            </label>
            {hasUpload && (
              <button type="button" onClick={remove} disabled={busy} className={rowButtonClass}>
                Remove
              </button>
            )}
          </div>
          <p className="w-full text-sm text-white/60">PNG, JPEG or WebP, up to 5 MB. We crop it square and remove its hidden details (like where a photo was taken).</p>
        </div>
      ) : (
        <div className="flex flex-wrap items-start gap-6">
          <div className="relative overflow-hidden bg-black" style={{ width: Math.round(picked.w * scale), height: Math.round(picked.h * scale) }}>
            {/* eslint-disable-next-line @next/next/no-img-element -- a local preview of the chosen file */}
            <img src={picked.url} alt="" className="pointer-events-none size-full select-none opacity-60" draggable={false} />
            <div
              id={ids.crop}
              role="group"
              tabIndex={0}
              aria-label="Crop area. Arrow keys move it, hold Shift for bigger steps; plus and minus change its size."
              className="absolute cursor-move touch-none border-2 border-amber outline-none focus-visible:ring-2 focus-visible:ring-white"
              style={{
                left: sq.left * scale,
                top: sq.top * scale,
                width: sq.side * scale,
                height: sq.side * scale,
                backgroundImage: `url(${picked.url})`,
                backgroundSize: `${picked.w * scale}px ${picked.h * scale}px`,
                backgroundPosition: `${-sq.left * scale - 2}px ${-sq.top * scale - 2}px`,
              }}
              onKeyDown={(e) => {
                const step = (e.shiftKey ? 0.1 : 0.02) * min;
                const moves: Record<string, [number, number]> = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
                if (moves[e.key]) {
                  e.preventDefault();
                  setSq((s) => clamp({ ...s, left: s.left + moves[e.key][0], top: s.top + moves[e.key][1] }));
                } else if (e.key === "+" || e.key === "=") {
                  e.preventDefault();
                  resize(sq.side * 1.08);
                } else if (e.key === "-") {
                  e.preventDefault();
                  resize(sq.side / 1.08);
                }
              }}
              onPointerDown={(e) => {
                e.currentTarget.setPointerCapture(e.pointerId);
                drag.current = { x: e.clientX, y: e.clientY, left: sq.left, top: sq.top };
              }}
              onPointerMove={(e) => {
                const d = drag.current;
                if (d) setSq((s) => clamp({ ...s, left: d.left + (e.clientX - d.x) / scale, top: d.top + (e.clientY - d.y) / scale }));
              }}
              onPointerUp={() => (drag.current = null)}
            />
          </div>
          <div className="min-w-56 flex-1 space-y-4">
            <div className="flex items-center gap-4">
              <span
                aria-hidden="true"
                className="cut-sm block size-24 shrink-0 bg-black"
                style={{
                  backgroundImage: `url(${picked.url})`,
                  backgroundSize: `${(picked.w / sq.side) * 96}px ${(picked.h / sq.side) * 96}px`,
                  backgroundPosition: `${(-sq.left / sq.side) * 96}px ${(-sq.top / sq.side) * 96}px`,
                }}
              />
              <span aria-hidden="true" className="cut-sm block size-12 shrink-0 bg-black" style={{ backgroundImage: `url(${picked.url})`, backgroundSize: `${(picked.w / sq.side) * 48}px ${(picked.h / sq.side) * 48}px`, backgroundPosition: `${(-sq.left / sq.side) * 48}px ${(-sq.top / sq.side) * 48}px` }} />
              <span className="text-sm text-white/60">Preview</span>
            </div>
            <div>
              <label htmlFor={ids.zoom} className="block text-xs font-bold tracking-[0.14em] text-white/70 uppercase">
                Zoom
              </label>
              <input
                id={ids.zoom}
                type="range"
                min={10}
                max={100}
                value={Math.round((sq.side / min) * 100)}
                onChange={(e) => resize((Number(e.target.value) / 100) * min)}
                aria-valuetext={`Crop is ${Math.round((sq.side / min) * 100)}% of the picture`}
                className="mt-2 w-full accent-amber"
              />
            </div>
            <p className="text-sm text-white/60">Drag the square, or focus it and use the arrow keys.</p>
            <div className="flex flex-wrap gap-3">
              <button type="button" onClick={upload} disabled={busy} className="cut cut-chip inline-flex h-11 items-center bg-amber px-5 text-sm font-bold tracking-[0.06em] text-black uppercase hover:bg-amber-hot disabled:opacity-50">
                {busy ? "Saving…" : "Save avatar"}
              </button>
              <button type="button" onClick={() => setPicked(null)} disabled={busy} className={rowButtonClass}>
                Cancel
              </button>
            </div>
          </div>
        </div>
      )}

      <div className="flex items-start gap-3 border-t border-white/10 pt-5">
        <input
          id={ids.grav}
          type="checkbox"
          checked={gravatar}
          disabled={pendingG}
          onChange={(e) => {
            const on = e.target.checked;
            setGravatar(on);
            startG(async () => {
              const r = await saveUseGravatar(on);
              setStatus(r);
              router.refresh();
            });
          }}
          className="mt-1 size-4 shrink-0 accent-amber"
        />
        <label htmlFor={ids.grav} className="text-sm">
          <span className="block font-semibold text-white">Use my Gravatar</span>
          <span className="mt-1 block text-white/60">
            Without an upload, show the picture your email has on Gravatar. Our server asks Gravatar with a hash of your email; your browser never contacts it.
          </span>
        </label>
      </div>
    </div>
  );
}
