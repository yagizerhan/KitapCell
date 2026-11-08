import type { ButtonHTMLAttributes, ReactNode } from 'react'

type Variant = 'primary' | 'secondary' | 'ghost'

const variants: Record<Variant, string> = {
  primary: 'bg-accent text-white font-semibold hover:brightness-110',
  secondary: 'bg-surface text-ink border border-line-strong font-medium hover:bg-subtle',
  ghost: 'bg-transparent text-ink-2 hover:bg-subtle',
}

export function Button({
  variant = 'secondary', className = '', ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant }) {
  return (
    <button
      type="button"
      {...props}
      className={`inline-flex h-11 items-center justify-center gap-2 rounded-[10px] px-4 text-sm transition disabled:opacity-50 ${variants[variant]} ${className}`}
    />
  )
}

export function Card({ children, className = '' }: { children: ReactNode; className?: string }) {
  return <section className={`rounded-[14px] border border-line bg-surface ${className}`}>{children}</section>
}

type Tone = 'ok' | 'warn' | 'neutral' | 'accent'

const tones: Record<Tone, string> = {
  ok: 'bg-ok-soft text-ok',
  warn: 'bg-warn-soft text-warn',
  neutral: 'bg-subtle text-ink-2',
  accent: 'bg-accent-soft text-accent-ink',
}

/** Durum rozeti: renk tek başına anlam taşımaz, hep metinle birlikte. */
export function Pill({ tone, children, dot = true }: { tone: Tone; children: ReactNode; dot?: boolean }) {
  return (
    <span className={`inline-flex h-[22px] items-center gap-1.5 rounded-full px-2 text-xs font-semibold ${tones[tone]}`}>
      {dot && <span aria-hidden className="size-1.5 rounded-full bg-current" />}
      {children}
    </span>
  )
}

const coverColors = ['#6B2737', '#1F3A5F', '#2F4F3E', '#7A4E2D', '#3E3A6D', '#8A5A12', '#4A5A63', '#245B63', '#5B3A5E', '#3B5B2E', '#2C4A6E', '#6A3B2A']

function hash(s: string): number {
  let h = 0
  for (const ch of s) h = (h * 31 + ch.codePointAt(0)!) | 0
  return Math.abs(h)
}

/** Kapak görseli yoksa adı ve yazarıyla üretilen düz renkli kapak. */
export function BookCover({ title, author, size = 'md', src }: { title: string; author?: string; size?: 'sm' | 'md' | 'lg'; src?: string | null }) {
  if (src) {
    return (
      <img
        src={src}
        alt=""
        loading="lazy"
        className="aspect-[2/3] w-full rounded-md bg-subtle object-cover shadow-[0_1px_2px_rgba(20,24,30,.12),0_6px_16px_rgba(20,24,30,.10)]"
      />
    )
  }
  const bg = coverColors[hash(title) % coverColors.length]
  const text = size === 'lg' ? 'text-[28px]' : size === 'sm' ? 'text-xs' : 'text-[17px]'
  return (
    <div
      aria-hidden
      className="flex aspect-[2/3] flex-col justify-between rounded-md p-3.5 text-[#F5F3EE] shadow-[0_1px_2px_rgba(20,24,30,.12),0_6px_16px_rgba(20,24,30,.10)]"
      style={{ background: bg }}
    >
      <span className={`font-serif font-semibold leading-tight ${text}`}>{title}</span>
      {author && size !== 'sm' && <span className="text-[11px] uppercase tracking-[.06em] opacity-85">{author}</span>}
    </div>
  )
}

export function PageTitle({ children, sub }: { children: ReactNode; sub?: ReactNode }) {
  return (
    <div>
      <h1 className="m-0 text-[28px] font-bold tracking-[-0.01em]">{children}</h1>
      {sub && <p className="mt-1 text-sm text-muted">{sub}</p>}
    </div>
  )
}

export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label className="flex flex-col gap-1.5 text-[13px] font-medium text-ink-2">
      {label}
      {children}
    </label>
  )
}

export const inputClass =
  'h-12 rounded-[10px] border border-line-strong bg-surface px-3.5 text-base text-ink outline-none focus:border-accent'
