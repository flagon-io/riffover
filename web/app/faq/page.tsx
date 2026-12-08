import Faq from "@/components/sections/Faq";
import Related from "@/components/sections/Related";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/faq",
  title: "FAQ",
  description: "What makes Riffover different, playing with friends on one PC or online, who can join your room, which music apps work, what happens to your audio, accounts, guitars and drum kits, and timing.",
});

export default function FaqPage() {
  return (
    <>
      <Faq as="h1" />
      <Related
        links={[
          { href: "/docs/importing-charts", title: "Import charts", line: "Point Riffover at the song folders you already have." },
          { href: "/docs/works-without-riffover", title: "Works without us", line: "What keeps working if Riffover's servers go away: everything you need to play." },
          { href: "/shop/guitars", title: "Guitars", line: "Which controllers work out of the box, and which need a quick bind." },
        ]}
      />
    </>
  );
}
