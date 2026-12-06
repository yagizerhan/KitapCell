import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { BookOpenText, Download, Highlighter, ListChecks, PieChart, Target, Trash2, Upload, WifiOff } from 'lucide-react'
import { coverUrl } from '../api/client'
import { listOfflineBooks, removeBookOffline, type OfflineBookMeta } from '../lib/offlineBooks'
import { useGoal, useMe, useMyBooks, useOpenLoans, useSetGoal } from '../api/hooks'
import type { ReadingStatus } from '../api/types'
import { Stars } from '../components/BookSocial'
import { statusLabels } from '../components/labels'
import { ContinueReading } from '../components/ContinueReading'
import { KoreaderCard } from '../components/KoreaderCard'
import { GettingStarted } from '../components/GettingStarted'
import { BookCover, Button, Card, PageTitle, Pill } from '../components/ui'

const order: ReadingStatus[] = ['reading', 'wantToRead', 'read', 'abandoned']
const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long' })

/** Kitaplığım: okuma durumuna göre raflar, yıllık hedef, (kişisel profilde) kimde ne var. */
export function MyLibrary() {
  const me = useMe()
  const books = useMyBooks()
  const [tab, setTab] = useState<ReadingStatus>('reading')
  const all = books.data ?? []
  const shown = all.filter((b) => b.status === tab)
  const personal = me.data?.profile === 'personal'
  const canDesk = !!me.data?.permissions.includes('circulation.desk')

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-end gap-3">
        <PageTitle sub={`${all.length} kitap · ${all.filter((b) => b.status === 'read').length} okundu`}>Kitaplığım</PageTitle>
        <div className="ml-auto flex flex-wrap gap-2">
          <ToolLink to="/istatistik" icon={<PieChart size={16} aria-hidden />}>İstatistik</ToolLink>
          <ToolLink to="/listeler" icon={<ListChecks size={16} aria-hidden />}>Listelerim</ToolLink>
          <ToolLink to="/notlarim" icon={<Highlighter size={16} aria-hidden />}>Notlarım</ToolLink>
          <ToolLink to="/kitapligim/ice-aktar" icon={<Upload size={16} aria-hidden />}>İçe aktar</ToolLink>
          <a href="/api/v1/me/export.csv" download className={toolClass}><Download size={16} aria-hidden />Dışa aktar</a>
        </div>
      </div>

      <GettingStarted />

      <div className="grid grid-cols-[repeat(auto-fit,minmax(300px,1fr))] gap-4">
        <GoalCard />
        {personal && canDesk && <LentOut />}
        <KoreaderCard />
      </div>

      <ContinueReading />
      <OfflineBooksCard />

      <div role="tablist" aria-label="Raf" className="flex flex-wrap gap-1.5">
        {order.map((s) => (
          <button key={s} type="button" role="tab" aria-selected={tab === s} onClick={() => setTab(s)}
            className={`h-9 rounded-full border px-3.5 text-[13px] font-medium ${tab === s ? 'border-inverse bg-inverse text-inverse-ink' : 'border-line-strong bg-surface text-ink'}`}>
            {statusLabels[s]} <span className="opacity-70">{all.filter((b) => b.status === s).length}</span>
          </button>
        ))}
      </div>

      {shown.length === 0 ? (
        <p className="m-0 text-sm text-muted">Bu rafta kitap yok. <Link to="/katalog">Katalogdan</Link> bir kitap açıp durumunu seçebilirsiniz.</p>
      ) : (
        <div className="grid grid-cols-[repeat(auto-fill,minmax(140px,1fr))] gap-x-5 gap-y-6">
          {shown.map((b) => (
            <Link key={b.workId} to="/kitap/$id" params={{ id: String(b.workId) }} className="flex flex-col gap-2 text-ink no-underline">
              <BookCover title={b.title} author={b.authors[0]} src={b.coverEditionId ? coverUrl(b.coverEditionId) : null} />
              <span className="line-clamp-2 text-sm font-medium leading-snug">{b.title}</span>
              <span className="-mt-1 text-xs text-muted">{b.authors[0]}</span>
              {b.rating && <Stars value={b.rating} size={13} />}
              {b.status === 'reading' && b.currentPage && b.pageCount && (
                <span className="flex items-center gap-1.5 text-xs text-muted">
                  <span className="h-1 flex-1 overflow-hidden rounded-full bg-subtle"><span className="block h-full bg-accent" style={{ width: `${Math.min(100, (b.currentPage / b.pageCount) * 100)}%` }} /></span>
                  %{Math.min(100, Math.round((b.currentPage / b.pageCount) * 100))}
                </span>
              )}
              {b.status === 'read' && b.finishedAt && <span className="text-xs text-muted">{dateFmt.format(new Date(b.finishedAt))}</span>}
            </Link>
          ))}
        </div>
      )}
    </div>
  )
}

