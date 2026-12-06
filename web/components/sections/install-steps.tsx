import type { ReactNode } from "react";

/**
 * The three install steps, written once: the download page's AFTER YOU DOWNLOAD section and the install window
 * that opens after a download click (InstallGuide.tsx) both show these. `kind` picks the first step's wording:
 * the installer, the portable zip, or both (the page's section, for whichever you got).
 */
export type DownloadKind = "installer" | "zip" | "any";

const b = (text: string) => <b className="text-white">{text}</b>;

export function installSteps(kind: DownloadKind): { title: string; body: ReactNode }[] {
  const smartScreen = (
    <>
      It&apos;s unsigned, so Windows SmartScreen may say &ldquo;Windows protected your PC&rdquo;. Choose {b("More info")}, then {b("Run anyway")}.
    </>
  );
  const first =
    kind === "zip"
      ? {
          title: "Unzip it",
          body: <>Unzip the folder anywhere, then run Riffover from it. Nothing to install. {smartScreen}</>,
        }
      : {
          title: "Run the installer",
          body: (
            <>
              {smartScreen}
              {kind === "any" && " The portable zip needs no installing: unzip it anywhere."}
            </>
          ),
        };
  return [
    first,
    {
      title: "Play a song",
      body: "In any app that shows up in Windows' media controls with a song position. Desktop players work best; browser players are hit or miss.",
    },
    {
      title: "Open Riffover",
      body: "Play on your keyboard or a guitar controller. The installed game shows UPDATE on its menu when a newer build is out, and your songs, scores and settings stay through updates.",
    },
  ];
}
