import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { Download } from 'lucide-react'
import { useOverdue, useOverview } from '../api/hooks'
import type { OverviewReport } from '../api/types'
import { Card, PageTitle, Pill } from '../components/ui'

const periods = [7, 30, 90, 365] as const
const dayFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'short' })
const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' })
const money = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' })

export function Reports() {
  const [days, setDays] = useState<(typeof periods)[number]>(30)
  const overview = useOverview(days)
  const o = overview.data

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <PageTitle sub="Ödünç hareketleri, en çok okunanlar ve gecikenler">Raporlar</PageTitle>
        <div role="group" aria-label="Dönem" className="flex gap-1.5">
          {periods.map((p) => (
            <button key={p} type="button" aria-pressed={days === p} onClick={() => setDays(p)}
              className={`h-9 rounded-full border px-3.5 text-[13px] font-medium ${days === p ? 'border-inverse bg-inverse text-inverse-ink' : 'border-line-strong bg-surface text-ink'}`}>
              {p === 365 ? '1 yıl' : `${p} gün`}
            </button>
          ))}
        </div>
      </div>

      {overview.isError && <p className="text-warn">Rapor yüklenemedi: {overview.error.message}</p>}

      {o && (
        <>
          <div className="grid grid-cols-[repeat(auto-fit,minmax(150px,1fr))] gap-3">
            <Stat label="Kitap" value={o.totals.works} />
            <Stat label="Kopya" value={o.totals.copies} />
            <Stat label="Üye" value={o.totals.members} />
            <Stat label="E-kitap" value={o.totals.digitalFiles} />
            <Stat label="Ödünçte" value={o.totals.onLoan} />
            <Stat label="Gecikmiş" value={o.totals.overdue} warn={o.totals.overdue > 0} />
            {o.totals.outstandingFines > 0 && <Stat label="Ödenmemiş ceza" value={money.format(o.totals.outstandingFines)} warn />}
          </div>

          <Card className="flex flex-col gap-3 p-5">
            <div className="flex flex-wrap items-center gap-4">
              <h2 className="m-0 flex-1 text-base font-semibold">Günlük hareket</h2>
              <Legend color="bg-accent" label={`Ödünç (${sum(o, 'loans')})`} />
              <Legend color="bg-ok" label={`İade (${sum(o, 'returns')})`} />
            </div>
            <DayChart data={o.byDay} />
          </Card>

          <div className="grid grid-cols-[repeat(auto-fit,minmax(320px,1fr))] gap-4">
            <RankCard title="En çok ödünç alınan kitaplar" empty="Bu dönemde ödünç yok."
              rows={o.topWorks.map((w) => ({ key: w.workId, label: <Link to="/kitap/$id" params={{ id: String(w.workId) }}>{w.title}</Link>, count: w.count }))} />
            <RankCard title="En çok okuyan üyeler" empty="Bu dönemde ödünç yok."
              rows={o.topBorrowers.map((b) => ({ key: b.borrowerId, label: <>{b.name}{b.className && <span className="text-muted"> · {b.className}</span>}</>, count: b.count }))} />
          </div>

          <Card className="flex flex-col gap-3 p-5">
            <h2 className="m-0 text-base font-semibold">Kategoriler</h2>
            <CategoryBars data={o.byCategory} />
          </Card>
        </>
      )}

      <OverdueList />
    </div>
  )
}

const sum = (o: OverviewReport, k: 'loans' | 'returns') => o.byDay.reduce((s, d) => s + d[k], 0)

function Stat({ label, value, warn }: { label: string; value: number | string; warn?: boolean }) {
  return (
    <Card className="flex flex-col gap-1 px-4 py-3.5">
      <span className="text-xs text-muted">{label}</span>
      <span className={`text-2xl font-bold tabular-nums ${warn ? 'text-warn' : ''}`}>{value}</span>
    </Card>
  )
}

function Legend({ color, label }: { color: string; label: string }) {
  return <span className="inline-flex items-center gap-1.5 text-xs text-ink-2"><span aria-hidden className={`size-2.5 rounded-sm ${color}`} />{label}</span>
}

/** Günlük ödünç/iade çubuk grafiği (SVG; ek kütüphane yok). */
function DayChart({ data }: { data: OverviewReport['byDay'] }) {
  const max = Math.max(1, ...data.flatMap((d) => [d.loans, d.returns]))
  const h = 160
  const slot = 100 / data.length
  const bar = Math.max(0.2, slot * 0.36)
  const labelEvery = Math.ceil(data.length / 8)

  return (
    <figure className="m-0">
      <svg viewBox={`0 0 100 ${h + 18}`} preserveAspectRatio="none" className="h-[190px] w-full" role="img"
        aria-label={`Günlük ödünç ve iade, en yüksek ${max}`}>
        {[0.25, 0.5, 0.75, 1].map((f) => (
          <line key={f} x1={0} x2={100} y1={h - h * f} y2={h - h * f} stroke="var(--border)" strokeWidth={0.3} vectorEffect="non-scaling-stroke" />
        ))}
        {data.map((d, i) => {
          const x = i * slot + slot / 2
          return (
            <g key={d.date}>
              <title>{`${dayFmt.format(new Date(d.date))}: ${d.loans} ödünç, ${d.returns} iade`}</title>
              <rect x={x - bar} y={h - (d.loans / max) * h} width={bar} height={(d.loans / max) * h} fill="var(--accent)" rx={0.3} />
              <rect x={x} y={h - (d.returns / max) * h} width={bar} height={(d.returns / max) * h} fill="var(--ok)" rx={0.3} />
            </g>
          )
        })}
      </svg>
      <div className="relative h-4 text-[11px] text-muted">
        {data.map((d, i) => i % labelEvery === 0 && (
          <span key={d.date} className="absolute -translate-x-1/2 whitespace-nowrap" style={{ left: `${i * slot + slot / 2}%` }}>
            {dayFmt.format(new Date(d.date))}
          </span>
        ))}
      </div>
      <figcaption className="sr-only">En yüksek günlük değer {max}.</figcaption>
    </figure>
  )
}