const toolClass = 'inline-flex h-10 items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-3.5 text-sm font-medium text-ink no-underline hover:bg-subtle'

function ToolLink({ to, icon, children }: { to: '/istatistik' | '/listeler' | '/notlarim' | '/kitapligim/ice-aktar'; icon: React.ReactNode; children: React.ReactNode }) {
  return <Link to={to} className={toolClass}>{icon}{children}</Link>
}

function GoalCard() {
  const goal = useGoal()
  const set = useSetGoal()
  const [editing, setEditing] = useState(false)
  const [target, setTarget] = useState(12)
  const g = goal.data
  if (!g) return null

  const hasTarget = Boolean(g.target && g.target > 0)
  const pct = hasTarget ? Math.min(100, Math.round((g.read / g.target!) * 100)) : 0
  const done = hasTarget && g.read >= g.target!
  const remaining = hasTarget ? Math.max(0, g.target! - g.read) : 0

  // Yılın kaçta kaçı geçti -> tempo karşılaştırması
  const now = new Date()
  const startOfYear = new Date(g.year, 0, 1)
  const endOfYear = new Date(g.year + 1, 0, 1)
  const yearFrac = Math.min(1, Math.max(0.05, (now.getTime() - startOfYear.getTime()) / (endOfYear.getTime() - startOfYear.getTime())))
  const expectedByNow = hasTarget ? Math.floor(g.target! * yearFrac) : 0
  const ahead = hasTarget && g.read >= expectedByNow
  const monthsLeft = Math.max(1, 12 - now.getMonth())
  const perMonth = remaining > 0 ? Math.max(1, Math.ceil(remaining / monthsLeft)) : 0

  const radius = 42
  const circumference = 2 * Math.PI * radius
  const dashOffset = circumference * (1 - pct / 100)
  const presets = [12, 24, 36, 50, 100]

  return (
    <Card className="relative overflow-hidden bg-gradient-to-br from-surface via-surface to-accent-soft/35 p-5">
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <span className="flex size-8 items-center justify-center rounded-xl bg-accent-soft text-accent-ink">
            <Target size={16} aria-hidden />
          </span>
          <div>
            <h2 className="m-0 text-sm font-semibold text-ink">{g.year} Okuma Hedefi</h2>
            <p className="m-0 text-[11px] text-muted">Yıllık okuma temponu takip et</p>
          </div>
        </div>
        {hasTarget && !editing && (
          <button
            type="button"
            onClick={() => { setTarget(g.target!); setEditing(true) }}
            className="rounded-lg border border-line bg-surface/80 px-2.5 py-1 text-xs font-medium text-ink-2 transition hover:border-accent hover:text-accent-ink"
          >
            Hedefi düzenle
          </button>
        )}
      </div>

      {hasTarget && !editing ? (
        <div className="mt-4 flex flex-wrap items-center gap-5">
          {/* Modern Dairesel İlerleme Halkası */}
          <div className="relative flex size-[104px] shrink-0 items-center justify-center">
            <svg className="size-full -rotate-90" viewBox="0 0 100 100" aria-hidden>
              <circle cx="50" cy="50" r={radius} fill="none" stroke="var(--subtle)" strokeWidth="8" />
              <circle
                cx="50"
                cy="50"
                r={radius}
                fill="none"
                stroke={done ? 'var(--ok)' : 'var(--accent)'}
                strokeWidth="8"
                strokeLinecap="round"
                strokeDasharray={circumference}
                strokeDashoffset={dashOffset}
                className="transition-[stroke-dashoffset] duration-700 ease-out"
              />
            </svg>
            <div className="absolute inset-0 flex flex-col items-center justify-center">
              <span className="text-xl font-bold tabular-nums leading-none text-ink">%{pct}</span>
              <span className="mt-0.5 text-[10px] font-medium text-muted">{done ? 'Tamam!' : 'ilerleme'}</span>
            </div>
          </div>

          <div className="flex min-w-0 flex-1 flex-col gap-2">
            <div className="flex items-baseline gap-1.5">
              <span className="text-3xl font-bold tracking-tight tabular-nums text-ink">{g.read}</span>
              <span className="text-sm font-medium text-muted">/ {g.target} kitap okundu</span>
            </div>

            <div className="flex flex-wrap items-center gap-2">
              {done ? (
                <Pill tone="ok">Hedefine ulaştın!</Pill>
              ) : ahead ? (
                <Pill tone="ok">Planın önündesin</Pill>
              ) : (
                <Pill tone="accent">Ayda ~{perMonth} kitap ile yakalarsın</Pill>
              )}
              {!done && (
                <span className="text-xs text-muted">{remaining} kitap kaldı</span>
              )}
            </div>
          </div>
        </div>
      ) : (
        <form
          className="mt-4 flex flex-col gap-3.5"
          onSubmit={(e) => { e.preventDefault(); set.mutate({ year: g.year, target }, { onSuccess: () => setEditing(false) }) }}
        >
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-xs font-medium text-muted">Hızlı seç:</span>
            {presets.map((n) => (
              <button
                key={n}
                type="button"
                onClick={() => setTarget(n)}
                className={`rounded-full border px-3 py-1 text-xs font-semibold tabular-nums transition ${
                  target === n ? 'border-accent bg-accent text-white' : 'border-line bg-surface text-ink-2 hover:border-line-strong'
                }`}
              >
                {n} kitap
              </button>
            ))}
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <div className="inline-flex items-center rounded-xl border border-line-strong bg-surface p-1">
              <button
                type="button"
                aria-label="Azalt"
                onClick={() => setTarget((t) => Math.max(1, t - 1))}
                className="flex size-8 items-center justify-center rounded-lg text-base font-bold text-ink-2 hover:bg-subtle"
              >
                −
              </button>
              <input
                type="number"
                min={1}
                max={1000}
                value={target}
                onChange={(e) => setTarget(Math.max(1, Math.min(1000, Number(e.target.value) || 1)))}
                className="w-16 bg-transparent text-center text-sm font-bold tabular-nums text-ink outline-none"
                aria-label="Hedef kitap sayısı"
              />
              <button
                type="button"
                aria-label="Artır"
                onClick={() => setTarget((t) => Math.min(1000, t + 1))}
                className="flex size-8 items-center justify-center rounded-lg text-base font-bold text-ink-2 hover:bg-subtle"
              >
                +
              </button>
            </div>
            <span className="text-xs text-muted">kitap / yıl</span>
            <div className="ml-auto flex gap-2">
              {hasTarget && (
                <Button variant="ghost" className="h-9 px-3 text-xs" onClick={() => setEditing(false)}>Vazgeç</Button>
              )}
              <Button type="submit" variant="primary" className="h-9 px-4 text-xs" disabled={set.isPending}>Hedefi kaydet</Button>
            </div>
          </div>
        </form>
      )}
      {set.isError && <p role="alert" className="m-0 mt-2 text-sm text-warn">{set.error.message}</p>}
    </Card>
  )
}

