import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { ListPlus, RotateCcw, Star } from 'lucide-react'
import {
  createBorrower, searchBorrowers, useAddRead, useAddToList, useCreateList, useDeleteRead, useLend, useListsContaining, useRemoveFromList,
  useRemoveReview, useRemoveShelf, useReread, useReturn, useReviews, useSetShelf, useUpdateRead, type ShelfBody,
} from '../api/hooks'
import type { BorrowerRow, ReadFormat, ReadingStatus, ReadThrough, ReadThroughInput, WorkDetail } from '../api/types'
import { Button, Card, inputClass } from './ui'
import { statusLabels } from './labels'

const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' })

/** Yarım yıldızlı puan. Yıldızın sol yarısına tıklamak ½, sağ yarısı tam yıldız verir. */
export function Stars({ value, onChange, size = 20 }: { value: number | null; onChange?: (v: number | null) => void; size?: number }) {
  const [hover, setHover] = useState<number | null>(null)
  const shown = hover ?? value ?? 0
  const star = (n: number) => {
    const fill = shown >= n ? 1 : shown >= n - 0.5 ? 0.5 : 0
    return (
      <span className="relative inline-block" style={{ width: size, height: size }}>
        <Star size={size} aria-hidden className="absolute inset-0 text-line-strong" />
        {fill > 0 && (
          <span className="absolute inset-0 overflow-hidden" style={{ width: fill === 1 ? size : size / 2 }}>
            <Star size={size} aria-hidden className="fill-[#F2B84B] text-[#F2B84B]" />
          </span>
        )}
      </span>
    )
  }
  if (!onChange) {
    return (
      <span className="inline-flex gap-px" aria-label={value ? `${value.toLocaleString('tr-TR')} yıldız` : 'Puan yok'}>
        {[1, 2, 3, 4, 5].map((n) => <span key={n}>{star(n)}</span>)}
      </span>
    )
  }
  return (
    <span role="radiogroup" aria-label="Puan" className="inline-flex gap-px" onMouseLeave={() => setHover(null)}>
      {[1, 2, 3, 4, 5].map((n) => (
        <span key={n} className="relative p-0.5">
          {star(n)}
          {[n - 0.5, n].map((v) => (
            <button key={v} type="button" role="radio" aria-checked={value === v} aria-label={`${v.toLocaleString('tr-TR')} yıldız`}
              onMouseEnter={() => setHover(v)} onFocus={() => setHover(v)} onBlur={() => setHover(null)}
              onClick={() => onChange(value === v ? null : v)}
              className={`absolute top-0 h-full w-1/2 ${v === n ? 'right-0' : 'left-0'}`} />
          ))}
        </span>
      ))}
    </span>
  )
}

const formatLabels: Record<ReadFormat, string> = { paper: 'Basılı', ebook: 'E-kitap', audio: 'Sesli' }

const toInputDate = (iso: string | null) => (iso ? new Date(iso).toLocaleDateString('sv-SE') : '')
/** Seçilen gün yerel saatle öğlen kaydedilir; saat dilimi kayınca bir önceki güne düşmesin. */
const fromInputDate = (v: string) => (v ? new Date(`${v}T12:00:00`).toISOString() : null)