function RankCard({ title, rows, empty }: { title: string; rows: { key: number; label: React.ReactNode; count: number }[]; empty: string }) {
  const max = Math.max(1, ...rows.map((r) => r.count))
  return (
    <Card className="flex flex-col gap-3 p-5">
      <h2 className="m-0 text-base font-semibold">{title}</h2>
      {rows.length === 0 ? <p className="m-0 text-sm text-muted">{empty}</p> : (
        <ol className="m-0 flex list-none flex-col gap-2.5 p-0">
          {rows.map((r, i) => (
            <li key={r.key} className="flex flex-col gap-1">
              <div className="flex items-baseline gap-2 text-sm">
                <span className="w-5 text-right text-xs text-muted tabular-nums">{i + 1}.</span>
                <span className="min-w-0 flex-1 truncate">{r.label}</span>
                <span className="font-semibold tabular-nums">{r.count}</span>
              </div>
              <div className="ml-7 h-1.5 rounded-full bg-subtle"><div className="h-full rounded-full bg-accent" style={{ width: `${(r.count / max) * 100}%` }} /></div>
            </li>
          ))}
        </ol>
      )}
    </Card>
  )
}

function CategoryBars({ data }: { data: OverviewReport['byCategory'] }) {
  const max = Math.max(1, ...data.map((c) => c.works))
  if (data.length === 0) return <p className="m-0 text-sm text-muted">Henüz kitap yok.</p>
  return (
    <table className="w-full border-collapse text-sm">
      <thead><tr className="text-left text-xs text-muted"><th className="py-1.5 font-semibold">Kategori</th><th className="w-1/2 py-1.5 font-semibold">Kitap</th><th className="py-1.5 text-right font-semibold">Dönemde ödünç</th></tr></thead>
      <tbody>
        {data.map((c) => (
          <tr key={c.name} className="border-t border-line">
            <td className="py-2 pr-3">{c.name}</td>
            <td className="py-2 pr-3">
              <div className="flex items-center gap-2">
                <div className="h-2 flex-1 rounded-full bg-subtle"><div className="h-full rounded-full bg-accent" style={{ width: `${(c.works / max) * 100}%` }} /></div>
                <span className="w-8 text-right tabular-nums">{c.works}</span>
              </div>
            </td>
            <td className="py-2 text-right tabular-nums">{c.loans}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function OverdueList() {
  const overdue = useOverdue()
  const rows = overdue.data ?? []
  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-center gap-3 border-b border-line px-5 py-3">
        <h2 className="m-0 flex-1 text-base font-semibold">Gecikenler <span className="font-medium text-muted">· {rows.length}</span></h2>
        {rows.length > 0 && (
          <a href="/api/v1/reports/overdue.csv" download className="inline-flex h-9 items-center gap-1.5 rounded-[10px] border border-line-strong px-3 text-sm text-ink no-underline hover:bg-subtle">
            <Download size={15} aria-hidden />CSV indir
          </a>
        )}
      </div>
      {rows.length === 0 ? <p className="m-0 px-5 py-4 text-sm text-muted">Geciken kitap yok.</p> : (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[640px] border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted">
                <th className="px-5 py-2.5 font-semibold">Üye</th>
                <th className="px-3 py-2.5 font-semibold">Kitap</th>
                <th className="px-3 py-2.5 font-semibold">Barkod</th>
                <th className="px-3 py-2.5 font-semibold">İade tarihi</th>
                <th className="px-5 py-2.5 text-right font-semibold">Gecikme</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.loanId} className="border-t border-line">
                  <td className="px-5 py-3">{r.borrower}<span className="block text-xs text-muted">{[r.memberNo, r.className].filter(Boolean).join(' · ')}</span></td>
                  <td className="px-3 py-3"><Link to="/kitap/$id" params={{ id: String(r.workId) }}>{r.title}</Link></td>
                  <td className="px-3 py-3 font-mono tabular-nums">{r.barcode}</td>
                  <td className="px-3 py-3 text-ink-2">{dateFmt.format(new Date(r.dueAt))}</td>
                  <td className="px-5 py-3 text-right"><Pill tone="warn">{r.daysLate} gün</Pill></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  )
}