/** Kişisel profil: "Kimde ne var?" */
function LentOut() {
  const loans = useOpenLoans()
  const rows = loans.data ?? []
  return (
    <Card className="flex flex-col gap-2 p-5">
      <h2 className="m-0 text-base font-semibold">Ödünç verdiklerim <span className="font-medium text-muted">· {rows.length}</span></h2>
      {rows.length === 0 && <p className="m-0 text-sm text-muted">Şu an kimsede kitabınız yok.</p>}
      <ul className="m-0 flex list-none flex-col gap-1.5 p-0 text-sm">
        {rows.map((r) => (
          <li key={r.loanId} className="flex flex-wrap items-center gap-2">
            <Link to="/kitap/$id" params={{ id: String(r.workId) }} className="min-w-0 flex-1 truncate">{r.title}</Link>
            <span className="text-ink-2">{r.borrower}</span>
            {r.overdue ? <Pill tone="warn">Gecikti</Pill> : <span className="text-xs text-muted">{dateFmt.format(new Date(r.loanedAt))}'den beri</span>}
          </li>
        ))}
      </ul>
    </Card>
  )
}

function OfflineBooksCard() {
  const [books, setBooks] = useState<OfflineBookMeta[]>(listOfflineBooks)
  if (books.length === 0) return null

  return (
    <Card className="flex flex-col gap-3 p-5">
      <div className="flex items-center gap-2">
        <WifiOff size={18} aria-hidden className="text-accent-ink" />
        <h2 className="m-0 text-base font-semibold">Bu cihazda (Çevrimdışı) <span className="font-medium text-muted">· {books.length}</span></h2>
      </div>
      <ul className="m-0 flex list-none flex-col gap-2 p-0">
        {books.map((b) => (
          <li key={b.fileId} className="flex flex-wrap items-center gap-3 border-b border-line pb-2 last:border-0 last:pb-0">
            <div className="min-w-0 flex-1">
              <div className="truncate text-sm font-medium">{b.title}</div>
              <div className="truncate text-xs text-muted">{b.authors.join(', ') || b.format.toUpperCase()}</div>
            </div>
            <Link to="/oku/$fileId" params={{ fileId: String(b.fileId) }}
              className="inline-flex h-8 items-center gap-1.5 rounded-lg bg-accent px-3 text-xs font-semibold text-white no-underline">
              <BookOpenText size={14} aria-hidden />Oku
            </Link>
            <button
              type="button"
              aria-label={`${b.title} çevrimdışı kaydını kaldır`}
              onClick={() => void removeBookOffline(b.fileId).then(() => setBooks(listOfflineBooks()))}
              className="flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"
            >
              <Trash2 size={15} aria-hidden />
            </button>
          </li>
        ))}
      </ul>
    </Card>
  )
}
