import { Link } from '@tanstack/react-router'
import { X } from 'lucide-react'
import { useCancelHold, useHolds } from '../api/hooks'
import { Card, Pill } from './ui'

const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long' })

/** Ödünç masasında: hazır bekleyen ayırtmalar (rafa ayrılmış kopyalar) ve sırada bekleyenler. */
export function HoldShelf() {
  const holds = useHolds()
  const cancel = useCancelHold()
  const all = holds.data ?? []
  const ready = all.filter((h) => h.readyAt)
  const waiting = all.filter((h) => !h.readyAt)
  if (all.length === 0) return null

  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-baseline gap-3 border-b border-line px-5 py-3">
        <h2 className="m-0 flex-1 text-base font-semibold">Ayırtma rafı <span className="font-medium text-muted">· {ready.length} hazır, {waiting.length} sırada</span></h2>
      </div>
      <ul className="m-0 list-none p-0">
        {[...ready, ...waiting].map((h) => (
          <li key={h.id} className="flex flex-wrap items-center gap-3 border-t border-line px-5 py-2.5 text-sm first:border-0">
            <span className="min-w-0 flex-1">
              <Link to="/kitap/$id" params={{ id: String(h.workId) }}>{h.title}</Link>
              <span className="text-muted"> · {h.borrower}{h.memberNo ? ` (${h.memberNo})` : ''}</span>
            </span>
            {h.readyAt ? (
              <>
                <span className="font-mono text-xs tabular-nums">{h.barcode}</span>
                <Pill tone="ok">Hazır · {h.expiresAt ? `${dateFmt.format(new Date(h.expiresAt))}'e kadar` : ''}</Pill>
              </>
            ) : (
              <Pill tone="neutral">Sırada {h.queuePosition}.</Pill>
            )}
            <button type="button" aria-label={`${h.borrower} adına ayırtmayı iptal et`}
              onClick={() => { if (confirm(`${h.borrower} için "${h.title}" ayırtması iptal edilsin mi?`)) cancel.mutate(h.id) }}
              className="flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"><X size={16} aria-hidden /></button>
          </li>
        ))}
      </ul>
      {cancel.isError && <p role="alert" className="m-0 px-5 pb-3 text-sm text-warn">{cancel.error.message}</p>}
    </Card>
  )
}
