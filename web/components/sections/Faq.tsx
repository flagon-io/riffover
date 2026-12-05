import { type HeadingLevel, SectionHeading } from "@/components/ui";
import { faqs } from "@/lib/content";

export default function Faq({ as = "h2" }: { as?: HeadingLevel }) {
  const jsonLd = {
    "@context": "https://schema.org",
    "@type": "FAQPage",
    mainEntity: faqs.map((f) => ({
      "@type": "Question",
      name: f.q,
      acceptedAnswer: { "@type": "Answer", text: f.a },
    })),
  };

  return (
    <section id="faq" className="bg-paper px-5 py-24 text-neutral-950 sm:py-32">
      <SectionHeading as={as} tone="light" eyebrow="Roadie notes" title="Questions" />
      <div className="mx-auto mt-14 max-w-3xl divide-y divide-neutral-300 border-y border-neutral-300">
        {faqs.map((f) => (
          <details key={f.q} className="group">
            <summary className="flex cursor-pointer items-center justify-between gap-6 py-6 text-left text-lg font-bold tracking-tight transition-colors hover:text-neutral-600">
              {f.q}
              <span className="faq-icon grid size-8 shrink-0 place-items-center rounded-full border border-neutral-300 text-xl leading-none transition-transform duration-300 group-hover:border-neutral-950">
                +
              </span>
            </summary>
            <p className="max-w-2xl pb-6 leading-relaxed text-neutral-600">{f.a}</p>
          </details>
        ))}
      </div>
      <script
        type="application/ld+json"
        dangerouslySetInnerHTML={{ __html: JSON.stringify(jsonLd).replace(/</g, "\\u003c") }}
      />
    </section>
  );
}
