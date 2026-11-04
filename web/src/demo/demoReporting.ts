// Demo-mode stand-ins for the M10 endpoints (spec 04 §7–9): library versions, rate import,
// milestone comparison, exports and the heatmap. Everything is computed from the live demo
// estimate so the numbers stay consistent with the rest of the dashboard.
import type { DownloadedFile } from '../api/client'
import type {
  ComparedEstimate,
  CostItemDto,
  DivisionComparison,
  LibraryVersionDto,
  MilestoneComparison,
  MilestoneDto,
  RateImportPreview,
  RateImportRow,
} from '../types/api'
import type { EstimateDto, HeatmapDto } from '../types/contracts'

/** A library version plus the factor the demo applies to unit rates when it is pinned. */
export interface DemoVersion extends LibraryVersionDto {
  rateFactor: number
}

const SAMPLE_LIB = { id: 'lib-sample', name: 'Sample Library 2026' }
export const FIRM_LIB = { id: 'lib-firm', name: 'Demo Firm rates' }

export function demoSampleVersions(): DemoVersion[] {
  const v = (version: number, note: string, date: string, items: number, rateFactor: number): DemoVersion => ({
    id: `libv-${version}`,
    libraryId: SAMPLE_LIB.id,
    libraryName: SAMPLE_LIB.name,
    version,
    label: `${SAMPLE_LIB.name} · v${version}`,
    costIndexDate: date,
    sourceNote: note,
    itemCount: items,
    createdAt: `${date}T09:00:00Z`,
    createdBy: null,
    isPinned: version === 3,
    isLatest: version === 3,
    isSample: true,
    rateFactor,
  })
  return [v(3, 'Q4 2026 update', '2026-10-01', 214, 1), v(2, 'Q2 2026 update', '2026-04-01', 208, 0.985), v(1, 'Initial sample library', '2026-01-05', 196, 0.97)]
}

/** The DTO without the demo-only factor, with pinned/latest worked out. */
export function versionDtos(versions: readonly DemoVersion[], pinnedId: string): LibraryVersionDto[] {
  const latest = new Map<string, number>()
  for (const v of versions) latest.set(v.libraryId, Math.max(latest.get(v.libraryId) ?? 0, v.version))
  const pinnedLib = versions.find((v) => v.id === pinnedId)?.libraryId
  return [...versions]
    .sort((a, b) => (a.libraryId === b.libraryId ? b.version - a.version : a.libraryId === pinnedLib ? -1 : b.libraryId === pinnedLib ? 1 : 0))
    .map(({ rateFactor: _f, ...v }) => ({ ...v, isPinned: v.id === pinnedId, isLatest: v.version === latest.get(v.libraryId) }))
}

/**
 * A plausible preview for whatever file was uploaded: four rates up 3–6%, one new item, one
 * warning. A file name containing "error" adds an invalid row, to show the blocked path.
 */
export function demoImportPreview(
  importId: string,
  fileName: string,
  mode: 'replace' | 'merge',
  costIndexDate: string,
  items: readonly CostItemDto[],
  firm: { exists: boolean; nextVersion: number },
): RateImportPreview {
  const base = items.filter((i) => i.unit !== 'GSF').slice(0, 40)
  const bumped = new Map(base.filter((_, i) => i % 9 === 2).slice(0, 4).map((i, k) => [i.code, Math.round(i.rate * (1.03 + k * 0.01) * 100) / 100]))
  const rows: RateImportRow[] = base.map((i, k) => {
    const rate = bumped.get(i.code) ?? i.rate
    return {
      row: k + 5,
      code: i.code,
      uniformat: i.uniformat,
      description: i.description,
      unit: i.unit,
      rate,
      wasteFactor: i.wasteFactor,
      carbonFactor: i.carbonFactor ?? null,
      status: rate === i.rate ? 'unchanged' : 'changed',
      oldRate: i.rate,
      issues: [],
    }
  })
  const added: RateImportRow = {
    row: rows.length + 5,
    code: 'C3010.90',
    uniformat: 'C3010',
    description: 'Acoustic wall panel, fabric wrapped',
    unit: 'SF',
    rate: 24.5,
    wasteFactor: 0.05,
    status: 'added',
    issues: [{ row: rows.length + 5, column: 'uniformat', severity: 'warning', message: 'UniFormat C3010 taken from the code' }],
  }
  rows.push(added)
  if (/error/i.test(fileName)) {
    const r = rows.length + 5
    rows.push({
      row: r,
      code: 'B2010.99',
      description: 'Rainscreen panel',
      unit: 'bags',
      rate: null,
      status: 'invalid',
      issues: [
        { row: r, column: 'unit', severity: 'error', message: 'Unknown unit "bags" (use SF, CY, LF, EA or GSF)' },
        { row: r, column: 'rate', severity: 'error', message: '"twelve" is not a number' },
      ],
    })
  }
  const issues = rows.flatMap((r) => r.issues)
  const errorCount = issues.filter((i) => i.severity === 'error').length
  return {
    importId,
    libraryId: SAMPLE_LIB.id,
    targetLibraryId: firm.exists ? FIRM_LIB.id : null,
    targetLibraryName: firm.exists ? FIRM_LIB.name : `Your firm’s own copy of ${SAMPLE_LIB.name}`,
    baseVersion: firm.exists ? firm.nextVersion - 1 : 3,
    newVersion: firm.nextVersion,
    fileName,
    mode,
    costIndexDate,
    sourceNote: `Imported from ${fileName}`,
    rows: rows.length,
    added: 1,
    changed: rows.filter((r) => r.status === 'changed').length,
    unchanged: rows.filter((r) => r.status === 'unchanged').length,
    removed: 0,
    errorCount,
    warningCount: issues.length - errorCount,
    canCommit: errorCount === 0,
    items: rows,
    removedItems: [],
    issues,
  }
}

