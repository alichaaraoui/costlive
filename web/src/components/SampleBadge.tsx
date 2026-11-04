/** Sample cost data is labeled SAMPLE everywhere it shows (CLAUDE.md rule 8). */
export function SampleBadge({ compact = false, label }: { compact?: boolean; label?: string }) {
  return (
    <span
      title="Costs come from an illustrative sample library, not a licensed cost database."
      className="inline-flex h-[22px] shrink-0 items-center rounded-[5px] border border-dashed border-rule-strong px-1.5 text-[10px] font-semibold tracking-[0.1em] text-muted uppercase"
    >
      {label ?? (compact ? 'Sample' : 'Sample data')}
    </span>
  )
}
