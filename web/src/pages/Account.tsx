import { Link } from '@tanstack/react-router'
import { KeyRound } from 'lucide-react'
import { useCancelMyHold, useMe, useMyCirculation, useRenewMine } from '../api/hooks'
import { ContinueReading } from '../components/ContinueReading'
import { Button, Card, PageTitle, Pill } from '../components/ui'

const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long' })
const money = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' })

/** Üyenin kendi sayfası: üzerindeki kitaplar, yenileme, ayırtmalar, geçmiş, okumaya devam et. */
export function Account() {
  const me = useMe()
  const circ = useMyCirculation()
  const renew = useRenewMine()
  const cancel = useCancelMyHold()
  const c = circ.data
  const institution = me.data?.profile === 'institution'
  const error = renew.error ?? cancel.error

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <PageTitle sub={[me.data?.className, me.data?.libraryName].filter(Boolean).join(' · ')}>
          Merhaba, {me.data?.displayName.split(' ')[0]}
        </PageTitle>
        <Link to="/sifre" className="inline-flex items-center gap-1.5 text-sm no-underline"><KeyRound size={15} aria-hidden />Şifremi değiştir</Link>
      </div>

      {c && institution && (
        <div className="grid grid-cols-[repeat(auto-fit,minmax(160px,1fr))] gap-3">
          <Stat label="Üzerimdeki kitaplar" value={`${c.loans.length} / ${c.maxActiveLoans}`} />
          <Stat label="İtibar puanı" value={c.reputation} />
          <Stat label="Ayırtmalar" value={c.holds.length} />
          {c.outstandingFines > 0 && <Stat label="Ödenmemiş ceza" value={money.format(c.outstandingFines)} warn />}
        </div>
      )}

      {error && <p role="alert" className="m-0 text-sm text-warn">{error.message}</p>}

      {c && c.loans.length > 0 && (
        <Card className="overflow-hidden">
          <h2 className="m-0 border-b border-line px-5 py-3 text-base font-semibold">Üzerimdeki kitaplar</h2>
          <ul className="m-0 list-none p-0">
            {c.loans.map((l) => (
              <li key={l.id} className="flex flex-wrap items-center gap-3 border-t border-line px-5 py-3 first:border-0">
                <span className="min-w-0 flex-1">
                  <Link to="/kitap/$id" params={{ id: String(l.workId) }} className="font-medium">{l.title}</Link>
                  <span className="block text-xs text-muted">{l.barcode}{l.renewCount > 0 ? ` · ${l.renewCount} kez yenilendi` : ''}</span>
                </span>
                {l.overdue
                  ? <Pill tone="warn">Gecikmiş · {dateFmt.format(new Date(l.dueAt))}</Pill>
                  : <span className="text-sm text-ink-2">İade: {dateFmt.format(new Date(l.dueAt))}</span>}
                <Button className="h-9 px-3" disabled={!l.canRenew || renew.isPending} title={l.renewBlockedReason ?? undefined}
                  onClick={() => renew.mutate(l.id)}>Yenile</Button>
              </li>
            ))}
          </ul>
        </Card>
      )}

      {c && c.holds.length > 0 && (
        <Card className="overflow-hidden">
          <h2 className="m-0 border-b border-line px-5 py-3 text-base font-semibold">Ayırtmalarım</h2>
          <ul className="m-0 list-none p-0">
            {c.holds.map((h) => (
              <li key={h.id} className="flex flex-wrap items-center gap-3 border-t border-line px-5 py-3 first:border-0">
                <Link to="/kitap/$id" params={{ id: String(h.workId) }} className="min-w-0 flex-1 font-medium">{h.title}</Link>
                {h.readyAt
                  ? <Pill tone="ok">Hazır · {h.expiresAt && `${dateFmt.format(new Date(h.expiresAt))}'e kadar alın`}</Pill>
                  : <Pill tone="neutral">Sırada {h.queuePosition}.</Pill>}
                <Button variant="ghost" className="h-9 px-3" disabled={cancel.isPending}
                  onClick={() => { if (confirm(`"${h.title}" ayırtması iptal edilsin mi?`)) cancel.mutate(h.id) }}>İptal</Button>
              </li>
            ))}
          </ul>
        </Card>
      )}

      {c && institution && c.loans.length === 0 && c.holds.length === 0 && (
        <Card className="p-5 text-sm text-muted">
          Üzerinizde kitap yok. <Link to="/katalog">Katalogda</Link> bir kitap bulup ayırtabilirsiniz.
        </Card>
      )}

      <ContinueReading />

      {c && c.history.length > 0 && (
        <Card className="overflow-hidden">
          <h2 className="m-0 border-b border-line px-5 py-3 text-base font-semibold">Okuduklarım <span className="font-medium text-muted">· son {c.history.length}</span></h2>
          <ul className="m-0 list-none p-0 text-sm">
            {c.history.map((h, i) => (
              <li key={i} className="flex flex-wrap items-center gap-3 border-t border-line px-5 py-2.5 first:border-0">
                <Link to="/kitap/$id" params={{ id: String(h.workId) }} className="min-w-0 flex-1">{h.title}</Link>
                <span className="text-muted">{dateFmt.format(new Date(h.loanedAt))} – {h.returnedAt && dateFmt.format(new Date(h.returnedAt))}</span>
                {h.daysLate > 0 && <Pill tone="warn">{h.daysLate} gün geç</Pill>}
              </li>
            ))}
          </ul>
        </Card>
      )}
    </div>
  )
}

function Stat({ label, value, warn }: { label: string; value: string | number; warn?: boolean }) {
  return (
    <Card className="flex flex-col gap-1 px-4 py-3.5">
      <span className="text-xs text-muted">{label}</span>
      <span className={`text-2xl font-bold tabular-nums ${warn ? 'text-warn' : ''}`}>{value}</span>
    </Card>
  )
}
