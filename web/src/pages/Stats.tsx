import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { coverUrl } from '../api/client'
import { useStats } from '../api/hooks'
import type { CountItem, ReadingStats } from '../api/types'
import { BookCover, Card, PageTitle } from '../components/ui'

const monthNames = ['Oca', 'Şub', 'Mar', 'Nis', 'May', 'Haz', 'Tem', 'Ağu', 'Eyl', 'Eki', 'Kas', 'Ara']
const nf = new Intl.NumberFormat('tr-TR')
const thisYear = new Date().getFullYear()

/**
 * Okuma istatistikleri: yıl seçilir (ya da bütün zamanlar). Tek seri grafikler tek renk (vurgu rengi);
 * değerler metin renginde, her çubuğun üstünde fareyle açılan ipucu.
 */
export function Stats() {
  const [year, setYear] = useState<number | null>(thisYear)
  const stats = useStats(year)
  const s = stats.data

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-end gap-3">
        <PageTitle sub="Bitirdiğin kitaplardan hesaplanır; yeniden okumalar da sayılır.">İstatistiklerim</PageTitle>
        <div role="tablist" aria-label="Yıl" className="ml-auto flex flex-wrap gap-1.5">
          {[...new Set([thisYear, ...(s?.years ?? [])])].sort((a, b) => b - a).map((y) => (
            <YearTab key={y} active={year === y} onClick={() => setYear(y)}>{y}</YearTab>
          ))}
          <YearTab active={year === null} onClick={() => setYear(null)}>Bütün zamanlar</YearTab>
        </div>
      </div>

      {stats.isError && <p className="text-warn">İstatistik yüklenemedi.</p>}
      {s && (
        <>
          <div className="grid grid-cols-[repeat(auto-fill,minmax(160px,1fr))] gap-3">
            <Tile label="Kitap" value={nf.format(s.books)} />
            <Tile label="Sayfa" value={nf.format(s.pages)} />
            <Tile label="Ortalama puan" value={s.avgRating ? `★ ${s.avgRating.toLocaleString('tr-TR', { maximumFractionDigits: 1 })}` : '—'} />
            <Tile label="Okuma süresi" value={s.readingMinutes >= 60 ? `${Math.floor(s.readingMinutes / 60)} sa ${s.readingMinutes % 60} dk` : `${s.readingMinutes} dk`} hint="E-kitap okuyucuda" />
            <Tile label="Okuma serisi" value={`${s.streakDays} gün`} hint={`En uzun: ${s.longestStreak} gün`} />
            <Tile label="Bitirme süresi" value={s.avgDaysToFinish !== null ? `${nf.format(Math.round(s.avgDaysToFinish))} gün` : '—'} hint="ortalama" />
            <Tile label="Yeniden okuma" value={nf.format(s.rereads)} />
            <Tile label="Yarım bırakılan" value={nf.format(s.abandoned)} />
          </div>

          {s.books === 0 && (
            <p className="m-0 text-sm text-muted">Bu dönemde bitirilen kitap yok. Kitap sayfasında “Okudum” deyince ya da <Link to="/kitapligim/ice-aktar">Goodreads'ten aktarınca</Link> burası dolar.</p>
          )}

          {s.books > 0 && (
            <div className="grid grid-cols-[repeat(auto-fit,minmax(320px,1fr))] gap-4">
              {year !== null && <MonthChart s={s} />}
              <BarList title="Kategoriler" items={s.categories} />
              <BarList title="En çok okuduğun yazarlar" items={s.authors} link />
              <BarList title="Verdiğin puanlar" items={s.ratings.map((r) => ({ ...r, name: `★ ${r.name}` }))} keepZero />
              {s.formats.length > 1 && <BarList title="Biçim" items={s.formats} />}
              {s.languages.length > 1 && <BarList title="Dil" items={s.languages.map((l) => ({ ...l, name: l.name === 'tr' ? 'Türkçe' : l.name }))} />}
              {(s.longest || s.shortest) && (
                <Card className="flex flex-col gap-3 p-5">
                  <h2 className="m-0 text-base font-semibold">Uçlar</h2>
                  <div className="flex gap-5">
                    {s.longest && <Extreme label="En uzun" b={s.longest} />}
                    {s.shortest && s.shortest.workId !== s.longest?.workId && <Extreme label="En kısa" b={s.shortest} />}
                  </div>
                </Card>
              )}
            </div>
          )}

          <DayGrid days={s.days} />
        </>
      )}
    </div>
  )
}

function YearTab({ active, onClick, children }: { active: boolean; onClick: () => void; children: React.ReactNode }) {
  return (
    <button type="button" role="tab" aria-selected={active} onClick={onClick}
      className={`h-9 rounded-full border px-3.5 text-[13px] font-medium ${active ? 'border-inverse bg-inverse text-inverse-ink' : 'border-line-strong bg-surface text-ink'}`}>
      {children}
    </button>
  )
}

function Tile({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <Card className="flex flex-col gap-1 px-4 py-3">
      <span className="text-xs font-medium text-muted">{label}</span>
      <span className="text-2xl font-bold tabular-nums text-ink">{value}</span>
      {hint && <span className="text-xs text-muted">{hint}</span>}
    </Card>
  )
}

