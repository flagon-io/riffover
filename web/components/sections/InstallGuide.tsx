"use client";

import Link from "next/link";
import type { RefObject } from "react";
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle } from "@/components/shadcn/dialog";
import { type DownloadKind, installSteps } from "@/components/sections/install-steps";
import { laneColors } from "@/lib/site";

/**
 * The install steps in a window, opened by a download click once the download has started (never before it).
 * Radix's dialog does the modal part: focus moves in and stays in, Esc and the close buttons close it,
 * aria-modal with the title as its label, and the page doesn't scroll or shift underneath. Focus goes back to
 * the button that opened it. Switched off with showInstallGuide (lib/install-guide.ts).
 */
export default function InstallGuide({
  open,
  kind,
  url,
  returnTo,
  onClose,
}: {
  open: boolean;
  kind: Exclude<DownloadKind, "any">;
  /** The file, for "Try again". */
  url: string;
  /** The download button that opened it. */
  returnTo: RefObject<HTMLElement | null>;
  onClose: () => void;
}) {
  const steps = installSteps(kind);
  return (
    <Dialog open={open} onOpenChange={(next) => !next && onClose()}>
      <DialogContent
        aria-modal="true"
        className="max-h-[calc(100dvh-2rem)] gap-0 overflow-y-auto border-white/15 bg-panel p-6 text-left sm:max-w-xl sm:p-8"
        onCloseAutoFocus={(e) => {
          if (!returnTo.current) return;
          e.preventDefault();
          returnTo.current.focus();
        }}
      >
        <p className="eyebrow text-[11px] text-amber">Pre-alpha · unsigned build</p>
        <DialogTitle className="mt-2 font-display text-3xl font-normal uppercase leading-none sm:text-4xl">Install Riffover</DialogTitle>
        <DialogDescription className="mt-3 text-sm leading-relaxed text-white/70">
          Your download has started. Nothing yet?{" "}
          <a href={url} rel="noopener" className="font-semibold text-amber underline underline-offset-4 hover:text-amber-hot">
            Try again
          </a>
          .
        </DialogDescription>
        <ol className="mt-6 space-y-5 border-t border-white/10 pt-6">
          {steps.map((s, i) => (
            <li key={s.title} className="grid grid-cols-[2.5rem_minmax(0,1fr)] gap-x-3">
              <span className="font-display text-3xl leading-none" style={{ color: laneColors[i * 2] }} aria-hidden="true">
                {String(i + 1).padStart(2, "0")}
              </span>
              <div>
                <h3 className="font-bold uppercase tracking-tight text-white">
                  <span className="sr-only">Step {i + 1}: </span>
                  {s.title}
                </h3>
                <p className="mt-1 text-sm leading-relaxed text-white/70">{s.body}</p>
              </div>
            </li>
          ))}
        </ol>
        <div className="mt-7 flex flex-wrap items-center gap-x-5 gap-y-3 border-t border-white/10 pt-6">
          <DialogClose className="btn btn-primary">Got it</DialogClose>
          <Link href="/docs" className="text-sm text-white/65 underline underline-offset-4 hover:text-white">
            Stuck? Read the docs
          </Link>
        </div>
      </DialogContent>
    </Dialog>
  );
}
