import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../api/client'
import { Pill } from './ui'

interface Fine {
  id: number
  amount: number
  reason: string
  title: string
  createdAt: string
  paidAt: string | null
  waivedAt: string | null
}

const money = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' })
const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'short' })

/** Ödünç masasında üyenin cezaları: "Ödendi" veya "Affet". */
export function FineList({ borrowerId, onChange }: { borrowerId: number; onChange?: () => void }) {
  const qc = useQueryClient()
  const fines = useQuery({ queryKey: ['fines', borrowerId], queryFn: () => api.get<Fine[]>(`/borrowers/${borrowerId}/fines`) })
  const act = useMutation({
    mutationFn: ({ id, kind }: { id: number; kind: 'pay' | 'waive' }) => api.post<void>(`/fines/${id}/${kind}`),
    onSuccess: () => { void qc.invalidateQueries({ queryKey: ['fines', borrowerId] }); onChange?.() },
  })
  const open = (fines.data ?? []).filter((f) => !f.paidAt && !f.waivedAt)
  if (open.length === 0) return null

  return (
    <div className="flex flex-col gap-2 rounded-[10px] bg-warn-soft px-3 py-2.5 text-sm text-warn-strong">
      <span className="font-semibold">Ödenmemiş cezalar</span>
      {open.map((f) => (
        <div key={f.id} className="flex flex-wrap items-center gap-2">
          <span className="min-w-0 flex-1">{f.title} · {f.reason} <span className="opacity-70">({dateFmt.format(new Date(f.createdAt))})</span></span>
          <Pill tone="warn" dot={false}>{money.format(f.amount)}</Pill>
          <button type="button" disabled={act.isPending} onClick={() => act.mutate({ id: f.id, kind: 'pay' })}
            className="h-8 rounded-lg bg-surface px-2.5 text-xs font-medium text-ink hover:bg-subtle">Ödendi</button>
          <button type="button" disabled={act.isPending}
            onClick={() => { if (confirm(`${money.format(f.amount)} ceza affedilsin mi?`)) act.mutate({ id: f.id, kind: 'waive' }) }}
            className="h-8 rounded-lg px-2.5 text-xs font-medium hover:bg-surface">Affet</button>
        </div>
      ))}
      {act.isError && <span role="alert">{act.error.message}</span>}
    </div>
  )
}