/** Kişinin bu kitapla ilişkisi: okuma durumu, puan, yorum, okumalar, listeler. */
export function ShelfBox({ work }: { work: WorkDetail }) {
  const set = useSetShelf()
  const remove = useRemoveShelf()
  const reread = useReread()
  const shelf = work.me?.shelf ?? null
  const [review, setReview] = useState(shelf?.review ?? '')
  const [editing, setEditing] = useState(false)
  const [showReads, setShowReads] = useState(false)
  if (!work.me) return null

  const save = (patch: Partial<Omit<ShelfBody, 'workId'>>) =>
    set.mutate({
      workId: work.id, status: shelf?.status ?? 'read', rating: shelf?.rating ?? null, review: shelf?.review ?? null,
      isPrivate: shelf?.isPrivate ?? false, hasSpoilers: shelf?.hasSpoilers ?? false, ...patch,
    })
  const pages = Math.max(0, ...work.editions.map((e) => e.pageCount ?? 0)) || null
  const open = shelf?.reads.find((r) => !r.finishedAt && !r.abandoned)
  const finishedCount = shelf?.reads.filter((r) => r.finishedAt && !r.abandoned).length ?? 0
  const error = set.error ?? remove.error ?? reread.error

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

      {open && <PageProgress read={open} pages={pages} />}

      {shelf && (editing || !shelf.review ? (
        <form className="flex flex-col gap-2" onSubmit={(e) => { e.preventDefault(); save({ review: review.trim() || null }); setEditing(false) }}>
          <textarea rows={2} maxLength={4000} value={review} onChange={(e) => setReview(e.target.value)} placeholder="Bu kitap hakkında birkaç söz (isteğe bağlı)"
            className={`${inputClass} h-auto py-2 text-sm`} />
          <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
            <Button type="submit" className="h-9 px-3" disabled={set.isPending}>Yorumu kaydet</Button>
            <label className="flex items-center gap-1.5 text-[13px] text-ink-2">
              <input type="checkbox" checked={shelf.hasSpoilers} onChange={(e) => save({ hasSpoilers: e.target.checked })} /> Sürprizi bozuyor
            </label>
            <label className="flex items-center gap-1.5 text-[13px] text-ink-2">
              <input type="checkbox" checked={shelf.isPrivate} onChange={(e) => save({ isPrivate: e.target.checked })} /> Sadece ben göreyim
            </label>
          </div>
        </form>
      ) : (
        <p className="m-0 text-sm text-ink-2">“{shelf.review}” <button type="button" onClick={() => setEditing(true)} className="text-accent-ink">Düzenle</button>
          {shelf.isPrivate && <span className="ml-2 text-xs text-muted">· sadece sen görüyorsun</span>}</p>
      ))}

      <div className="flex flex-wrap items-center gap-2 text-[13px]">
        {shelf && (
          <button type="button" onClick={() => setShowReads((v) => !v)} className="text-accent-ink" aria-expanded={showReads}>
            {finishedCount > 0 ? `${finishedCount} kez okudun` : 'Okuma tarihleri'} {showReads ? '▴' : '▾'}
          </button>
        )}
        {shelf && !open && shelf.status === 'read' && (
          <button type="button" disabled={reread.isPending} onClick={() => reread.mutate(work.id)} className="text-accent-ink">
            <RotateCcw size={13} aria-hidden className="mr-1 inline" />Yeniden oku
          </button>
        )}
        <span className="ml-auto"><AddToList workId={work.id} /></span>
      </div>
      {shelf && showReads && <ReadHistory workId={work.id} reads={shelf.reads} />}
      {error && <p role="alert" className="m-0 text-sm text-warn">{error.message}</p>}
    </Card>
  )
}

/** Basılı kitapta "şu sayfadayım" — yüzde çubuğuyla. */
function PageProgress({ read, pages }: { read: ReadThrough; pages: number | null }) {
  const update = useUpdateRead()
  const [page, setPage] = useState(read.currentPage?.toString() ?? '')
  const current = Number(page) || 0
  const pct = pages ? Math.min(100, Math.round((current / pages) * 100)) : null
  return (
    <form className="flex flex-wrap items-center gap-2 text-[13px]" onSubmit={(e) => {
      e.preventDefault()
      update.mutate({ id: read.id, body: { ...read, currentPage: current || null } })
    }}>
      <span className="text-ink-2">Okuyorsun</span>
      <input type="number" min={0} max={pages ?? undefined} value={page} onChange={(e) => setPage(e.target.value)} aria-label="Şu anki sayfa"
        placeholder="sayfa" className={`${inputClass} h-8 w-20 text-[13px]`} />
      {pages && <span className="text-muted">/ {pages}</span>}
      <Button type="submit" className="h-8 px-2.5 text-[13px]" disabled={update.isPending}>Kaydet</Button>
      {pct !== null && (
        <span className="flex min-w-[120px] flex-1 items-center gap-2">
          <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-subtle"><span className="block h-full bg-accent" style={{ width: `${pct}%` }} /></span>
          <span className="text-muted">%{pct}</span>
        </span>
      )}
    </form>
  )
}

