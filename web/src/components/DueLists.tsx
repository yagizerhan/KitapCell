import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { useDueLoans } from '../api/hooks'
import type { OpenLoan } from '../api/types'
import { Card, Pill } from './ui'

const dayFmt = new Intl.DateTimeFormat('tr-TR', { weekday: 'short', day: 'numeric', month: 'short' })

/** Bugün ekranı: gecikenler ve önümüzdeki 7 gün içinde iadesi gelenler. */
export function DueLists() {
  const due = useDueLoans()
  const [now] = useState(() => Date.now())
  const d = due.data
  if (!d || (d.overdueCount === 0 && d.soonCount === 0)) return null

  return (
    <div className="grid grid-cols-[repeat(auto-fit,minmax(320px,1fr))] gap-4">
      <List now={now} title="Gecikenler" rows={d.overdue} count={d.overdueCount} empty="Geciken kitap yok." warn more={d.overdueCount > d.overdue.length} />
      <List now={now} title="Bu hafta iadesi gelenler" rows={d.soon} count={d.soonCount} empty="Önümüzdeki 7 günde iadesi gelen kitap yok." more={false} />
    </div>
  )
}

function List({ now, title, rows, count, empty, warn, more }: {
  now: number; title: string; rows: OpenLoan[]; count: number; empty: string; warn?: boolean; more: boolean
}) {
  return (
    <Card className="flex flex-col overflow-hidden">
      <h2 className="m-0 flex items-baseline gap-2 border-b border-line px-5 py-3 text-base font-semibold">
        {title} <span className={`text-sm font-medium ${warn && count > 0 ? 'text-warn' : 'text-muted'}`}>· {count}</span>
        {more && <Link to="/raporlar" className="ml-auto text-sm font-medium">Tümü</Link>}
      </h2>
      {rows.length === 0 ? <p className="m-0 px-5 py-4 text-sm text-muted">{empty}</p> : (
        <ul className="m-0 list-none p-0 text-sm">
          {rows.slice(0, 8).map((l) => (
            <li key={l.loanId} className="flex flex-wrap items-center gap-x-3 gap-y-0.5 border-t border-line px-5 py-2.5 first:border-0">
              <span className="min-w-0 flex-1">
                <span className="font-medium">{l.borrower}</span>
                {l.phone && <a href={`tel:${l.phone}`} className="ml-2 text-xs">{l.phone}</a>}
                <Link to="/kitap/$id" params={{ id: String(l.workId) }} className="block truncate text-xs text-muted no-underline">{l.title} · {l.barcode}</Link>
              </span>
              {warn
                ? <Pill tone="warn">{Math.ceil((now - new Date(l.dueAt).getTime()) / 86_400_000)} gün</Pill>
                : <span className="text-xs text-ink-2">{dayFmt.format(new Date(l.dueAt))}</span>}
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
