// One icon set (lucide, 1.5px stroke) for the whole app. Older call sites use these names.
import {
  ArrowDown,
  ArrowUp,
  ChevronRight,
  CircleAlert,
  ExternalLink,
  Info,
  LoaderCircle,
  MousePointer2,
  Plus,
  RotateCw,
  Search,
  Settings2,
  Tag,
  Trash2,
  X,
  type LucideProps,
} from 'lucide-react'

type IconProps = Omit<LucideProps, 'ref'>

const base = (Icon: React.ComponentType<LucideProps>) =>
  function AppIcon({ size = 16, strokeWidth = 1.6, ...p }: IconProps) {
    return <Icon size={size} strokeWidth={strokeWidth} aria-hidden="true" focusable="false" {...p} />
  }

export const GearIcon = base(Settings2)
export const TagIcon = base(Tag)
export const CursorIcon = base(MousePointer2)
export const AlertIcon = base(CircleAlert)
export const InfoIcon = base(Info)
export const CloseIcon = base(X)
export const ChevronIcon = base(ChevronRight)
export const ExternalIcon = base(ExternalLink)
export const RefreshIcon = base(RotateCw)
export const ArrowUpIcon = base(ArrowUp)
export const ArrowDownIcon = base(ArrowDown)
export const PlusIcon = base(Plus)
export const TrashIcon = base(Trash2)
export const SearchIcon = base(Search)

export function SpinnerIcon({ className = '', size = 16, ...p }: IconProps) {
  return <LoaderCircle size={size} strokeWidth={1.8} aria-hidden="true" className={`animate-spin-slow ${className}`} {...p} />
}

/** CostLive mark: a section line over a baseline, in the accent. */
export function LogoMark({ size = 22 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 32 32" aria-hidden="true" focusable="false">
      <rect x="1" y="1" width="30" height="30" rx="6" fill="none" stroke="var(--ink)" strokeWidth="1.5" />
      <path d="M8 23h16M9 19.5l5-6 4 3.5 5.5-7" fill="none" stroke="var(--ink)" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  )
}