const r2 = (n: number) => Math.round(n * 100) / 100

/** Divisions and markups of a milestone, scaled from the live estimate (the demo has no frozen payloads). */
function sideOf(cur: EstimateDto, m: MilestoneDto | null) {
  if (!m) return { total: cur.totalCost, divisions: cur.divisions.map((d) => ({ d, total: d.total, lines: d.lines.map((l) => ({ l, total: l.total, qty: l.quantity })) })), markups: cur.markups }
  const f = cur.totalCost > 0 ? m.totalCost / cur.totalCost : 1
  const divisions = cur.divisions.map((d, i) => {
    const wobble = 1 + ((i % 4) - 1.5) * 0.012
    const lines = d.lines.map((l) => ({ l, total: r2(l.total * f * wobble), qty: r2(l.quantity * f * wobble) }))
    return { d, total: r2(lines.reduce((s, x) => s + x.total, 0)), lines }
  })
  const direct = r2(divisions.reduce((s, x) => s + x.total, 0))
  const markupTotal = m.totalCost - direct
  const curMarkups = cur.markups.reduce((s, x) => s + x.amount, 0) || 1
  const markups = cur.markups.map((x) => ({ ...x, amount: r2((x.amount / curMarkups) * markupTotal) }))
  return { total: m.totalCost, divisions, markups }
}

export function demoCompare(cur: EstimateDto, a: MilestoneDto | null, b: MilestoneDto | null): MilestoneComparison {
  const side = (m: MilestoneDto | null): ComparedEstimate =>
    m
      ? { id: m.id, name: m.name, stage: m.stage, revision: m.revision, totalCost: m.totalCost, costPerSf: m.costPerSf, at: m.frozenAt }
      : { id: 'current', name: 'Current estimate', stage: cur.range?.stage ?? 'SchematicDesign', revision: cur.revision, totalCost: cur.totalCost, costPerSf: cur.costPerSf, at: cur.computedAt }
  const sa = sideOf(cur, a)
  const sb = sideOf(cur, b)
  const divisions: DivisionComparison[] = sa.divisions.map((x, i) => {
    const y = sb.divisions[i]!
    return {
      code: x.d.code,
      name: x.d.name,
      a: x.total,
      b: y.total,
      delta: r2(y.total - x.total),
      lines: x.lines
        .map((lx, k) => {
          const ly = y.lines[k]!
          return { costItemCode: lx.l.costItemCode, description: lx.l.description, unit: lx.l.unit, quantityA: lx.qty, quantityB: ly.qty, a: lx.total, b: ly.total, delta: r2(ly.total - lx.total) }
        })
        .sort((p, q) => Math.abs(q.delta) - Math.abs(p.delta)),
    }
  })
  const directDelta = r2(divisions.reduce((s, d) => s + d.delta, 0))
  const markups = sa.markups.map((m, i) => ({ name: m.name, a: m.amount, b: sb.markups[i]!.amount, delta: r2(sb.markups[i]!.amount - m.amount) }))
  return { a: side(a), b: side(b), directDelta, totalDelta: r2(sb.total - sa.total), divisions, markups }
}

const HEAT_COLORS = ['#FFFFB2', '#FECC5C', '#FD8D3C', '#F03B20', '#BD0026']

/** Spec 02 §16.2 on the demo estimate: element values in five equal-rank buckets, cheapest first. */
export function demoHeatmap(projectId: string, metric: string, e: EstimateDto): HeatmapDto {
  const values: { id: number; v: number }[] = []
  for (const d of e.divisions)
    for (const l of d.lines) {
      if (l.isAllowance || l.elementIds.length === 0) continue
      const v = metric === 'costPerSf' ? (l.unit === 'SF' ? l.unitRate : null) : r2(l.total / l.elementIds.length)
      if (v == null) continue
      for (const id of l.elementIds) values.push({ id, v })
    }
  values.sort((a, b) => a.v - b.v || a.id - b.id)
  const n = values.length
  const buckets = HEAT_COLORS.map((color) => ({ color, from: 0, to: 0, elementIds: [] as number[] }))
  let firstRank = 0
  values.forEach((x, i) => {
    if (i > 0 && x.v !== values[i - 1]!.v) firstRank = i
    const b = buckets[Math.floor((firstRank * 5) / n)]!
    if (b.elementIds.length === 0) b.from = x.v
    b.to = x.v
    b.elementIds.push(x.id)
  })
  return { projectId, metric, buckets: buckets.filter((b) => b.elementIds.length > 0) }
}

