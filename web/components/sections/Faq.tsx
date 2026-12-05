import { type HeadingLevel, SectionHeading } from "@/components/ui";
import { costAnswerFree, costQuestion, faqs as allFaqs } from "@/lib/content";
import { JsonLd, faqPage } from "@/lib/jsonld";
import { payWhatYouWant } from "@/lib/server/price";

export default function Faq({ as = "h2" }: { as?: HeadingLevel }) {
  // With paying switched off, the cost answer says free instead of describing a slider that isn't there.
  const faqs = payWhatYouWant() ? allFaqs : allFaqs.map((f) => (f.q === costQuestion ? { ...f, a: costAnswerFree } : f));
  return (
    <section id="faq" className="bg-paper px-5 py-24 text-neutral-950 sm:py-32">
      <SectionHeading as={as} tone="light" eyebrow="Roadie notes" title="Questions" />
      <div className="mx-auto mt-14 max-w-3xl divide-y divide-neutral-300 border-y border-neutral-300">
        {faqs.map((f) => (
          <details key={f.q} className="group">
            <summary className="flex cursor-pointer items-center justify-between gap-6 py-6 text-left text-lg font-bold tracking-tight transition-colors hover:text-neutral-600">
              {f.q}
              <span className="cut-sm grid size-8 shrink-0 place-items-center border border-neutral-300 text-xl leading-none transition-colors group-hover:border-neutral-950 group-open:border-neutral-950 group-open:bg-neutral-950 group-open:text-paper">
                <span className="faq-icon block transition-transform duration-300">+</span>
              </span>
            </summary>
            <p className="max-w-2xl pb-6 leading-relaxed text-neutral-600">{f.a}</p>
          </details>
        ))}
      </div>
      <JsonLd data={[faqPage(faqs)]} />
    </section>
  );
}