function ReadHistory({ workId, reads }: { workId: number; reads: ReadThrough[] }) {
  const add = useAddRead()
  const del = useDeleteRead()
  const [adding, setAdding] = useState(false)
  return (
    <div className="flex flex-col gap-2 rounded-[10px] bg-subtle/60 p-3">
      {reads.length === 0 && <p className="m-0 text-[13px] text-muted">Henüz okuma kaydı yok.</p>}
      {reads.map((r) => <ReadRow key={r.id} read={r} onDelete={() => del.mutate(r.id)} />)}
      {adding ? (
        <ReadForm initial={{ startedAt: null, finishedAt: null, abandoned: false, format: 'paper', currentPage: null }}
          onCancel={() => setAdding(false)}
          onSave={(body) => add.mutate({ workId, body }, { onSuccess: () => setAdding(false) })} pending={add.isPending} />
      ) : (
        <button type="button" onClick={() => setAdding(true)} className="self-start text-[13px] text-accent-ink">+ Geçmiş bir okuma ekle</button>
      )}
      {(add.error ?? del.error) && <p role="alert" className="m-0 text-[13px] text-warn">{(add.error ?? del.error)!.message}</p>}
    </div>
  )
}

function ReadRow({ read, onDelete }: { read: ReadThrough; onDelete: () => void }) {
  const update = useUpdateRead()
  const [edit, setEdit] = useState(false)
  if (edit) {
    return <ReadForm initial={read} pending={update.isPending} onCancel={() => setEdit(false)}
      onSave={(body) => update.mutate({ id: read.id, body }, { onSuccess: () => setEdit(false) })} />
  }
  const d = (s: string | null) => (s ? dateFmt.format(new Date(s)) : '?')
  return (
    <div className="flex flex-wrap items-center gap-2 text-[13px]">
      <span className="flex-1">
        {d(read.startedAt)} → {read.finishedAt ? d(read.finishedAt) : 'devam ediyor'}
        <span className="text-muted"> · {formatLabels[read.format]}{read.abandoned ? ' · bırakıldı' : ''}</span>
      </span>
      <button type="button" onClick={() => setEdit(true)} className="text-accent-ink">Düzenle</button>
      <button type="button" onClick={() => { if (confirm('Bu okuma kaydı silinsin mi?')) onDelete() }} className="text-muted hover:text-warn">Sil</button>
    </div>
  )
}

function ReadForm({ initial, onSave, onCancel, pending }: {
  initial: ReadThroughInput; onSave: (b: ReadThroughInput) => void; onCancel: () => void; pending: boolean
}) {
  const [start, setStart] = useState(toInputDate(initial.startedAt))
  const [end, setEnd] = useState(toInputDate(initial.finishedAt))
  const [format, setFormat] = useState<ReadFormat>(initial.format)
  const [abandoned, setAbandoned] = useState(initial.abandoned)
  return (
    <form className="flex flex-wrap items-end gap-2 text-[13px]" onSubmit={(e) => {
      e.preventDefault()
      onSave({ startedAt: fromInputDate(start), finishedAt: fromInputDate(end), format, abandoned, currentPage: initial.currentPage })
    }}>
      <label className="flex flex-col gap-1">Başladım<input type="date" value={start} onChange={(e) => setStart(e.target.value)} className={`${inputClass} h-8 text-[13px]`} /></label>
      <label className="flex flex-col gap-1">Bitirdim<input type="date" value={end} onChange={(e) => setEnd(e.target.value)} className={`${inputClass} h-8 text-[13px]`} /></label>
      <select aria-label="Biçim" value={format} onChange={(e) => setFormat(e.target.value as ReadFormat)} className={`${inputClass} h-8 w-auto text-[13px]`}>
        {(Object.keys(formatLabels) as ReadFormat[]).map((f) => <option key={f} value={f}>{formatLabels[f]}</option>)}
      </select>
      <label className="flex h-8 items-center gap-1.5"><input type="checkbox" checked={abandoned} onChange={(e) => setAbandoned(e.target.checked)} /> Bıraktım</label>
      <Button type="submit" variant="primary" className="h-8 px-3 text-[13px]" disabled={pending}>Kaydet</Button>
      <Button variant="ghost" className="h-8 px-2 text-[13px]" onClick={onCancel}>Vazgeç</Button>
    </form>
  )
}

