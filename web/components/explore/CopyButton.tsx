"use client";

import { Check, Copy } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/shadcn/button";
import { cn } from "@/lib/utils";

/** Copies text (the attribution line, a share code) to the clipboard, and says so for screen readers too. */
export default function CopyButton({
  text,
  label = "Copy",
  announce = "Attribution copied to the clipboard",
  className,
}: {
  text: string;
  label?: string;
  announce?: string;
  className?: string;
}) {
  const [copied, setCopied] = useState(false);
  return (
    <Button
      type="button"
      variant="outline"
      size="sm"
      onClick={async () => {
        try {
          await navigator.clipboard.writeText(text);
          setCopied(true);
          setTimeout(() => setCopied(false), 2000);
        } catch {
          setCopied(false);
        }
      }}
      className={cn(
        "h-8 gap-1.5 border-white/20 bg-transparent font-mono text-[10px] font-semibold tracking-[0.16em] text-white uppercase hover:border-amber hover:bg-white/5 hover:text-white",
        copied && "border-lane-green text-lane-green hover:border-lane-green hover:text-lane-green",
        className,
      )}
    >
      {copied ? <Check aria-hidden="true" /> : <Copy aria-hidden="true" />}
      {copied ? "Copied" : label}
      <span className="sr-only" aria-live="polite">
        {copied ? announce : ""}
      </span>
    </Button>
  );
}
