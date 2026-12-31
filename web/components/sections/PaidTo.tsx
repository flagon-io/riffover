import { site } from "@/lib/site";

/** Who a tip goes to, wherever one can be started: the account is Flagon's, so checkout and card statements name it. */
export default function PaidTo({ className = "" }: { className?: string }) {
  return (
    <p className={`text-xs leading-relaxed text-white/60 ${className}`}>
      Riffover is a product of{" "}
      <a href={site.company.url} rel="noopener" className="whitespace-nowrap underline underline-offset-4 hover:text-white">
        {site.company.name}
      </a>
      , the name you&apos;ll see at checkout and on your card statement.
    </p>
  );
}