/** "Listeye ekle" açılır menüsü: listelerim + yeni liste. */
export function AddToList({ workId }: { workId: number }) {
  const [open, setOpen] = useState(false)
  const lists = useListsContaining(workId, open)
  const add = useAddToList()
  const removeItem = useRemoveFromList()
  const create = useCreateList()
  const [name, setName] = useState('')
  return (
    <span className="relative">
      <button type="button" onClick={() => setOpen((v) => !v)} aria-expanded={open} className="inline-flex items-center gap-1 text-accent-ink">
        <ListPlus size={14} aria-hidden /> Listeye ekle
      </button>
      {open && (
        <div className="absolute right-0 z-20 mt-2 flex w-64 flex-col gap-1 rounded-[12px] border border-line bg-surface p-2 shadow-lg">
          {(lists.data ?? []).map((l) => (
            <label key={l.id} className="flex items-center gap-2 rounded-md px-2 py-1.5 text-[13px] hover:bg-subtle">
              <input type="checkbox" checked={l.contains}
                onChange={(e) => (e.target.checked ? add : removeItem).mutate({ listId: l.id, workId }, { onSuccess: () => void lists.refetch() })} />
              <span className="flex-1 truncate">{l.name}</span>
              <span className="text-xs text-muted">{l.count}</span>
            </label>
          ))}
          {lists.data?.length === 0 && <p className="m-0 px-2 py-1 text-[13px] text-muted">Henüz listen yok.</p>}
          <form className="mt-1 flex gap-1 border-t border-line pt-2" onSubmit={async (e) => {
            e.preventDefault()
            if (!name.trim()) return
            const { id } = await create.mutateAsync({ name: name.trim(), description: null, isPublic: false })
            await add.mutateAsync({ listId: id, workId })
            setName('')
            void lists.refetch()
          }}>
            <input value={name} onChange={(e) => setName(e.target.value)} placeholder="Yeni liste" aria-label="Yeni liste adı" className={`${inputClass} h-8 min-w-0 flex-1 text-[13px]`} />
            <Button type="submit" className="h-8 px-2 text-[13px]" disabled={create.isPending}>Ekle</Button>
          </form>
        </div>
      )}
    </span>
  )
}

export function Reviews({ work, canModerate }: { work: WorkDetail; canModerate: boolean }) {
  const reviews = useReviews(work.id)
  const removeReview = useRemoveReview(work.id)
  const [revealed, setRevealed] = useState<Set<number>>(new Set())
  const rows = (reviews.data ?? []).filter((r) => r.review)
  if (rows.length === 0 && work.ratingCount === 0) return null
  return (
    <Card className="flex flex-col gap-3 px-5 py-4">
      <h2 className="m-0 flex items-center gap-2 text-base font-semibold">
        Okurlar <span className="text-sm font-medium text-muted">· {work.ratingCount > 0 ? `${work.ratingAvg.toLocaleString('tr-TR', { maximumFractionDigits: 1 })} / 5, ${work.ratingCount} puan` : 'puan yok'}</span>
      </h2>
      <ul className="m-0 flex list-none flex-col gap-3 p-0">
        {rows.slice(0, 30).map((r) => {
          const hidden = r.hasSpoilers && !r.isMine && !revealed.has(r.userId)
          return (
            <li key={r.userId} className="flex flex-col gap-1 border-t border-line pt-3 first:border-0 first:pt-0">
              <span className="flex flex-wrap items-center gap-2 text-sm font-medium">{r.isMine ? 'Sen' : r.userName} {r.rating && <Stars value={r.rating} size={14} />}
                <span className="text-xs font-normal text-muted">{dateFmt.format(new Date(r.updatedAt))}</span>
                {r.hasSpoilers && <span className="text-xs font-normal text-warn">sürpriz bozan</span>}
                {canModerate && !r.isMine && (
                  <button type="button" className="ml-auto text-xs font-normal text-muted hover:text-warn"
                    onClick={() => { if (confirm('Bu yorum kaldırılsın mı? Puanı kalır.')) removeReview.mutate(r.userId) }}>Kaldır</button>
                )}
              </span>
              {hidden ? (
                <button type="button" onClick={() => setRevealed((s) => new Set(s).add(r.userId))}
                  className="self-start rounded-md bg-subtle px-3 py-2 text-left text-sm text-muted">Sürprizi bozabilir — göstermek için dokun</button>
              ) : (
                <p className="m-0 whitespace-pre-line text-sm text-ink-2">{r.review}</p>
              )}
            </li>
          )
        })}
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