// Files ----------------------------------------------------------------------------------------

const ascii = (s: string) => s.replace(/[·–—]/g, '-').replace(/[’]/g, "'").replace(/[^\x20-\x7e]/g, '')
const money = (n: number) => `${n < 0 ? '-' : ''}$${Math.abs(n).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`

/** One-page text PDF (Helvetica), enough for demo mode's "download" without a server. */
function textPdf(lines: string[]): Blob {
  const esc = (s: string) => ascii(s).replace(/\\/g, '\\\\').replace(/\(/g, '\\(').replace(/\)/g, '\\)')
  const body = `BT /F1 10 Tf 50 750 Td 14 TL ${lines.map((l) => `(${esc(l)}) Tj T*`).join(' ')} ET`
  const objects = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
    `<< /Length ${body.length} >>\nstream\n${body}\nendstream`,
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
  ]
  let out = '%PDF-1.4\n'
  const offsets: number[] = []
  objects.forEach((o, i) => {
    offsets.push(out.length)
    out += `${i + 1} 0 obj\n${o}\nendobj\n`
  })
  const xref = out.length
  out += `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n${offsets.map((o) => `${String(o).padStart(10, '0')} 00000 n \n`).join('')}`
  out += `trailer\n<< /Size ${objects.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`
  return new Blob([out], { type: 'application/pdf' })
}

const csvCell = (v: string | number | null | undefined) => {
  const s = v == null ? '' : String(v)
  return /[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s
}
const csv = (rows: (string | number | null | undefined)[][]) => new Blob([rows.map((r) => r.map(csvCell).join(',')).join('\n') + '\n'], { type: 'text/csv' })

/**
 * Demo export: a text PDF or a CSV (the real API returns a QuestPDF document and an .xlsx
 * workbook; demo mode has no server to build them).
 */
export function demoExport(projectName: string, title: string, e: EstimateDto, format: 'pdf' | 'xlsx'): DownloadedFile {
  const stem = `${projectName.toLowerCase().replace(/[^a-z0-9]+/g, '-')}-${title.toLowerCase().replace(/[^a-z0-9]+/g, '-')}-demo`
  if (format === 'xlsx') {
    const rows: (string | number | null)[][] = [
      [`${projectName} - ${title} - rev ${e.revision}`],
      ['SAMPLE DATA (demo mode): illustrative rates, not for pricing real work'],
      [],
      ['Division', 'Code', 'Description', 'Quantity', 'Unit', 'Unit rate', 'Total'],
    ]
    for (const d of e.divisions) for (const l of d.lines) rows.push([d.code, l.costItemCode, l.description, l.quantity, l.unit, l.unitRate, l.total])
    rows.push([], ['', '', 'Direct cost', '', '', '', e.directCost])
    for (const m of e.markups) rows.push(['', '', m.name, '', '', m.percent, m.amount])
    rows.push(['', '', 'Total cost', '', '', '', e.totalCost])
    return { blob: csv(rows), fileName: `${stem}.csv` }
  }
  const lines = [
    `COSTLIVE ESTIMATE - ${projectName}`,
    `${title} - revision ${e.revision} - ${e.libraryName ?? ''}`,
    'SAMPLE DATA (demo mode): illustrative rates, not for pricing real work',
    '',
    `Total ${money(e.totalCost)}   Cost per SF ${e.costPerSf != null ? money(e.costPerSf) : '-'}`,
    '',
    ...e.divisions.map((d) => `${d.code}  ${d.name}  ${money(d.total)}`),
    '',
    `Direct cost  ${money(e.directCost)}`,
    ...e.markups.map((m) => `${m.name} (${(m.percent * 100).toFixed(1)}%)  ${money(m.amount)}`),
    `Total  ${money(e.totalCost)}`,
  ]
  return { blob: textPdf(lines), fileName: `${stem}.pdf` }
}

export function demoTemplate(items: readonly CostItemDto[]): DownloadedFile {
  const rows: (string | number | null | undefined)[][] = [
    ['Code', 'UniFormat', 'Description', 'Unit', 'Rate', 'Waste', 'Carbon (kgCO2e/unit)', 'Notes'],
    ...items.map((i) => [i.code, i.uniformat, i.description, i.unit, i.rate, i.wasteFactor, i.carbonFactor, 'SAMPLE']),
  ]
  return { blob: csv(rows), fileName: 'costlive-rates-sample-library-2026-v3-demo.csv' }
}
