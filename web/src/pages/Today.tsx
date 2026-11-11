import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { ScanBarcode } from 'lucide-react'
import { useMe, useToday } from '../api/hooks'
import { Card, Pill } from '../components/ui'
import { ContinueReading } from '../components/ContinueReading'
import { DueLists } from '../components/DueLists'
import { GettingStarted } from '../components/GettingStarted'
import { Account } from './Account'
import { MyLibrary } from './MyLibrary'

const dayFmt = new Intl.DateTimeFormat('tr-TR', { weekday: 'long', day: 'numeric', month: 'long' })

function greeting(d: Date) {
  const h = d.getHours()
  return h < 12 ? 'Günaydın' : h < 18 ? 'İyi günler' : 'İyi akşamlar'
}

export function Today() {
  const me = useMe()
  if (me.data?.profile === 'personal') return <MyLibrary />
  if (me.data && !me.data.permissions.includes('reports.read')) return <Account />
  return <StaffToday />
}

function StaffToday() {
  const me = useMe()
  const today = useToday()
  const [now] = useState(() => new Date())
  const t = today.data
  const firstName = me.data?.displayName.split(' ')[0] ?? ''

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <p className="m-0 mb-1 text-sm text-muted first-letter:uppercase">{dayFmt.format(now)}</p>
          <h1 className="m-0 text-[30px] font-bold tracking-[-0.015em]">{greeting(now)}, {firstName}</h1>
        </div>
        <Link to="/odunc" className="inline-flex h-11 items-center gap-2 rounded-[10px] bg-accent px-4.5 text-sm font-semibold text-white no-underline">
          <ScanBarcode size={18} aria-hidden />Ödünç masasını aç
        </Link>
      </div>

      <GettingStarted />

      <div className="grid grid-cols-[repeat(auto-fit,minmax(200px,1fr))] gap-4">
        <Tile label="Bugün ödünç verilen" value={t?.loanedToday} />
        <Tile label="Bugün iade edilen" value={t?.returnedToday} note={t ? `${t.dueToday} iade daha bekleniyor` : undefined} />
        <Tile label="Gecikmiş" value={t?.overdue} badge={t && t.overdue > 0 ? <Pill tone="warn">Dikkat</Pill> : undefined} />
        <Tile label="Şu an ödünçte" value={t?.onLoan} note={t && t.copies > 0 ? `Toplam ${t.copies} kopya (oran %${Math.round((t.onLoan / t.copies) * 100)})` : undefined} />
      </div>

      {me.data?.permissions.includes('circulation.desk') && <DueLists />}

      <ContinueReading />
    </div>
  )
}

function Tile({ label, value, note, badge }: { label: string; value: number | undefined; note?: string; badge?: React.ReactNode }) {
  return (
    <Card className="flex flex-col gap-1.5 px-5 py-4.5">
      <span className="text-[13px] text-muted">{label}</span>
      <span className="flex items-baseline gap-2.5">
        <span className="text-[34px] font-bold tabular-nums tracking-[-0.02em]">{value ?? '–'}</span>
        {badge}
      </span>
      {note && <span className="text-[13px] text-ink-2">{note}</span>}
    </Card>
  )
}
