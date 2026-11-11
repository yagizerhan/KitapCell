import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { Download, Highlighter, ListChecks, PieChart, Target, Upload } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useGoal, useMe, useMyBooks, useOpenLoans, useSetGoal } from '../api/hooks'
import type { ReadingStatus } from '../api/types'
import { Stars } from '../components/BookSocial'
import { statusLabels } from '../components/labels'
import { ContinueReading } from '../components/ContinueReading'
import { KoreaderCard } from '../components/KoreaderCard'
import { GettingStarted } from '../components/GettingStarted'
import { BookCover, Button, Card, PageTitle, Pill, inputClass } from '../components/ui'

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
  const pct = g.target ? Math.min(100, Math.round((g.read / g.target) * 100)) : 0

  return (
    <Card className="flex flex-col gap-3 p-5">
      <div className="flex items-center gap-2">
        <Target size={18} aria-hidden className="text-accent-ink" />
        <h2 className="m-0 flex-1 text-base font-semibold">{g.year} okuma hedefi</h2>
        {g.target && !editing && <button type="button" className="text-sm text-accent-ink" onClick={() => { setTarget(g.target!); setEditing(true) }}>Değiştir</button>}
      </div>
      {g.target && !editing ? (
        <>
          <div className="flex items-baseline gap-2"><span className="text-3xl font-bold tabular-nums">{g.read}</span><span className="text-muted">/ {g.target} kitap</span></div>
          <div className="h-2 overflow-hidden rounded-full bg-subtle"><div className="h-full rounded-full bg-accent" style={{ width: `${pct}%` }} /></div>
          <span className="text-xs text-muted">{g.read >= g.target ? 'Hedef tamam!' : `%${pct} · ${g.target - g.read} kitap kaldı`}</span>
        </>
      ) : (
        <form className="flex items-center gap-2" onSubmit={(e) => { e.preventDefault(); set.mutate({ year: g.year, target }, { onSuccess: () => setEditing(false) }) }}>
          <span className="text-sm">Bu yıl</span>
          <input type="number" min={1} max={1000} value={target} onChange={(e) => setTarget(Number(e.target.value))} className={`${inputClass} h-10 w-20 text-sm`} aria-label="Hedef kitap sayısı" />
          <span className="text-sm">kitap okuyacağım.</span>
          <Button type="submit" className="h-10 px-3" disabled={set.isPending}>Kaydet</Button>
        </form>
      )}
      {set.isError && <p role="alert" className="m-0 text-sm text-warn">{set.error.message}</p>}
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
