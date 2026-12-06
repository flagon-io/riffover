import Link from "next/link";
import { pageMetadata } from "@/lib/meta";
import { site } from "@/lib/site";
import { HeroBackdrop } from "@/components/PageHero";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/fair-play",
  title: "Fair play",
  description: "The rules for Riffover leaderboards: play it yourself, on the controller you name. How runs are checked, what gets a run held for review, and how to appeal.",
  image: "/opengraph-image",
});

const sections = [
  {
    title: "The rules",
    body: [
      "Play it yourself. Every input has to be a press you made, on a real controller or keyboard, while the song played.",
      "No macros, scripts, bots, input replays or pre-timed inputs. No tools that change the song's speed, the chart or the judging.",
      "One controller per run. A run records the controller it was played on (guitar, drums, keyboard, gamepad), and boards can be filtered by it; switching mid-song marks the run as mixed.",
      "Unusual setups (adaptive controllers, custom builds, accessibility tools) are welcome. If yours might look odd to a reviewer, tell us before it matters, so we can note it on your account.",
      "One account per person, and a username and profile that aren't hateful, sexual, impersonating someone, or advertising.",
    ],
  },
  {
    title: "How runs are checked",
    body: [
      "The game never sends a score. It sends the run's inputs and the chart's fingerprint, and the server plays the chart back with the same judge the game uses. That number is the score.",
      "Only charts the server knows count on boards: the catalog and Explore charts a reviewer has ranked. Charts you learned or imported are yours alone: they count on your profile as personal bests, unranked.",
      "Runs that look machine-made are held off the boards until a person reviews them: timing that's tighter than people play, presses landing exactly on notes too often, press rates past what hands do, or a run that doesn't match the song's length.",
      "Held runs still show on your own profile, marked as held. The top runs keep their full input record so a reviewer can watch them back.",
    ],
  },
  {
    title: "Reporting a run",
    body: [
      "Signed-in players can report any run on a board or profile, with a reason. A report puts the run in front of a reviewer; it doesn't hide it by itself.",
      "Please don't report runs just because they're good. Reviewers look at the inputs, and great players are why boards exist.",
    ],
  },
  {
    title: "What happens to a run that breaks the rules",
    body: [
      "It's removed from the boards and your profile. Repeat or deliberate cheating loses leaderboard access for the account.",
      "Removing a run never touches your scores in the game: what you play offline stays yours.",
    ],
  },
] as const;

export default function FairPlay() {
  return (
    <section className="relative isolate overflow-hidden bg-ink px-5 pt-24 pb-24 sm:pt-32">
      <HeroBackdrop glow="scores" intensity={0.8} base="ink" seed={29} className="inset-x-0 top-0 h-[32rem]" />
      <div className="relative mx-auto max-w-4xl">
        <p className="eyebrow text-amber">Leaderboards · Verified scores</p>
        <h1 className="mt-3 font-display text-5xl leading-[0.95] uppercase sm:text-7xl">Fair play</h1>
        <p className="mt-6 max-w-3xl border-t border-white/10 pt-6 text-lg text-white/75">
          A leaderboard is only worth climbing if everyone on it played the song. These are the rules for every board on Riffover, and how we check them.
        </p>
        <div className="mt-16 space-y-12">
          {sections.map((s) => (
            <article key={s.title}>
              <h2 className="border-b border-white/10 pb-3 font-display text-3xl uppercase">{s.title}</h2>
              <ul className="mt-5 space-y-3 text-white/80">
                {s.body.map((b) => (
                  <li key={b} className="flex gap-3 leading-relaxed">
                    <span className="mt-2.5 size-1.5 shrink-0 bg-amber" aria-hidden="true" />
                    {b}
                  </li>
                ))}
              </ul>
            </article>
          ))}
          <article id="appeals" className="cut-lg cut-flush-tl border-l-2 border-amber bg-amber/5 py-6 pr-6 pl-6">
            <p className="eyebrow text-amber">Think we got it wrong?</p>
            <h2 className="mt-2 font-display text-3xl uppercase">Appeals</h2>
            <p className="mt-4 leading-relaxed text-white/80">
              Checks are automatic and reviewers are human, so mistakes happen. If a run of yours was held or removed and you played it fairly, email{" "}
              <a href={`mailto:${site.company.email}`} className="font-bold text-amber underline-offset-4 hover:underline">
                {site.company.email}
              </a>{" "}
              with your username and the song. A different reviewer looks at the run&apos;s inputs again. A video of you playing it helps, and is never required.
            </p>
          </article>
        </div>
        <p className="mt-14 flex gap-6">
          <Link href="/leaderboards" className="eyebrow text-[12px] text-amber hover:text-amber-hot">
            ← Leaderboards
          </Link>
          <Link href="/docs/accounts-and-scores" className="eyebrow text-[12px] text-amber hover:text-amber-hot">
            How verified scores work →
          </Link>
        </p>
      </div>
    </section>
  );
}
