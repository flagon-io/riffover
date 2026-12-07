"use client";

import * as Sentry from "@sentry/nextjs";
import { useEffect } from "react";
import { Button } from "@/components/ui";
import { HeroBackdrop } from "@/components/PageHero";

/**
 * Something on this page broke while it loaded (a server it needs didn't answer, say). The site's own frame
 * stays up, the page says so plainly, and offers to try again. The game never depends on this.
 */
export default function PageError({ error, retry }: { error: unknown; retry: () => void }) {
  useEffect(() => {
    Sentry.captureException(error);
  }, [error]);

  return (
    <section className="relative isolate overflow-hidden bg-ink px-5 pt-24 pb-28 text-center sm:pt-32 sm:pb-36">
      <HeroBackdrop glow="miss" align="center" base="ink" seed={41} className="inset-x-0 top-0 h-[36rem]" />
      <p className="text-xs font-bold uppercase tracking-[0.22em] text-amber">Error · Dropped note</p>
      <h1 className="mt-5 font-display text-[clamp(3rem,11vw,7rem)] uppercase leading-[0.95]">
        This page <span className="gold">didn&apos;t load.</span>
      </h1>
      <p className="mx-auto mt-6 max-w-md text-lg text-white/70">
        Something went wrong on our side. Try again in a moment. Riffover itself keeps working without this site.
      </p>
      <div className="mx-auto mt-12 flex w-full max-w-xs flex-col items-stretch gap-3 sm:w-auto sm:max-w-none sm:flex-row sm:items-center sm:justify-center">
        <button type="button" onClick={() => retry()} className="btn btn-primary btn-lg">
          Try again
        </button>
        <Button href="/" variant="ghost" size="lg">
          Back to the stage
        </Button>
      </div>
    </section>
  );
}
