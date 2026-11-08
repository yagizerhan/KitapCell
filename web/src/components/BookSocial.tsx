import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Star } from 'lucide-react'
import { createBorrower, searchBorrowers, useLend, useReturn, useRemoveShelf, useReviews, useSetShelf } from '../api/hooks'
import type { BorrowerRow, ReadingStatus, WorkDetail } from '../api/types'
import { Button, Card, inputClass } from './ui'

export const statusLabels: Record<ReadingStatus, string> = {
  wantToRead: 'Okuyacağım', reading: 'Okuyorum', read: 'Okudum', abandoned: 'Bıraktım',
}

const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' })

export function Stars({ value, onChange, size = 20 }: { value: number | null; onChange?: (v: number | null) => void; size?: number }) {
  const [hover, setHover] = useState<number | null>(null)
  const shown = hover ?? value ?? 0
  if (!onChange) {
    return (
      <span className="inline-flex" aria-label={value ? `${value} yıldız` : 'Puan yok'}>
        {[1, 2, 3, 4, 5].map((n) => <Star key={n} size={size} aria-hidden className={n <= shown ? 'fill-[#F2B84B] text-[#F2B84B]' : 'text-line-strong'} />)}
      </span>
    )
  }
  return (
    <span role="radiogroup" aria-label="Puan" className="inline-flex" onMouseLeave={() => setHover(null)}>
      {[1, 2, 3, 4, 5].map((n) => (
        <button key={n} type="button" role="radio" aria-checked={value === n} aria-label={`${n} yıldız`}
          onMouseEnter={() => setHover(n)} onClick={() => onChange(value === n ? null : n)} className="p-0.5">
          <Star size={size} aria-hidden className={n <= shown ? 'fill-[#F2B84B] text-[#F2B84B]' : 'text-line-strong'} />
        </button>
      ))}
    </span>
  )
}

/** Kişinin bu kitapla ilişkisi: okuma durumu, puan, yorum. */
export function ShelfBox({ work }: { work: WorkDetail }) {
  const set = useSetShelf()
  const remove = useRemoveShelf()
  const shelf = work.me?.shelf ?? null
  const [review, setReview] = useState(shelf?.review ?? '')
  const [editing, setEditing] = useState(false)
  if (!work.me) return null

  const save = (patch: Partial<{ status: ReadingStatus; rating: number | null; review: string | null }>) =>
    set.mutate({ workId: work.id, status: shelf?.status ?? 'read', rating: shelf?.rating ?? null, review: shelf?.review ?? null, ...patch })

  return (
    <Card className="flex flex-col gap-3 px-5 py-4">
      <div className="flex flex-wrap items-center gap-2">
        <span className="mr-1 text-sm font-semibold">Kitaplığım</span>
        {(Object.keys(statusLabels) as ReadingStatus[]).map((s) => (
          <button key={s} type="button" aria-pressed={shelf?.status === s} disabled={set.isPending}
            onClick={() => (shelf?.status === s ? remove.mutate(work.id) : save({ status: s }))}
            className={`h-8 rounded-full border px-3 text-[13px] font-medium ${shelf?.status === s ? 'border-accent bg-accent-soft text-accent-ink' : 'border-line-strong text-ink-2 hover:bg-subtle'}`}>
            {statusLabels[s]}
          </button>
        ))}
        <span className="ml-auto"><Stars value={shelf?.rating ?? null} onChange={(r) => save({ rating: r })} /></span>
      </div>
      {shelf && (editing || !shelf.review ? (
        <form className="flex flex-col gap-2" onSubmit={(e) => { e.preventDefault(); save({ review: review.trim() || null }); setEditing(false) }}>
          <textarea rows={2} maxLength={4000} value={review} onChange={(e) => setReview(e.target.value)} placeholder="Bu kitap hakkında birkaç söz (isteğe bağlı)"
            className={`${inputClass} h-auto py-2 text-sm`} />
          <div className="flex gap-2"><Button type="submit" className="h-9 px-3" disabled={set.isPending}>Yorumu kaydet</Button></div>
        </form>
      ) : (
        <p className="m-0 text-sm text-ink-2">“{shelf.review}” <button type="button" onClick={() => setEditing(true)} className="text-accent-ink">Düzenle</button></p>
      ))}
      {(set.error ?? remove.error) && <p role="alert" className="m-0 text-sm text-warn">{(set.error ?? remove.error)!.message}</p>}
    </Card>
  )
}

