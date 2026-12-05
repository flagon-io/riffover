const styles = {
  uploading: "bg-white/10 text-white/60",
  pending: "bg-amber/10 text-amber",
  approved: "bg-lane-green/15 text-lane-green",
  rejected: "bg-lane-red/15 text-lane-red",
} as const;

const labels = { uploading: "Uploading", pending: "Waiting for review", approved: "Listed", rejected: "Not accepted" } as const;

export default function StatusBadge({ status }: { status: keyof typeof styles }) {
  return <span className={`inline-flex whitespace-nowrap rounded-full px-2.5 py-1 text-[11px] font-bold uppercase tracking-[0.12em] ${styles[status]}`}>{labels[status]}</span>;
}
