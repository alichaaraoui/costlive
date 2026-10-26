/** Sample cost data is labeled SAMPLE everywhere it shows (CLAUDE.md rule 8). */
export function SampleBadge({ compact = false }: { compact?: boolean }) {
  return (
    <span
      title="Costs come from an illustrative sample library, not a licensed cost database."
      className="inline-flex h-6 shrink-0 items-center rounded-md border border-warn-border bg-warn-wash px-2 text-[11px] font-semibold tracking-[0.06em] text-warn uppercase"
    >
      {compact ? 'Sample' : 'Sample data'}
    </span>
  )
}
