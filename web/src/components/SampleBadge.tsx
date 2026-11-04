/**
 * Sample cost data note (CLAUDE.md rule 8). v3 says it once per surface in quiet grey words
 * (the sidebar footer, the embedded pane, reports, the shared view), not as a badge on every
 * number.
 */
export function SampleBadge({ compact = false, label }: { compact?: boolean; label?: string }) {
  return (
    <span
      title="Costs come from an illustrative sample library, not a licensed cost database."
      className="shrink-0 text-[12px] text-muted"
    >
      {label ?? (compact ? 'Sample rates' : 'Sample rates, not a licensed cost database')}
    </span>
  )
}