/** Aylara göre bitirilen kitap: tek seri sütun grafik, sayfa sayısı ipucunda. */
function MonthChart({ s }: { s: ReadingStats }) {
  const max = Math.max(1, ...s.months.map((m) => m.books))
  const [hover, setHover] = useState<number | null>(null)
  return (
    <Card className="flex flex-col gap-3 p-5">
      <h2 className="m-0 text-base font-semibold">Aylara göre</h2>
      <div className="relative flex h-[160px] items-end gap-1.5 border-b border-line" role="img"
        aria-label={s.months.map((m) => `${monthNames[m.month - 1]} ${m.books}`).join(', ')}>
        {s.months.map((m, i) => (
          <div key={m.month} className="relative flex h-full flex-1 items-end"
            onMouseEnter={() => setHover(i)} onMouseLeave={() => setHover(null)}>
            {m.books > 0 && (
              <div className="w-full rounded-t-[4px] bg-accent" style={{ height: `${(m.books / max) * 100}%`, opacity: hover === null || hover === i ? 1 : 0.55 }} />
            )}
            {hover === i && (
              <div className="pointer-events-none absolute bottom-full left-1/2 z-10 mb-1 -translate-x-1/2 whitespace-nowrap rounded-md border border-line bg-surface px-2 py-1 text-xs shadow">
                <b className="text-ink">{monthNames[m.month - 1]}</b> <span className="text-ink-2">{m.books} kitap · {nf.format(m.pages)} sayfa</span>
              </div>
            )}
          </div>
        ))}
      </div>
      <div className="flex gap-1.5 text-center text-[11px] text-muted">
        {s.months.map((m) => <span key={m.month} className="flex-1">{monthNames[m.month - 1]}</span>)}
      </div>
    </Card>
  )
}

/** Yatay çubuk listesi: ad solda, değer metin renginde sağda. */
function BarList({ title, items, link = false, keepZero = false }: { title: string; items: CountItem[]; link?: boolean; keepZero?: boolean }) {
  const rows = keepZero ? items : items.filter((i) => i.count > 0)
  const max = Math.max(1, ...rows.map((i) => i.count))
  if (rows.length === 0) return null
  return (
    <Card className="flex flex-col gap-3 p-5">
      <h2 className="m-0 text-base font-semibold">{title}</h2>
      <ul className="m-0 flex list-none flex-col gap-2 p-0">
        {rows.map((i) => (
          <li key={i.name} className="grid grid-cols-[minmax(0,140px)_1fr_auto] items-center gap-3 text-[13px]" title={`${i.name}: ${i.count}`}>
            <span className="truncate text-ink-2">
              {link && i.id ? <Link to="/yazar/$id" params={{ id: String(i.id) }} className="text-ink-2 no-underline hover:underline">{i.name}</Link> : i.name}
            </span>
            <span className="h-2.5 overflow-hidden rounded-full bg-subtle">
              <span className="block h-full rounded-full bg-accent" style={{ width: `${(i.count / max) * 100}%` }} />
            </span>
            <span className="w-6 text-right tabular-nums text-ink">{i.count}</span>
          </li>
        ))}
      </ul>
    </Card>
  )
}

function Extreme({ label, b }: { label: string; b: NonNullable<ReadingStats['longest']> }) {
  return (
    <Link to="/kitap/$id" params={{ id: String(b.workId) }} className="flex w-[110px] flex-col gap-1.5 text-ink no-underline">
      <span className="text-xs text-muted">{label}</span>
      <BookCover title={b.title} size="sm" src={b.coverEditionId ? coverUrl(b.coverEditionId) : null} />
      <span className="line-clamp-2 text-[13px] font-medium">{b.title}</span>
      <span className="text-xs text-muted">{b.pages} sayfa</span>
    </Link>
  )
}

/** Son 365 gün: her kare bir gün, koyuluk okuma süresi (tek renk, açık → koyu). */
function DayGrid({ days }: { days: ReadingStats['days'] }) {
  if (!days.some((d) => d.minutes > 0)) return null
  const level = (m: number) => (m === 0 ? 0 : m < 10 ? 0.3 : m < 30 ? 0.55 : m < 60 ? 0.8 : 1)
  const first = new Date(`${days[0]!.date}T12:00:00`)
  const pad = (first.getDay() + 6) % 7 // pazartesi başlasın
  const cells = [...Array<null>(pad).fill(null), ...days]
  const weeks: (typeof cells)[] = []
  for (let i = 0; i < cells.length; i += 7) weeks.push(cells.slice(i, i + 7))
  return (
    <Card className="flex flex-col gap-3 p-5">
      <h2 className="m-0 text-base font-semibold">Okuma günleri <span className="text-sm font-medium text-muted">· son bir yıl, e-kitap okuyucuda</span></h2>
      <div className="flex gap-[3px] overflow-x-auto pb-1">
        {weeks.map((w, i) => (
          <div key={i} className="flex flex-col gap-[3px]">
            {w.map((d, j) => d === null ? <span key={j} className="size-[11px]" /> : (
              <span key={j} title={`${new Date(`${d.date}T12:00:00`).toLocaleDateString('tr-TR')}: ${d.minutes} dk`}
                className="size-[11px] rounded-[2px]"
                style={{ background: d.minutes === 0 ? 'var(--color-subtle)' : 'var(--color-accent)', opacity: d.minutes === 0 ? 1 : level(d.minutes) }} />
            ))}
          </div>
        ))}
      </div>
      <div className="flex items-center gap-1.5 text-[11px] text-muted">
        Az {[0.3, 0.55, 0.8, 1].map((o) => <span key={o} className="size-[11px] rounded-[2px] bg-accent" style={{ opacity: o }} />)} Çok
      </div>
    </Card>
  )
}