export function Reviews({ work }: { work: WorkDetail }) {
  const reviews = useReviews(work.id)
  const rows = reviews.data ?? []
  if (rows.length === 0) return null
  return (
    <Card className="flex flex-col gap-3 px-5 py-4">
      <h2 className="m-0 flex items-center gap-2 text-base font-semibold">
        Okurlar <span className="text-sm font-medium text-muted">· {work.ratingCount > 0 ? `${work.ratingAvg.toFixed(1)} / 5, ${work.ratingCount} puan` : 'puan yok'}</span>
      </h2>
      <ul className="m-0 flex list-none flex-col gap-3 p-0">
        {rows.filter((r) => r.review).slice(0, 20).map((r, i) => (
          <li key={i} className="flex flex-col gap-1 border-t border-line pt-3 first:border-0 first:pt-0">
            <span className="flex items-center gap-2 text-sm font-medium">{r.userName} {r.rating && <Stars value={r.rating} size={14} />}
              <span className="text-xs font-normal text-muted">{dateFmt.format(new Date(r.updatedAt))}</span></span>
            <p className="m-0 whitespace-pre-line text-sm text-ink-2">{r.review}</p>
          </li>
        ))}
      </ul>
    </Card>
  )
}

/**
 * Kişisel profil: "Kime verdim". Ödünç masası yerine kitap sayfasından tek adımda,
 * hesabı olmayan birine (ad + isteğe bağlı telefon) verilir; geri gelince "Geri aldım".
 */
export function QuickLend({ work }: { work: WorkDetail }) {
  const qc = useQueryClient()
  const lend = useLend()
  const giveBack = useReturn()
  const [q, setQ] = useState('')
  const [matches, setMatches] = useState<BorrowerRow[]>([])
  const [phone, setPhone] = useState('')
  const [open, setOpen] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const copies = work.editions.flatMap((e) => e.copies)
  const lent = copies.filter((c) => c.status === 'onLoan')
  const free = copies.find((c) => c.status === 'available')

  const giveTo = async (borrower: BorrowerRow | null) => {
    if (!free) return
    setError(null)
    try {
      const b = borrower ?? await createBorrower({ displayName: q.trim(), phone: phone.trim() || null })
      await lend.mutateAsync({ borrowerId: b.id, barcodes: [free.barcode] })
      setOpen(false); setQ(''); setPhone(''); setMatches([])
      await qc.invalidateQueries({ queryKey: ['work', work.id] })
    } catch (e) { setError(e instanceof Error ? e.message : 'Verilemedi.') }
  }

  return (
    <Card className="flex flex-col gap-3 px-5 py-4">
      <div className="flex flex-wrap items-center gap-3">
        <h2 className="m-0 flex-1 text-base font-semibold">Ödünç</h2>
        {free && !open && <Button className="h-9 px-3" onClick={() => setOpen(true)}>Birine verdim</Button>}
      </div>
      {lent.length === 0 && !open && <p className="m-0 text-sm text-muted">{free ? 'Kitap evde.' : 'Bu kitabın verilebilecek kopyası yok.'}</p>}
      {lent.map((c) => (
        <div key={c.id} className="flex flex-wrap items-center gap-3 text-sm">
          <span className="flex-1">Kimde: <b>{c.borrower ?? '—'}</b> {c.dueAt && <span className={c.overdue ? 'text-warn' : 'text-muted'}>· {c.overdue ? 'gecikti' : 'dönüş'} {new Date(c.dueAt).toLocaleDateString('tr-TR')}</span>}</span>
          <Button className="h-9 px-3" disabled={giveBack.isPending} onClick={() => giveBack.mutate({ barcodes: [c.barcode] })}>Geri aldım</Button>
        </div>
      ))}
      {open && (
        <form className="flex flex-col gap-2" onSubmit={(e) => { e.preventDefault(); if (q.trim()) void giveTo(null) }}>
          <div className="flex flex-wrap gap-2">
            <input autoFocus aria-label="Kime" placeholder="Kime? (ad)" value={q} className={`${inputClass} h-10 flex-[2_1_180px] text-sm`}
              onChange={async (e) => { setQ(e.target.value); setMatches(e.target.value.trim().length > 1 ? await searchBorrowers(e.target.value.trim()) : []) }} />
            <input aria-label="Telefon" placeholder="Telefon (isteğe bağlı)" value={phone} onChange={(e) => setPhone(e.target.value)} className={`${inputClass} h-10 flex-[1_1_140px] text-sm`} />
          </div>
          {matches.length > 0 && (
            <div className="flex flex-wrap gap-1.5">
              {matches.slice(0, 6).map((m) => (
                <button key={m.id} type="button" onClick={() => void giveTo(m)} className="h-8 rounded-full border border-line-strong px-3 text-[13px] hover:bg-subtle">
                  {m.displayName}{m.activeLoans > 0 && <span className="text-muted"> · {m.activeLoans} kitap</span>}
                </button>
              ))}
            </div>
          )}
          <div className="flex gap-2">
            <Button type="submit" variant="primary" className="h-9 px-3" disabled={!q.trim() || lend.isPending}>Yeni kişiye ver</Button>
            <Button variant="ghost" className="h-9 px-3" onClick={() => setOpen(false)}>Vazgeç</Button>
          </div>
        </form>
      )}
      {(error ?? giveBack.error?.message) && <p role="alert" className="m-0 text-sm text-warn">{error ?? giveBack.error?.message}</p>}
    </Card>
  )
}
