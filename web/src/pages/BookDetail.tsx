import { Link, useParams } from '@tanstack/react-router'
import { useState } from 'react'
import { ArrowLeft, BookOpenText, Check, Download, Pencil, Plus, Printer, Trash2, Upload } from 'lucide-react'
import { coverUrl } from '../api/client'
import { isBookOffline, isOfflineSupported, removeBookOffline, saveBookOffline } from '../lib/offlineBooks'
import { useAddCopies, useCancelMyHold, usePlaceMyHold, useDeleteCopy, useDeleteFile, useMe, useUpdateCopy, useUploadCover, useUploadFile, useWork } from '../api/hooks'
import type { CopyDto, CopyStatus, WorkDetail } from '../api/types'
import { BookCover, Button, Card, Pill, inputClass } from '../components/ui'
import { QuickLend, Reviews, ShelfBox, Stars } from '../components/BookSocial'
import { RelatedStrips } from '../components/WorkStrip'
import { copyStatusLabels } from '../components/labels'

const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long' })

function CopyStatusPill({ copy }: { copy: CopyDto }) {
  if (copy.overdue) return <Pill tone="warn">Gecikmiş</Pill>
  if (copy.status === 'available') return <Pill tone="ok">Rafta</Pill>
  if (copy.status === 'onHold') return <Pill tone="accent">Ayırtıldı</Pill>
  if (copy.status === 'lost' || copy.status === 'damaged') return <Pill tone="warn">{copyStatusLabels[copy.status]}</Pill>
  return <Pill tone="neutral">{copyStatusLabels[copy.status]}</Pill>
}

export function BookDetail() {
  const { id } = useParams({ strict: false }) as { id: string }
  const work = useWork(Number(id))
  const me = useMe()
  const uploadCover = useUploadCover(Number(id))

  if (work.isPending) return <p className="text-muted">Yükleniyor…</p>
  if (work.isError) return <p className="text-warn">Kitap bulunamadı.</p>

  const w = work.data
  const edition = w.editions[0]

  return (
    <div className="flex flex-col gap-7">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/katalog" className="inline-flex items-center gap-1.5 no-underline">
          <ArrowLeft size={16} aria-hidden />Katalog
        </Link>
        {me.data?.permissions.includes('catalog.write') && (
          <Link to="/kitap/$id/duzenle" params={{ id }} className="float-right inline-flex items-center gap-1.5 no-underline">
            <Pencil size={15} aria-hidden />Düzenle
          </Link>
        )}
      </nav>

      <div className="flex flex-wrap items-start gap-10">
        <div className="flex flex-[0_1_260px] flex-col gap-3">
          <BookCover title={w.title} author={w.authors[0]} size="lg" src={edition?.hasCover ? `${coverUrl(edition.id, 640)}&v=${uploadCover.submittedAt}` : null} />
          {edition && me.data?.permissions.includes('catalog.write') && (
            <label className="inline-flex h-10 cursor-pointer items-center justify-center rounded-[10px] border border-line-strong bg-surface text-sm font-medium text-ink hover:bg-subtle">
              {uploadCover.isPending ? 'Yükleniyor…' : edition.hasCover ? 'Kapağı değiştir' : 'Kapak yükle'}
              <input
                type="file"
                accept="image/jpeg,image/png,image/webp"
                className="sr-only"
                onChange={(e) => {
                  const file = e.target.files?.[0]
                  if (file) uploadCover.mutate({ editionId: edition.id, file })
                  e.target.value = ''
                }}
              />
            </label>
          )}
          {uploadCover.isError && <p role="alert" className="m-0 text-sm text-warn">{uploadCover.error.message}</p>}
        </div>

        <div className="flex min-w-0 flex-[1_1_460px] flex-col gap-5">
          <div className="flex flex-col gap-2">
            <Pill tone="neutral" dot={false}>{w.category}</Pill>
            <h1 className="m-0 font-serif text-[42px] font-semibold leading-tight tracking-[-0.01em]">{w.title}</h1>
            {w.subtitle && <p className="m-0 -mt-1 text-lg text-ink-2">{w.subtitle}</p>}
            <p className="m-0 flex flex-wrap gap-x-1 text-[15px] text-accent-ink">
              {w.authorRefs.map((a, i) => (
                <span key={`${a.id}-${a.role}`}>
                  <Link to="/yazar/$id" params={{ id: String(a.id) }} className="no-underline hover:underline">{a.name}</Link>
                  {a.role !== 'author' && <span className="text-muted"> ({roleNames[a.role]})</span>}
                  {i < w.authorRefs.length - 1 && ','}
                </span>
              ))}
            </p>
            {w.series && (
              <p className="m-0 text-sm text-ink-2">
                <Link to="/katalog" search={{ seriesId: w.series.id, sort: 'series' }} className="no-underline hover:underline">{w.series.name}</Link>
                {w.series.index !== null && <span className="text-muted"> · {w.series.index.toLocaleString('tr-TR')}. kitap</span>}
              </p>
            )}
            {w.ratingCount > 0 && <span className="flex items-center gap-2 text-sm text-muted"><Stars value={Math.round(w.ratingAvg * 2) / 2} size={15} />{w.ratingAvg.toLocaleString('tr-TR', { maximumFractionDigits: 1 })} · {w.ratingCount} puan</span>}
            {w.tags.length > 0 && (
              <div className="flex flex-wrap gap-1.5">
                {w.tags.map((t) => (
                  <Link key={t.id} to="/katalog" search={{ tagId: t.id }} className="rounded-full bg-subtle px-2.5 py-0.5 text-xs font-medium text-ink-2 no-underline hover:bg-accent-soft hover:text-accent-ink">#{t.name}</Link>
                ))}
              </div>
            )}
          </div>
          {w.description && <p className="m-0 max-w-[680px] text-base leading-relaxed text-ink-2">{w.description}</p>}

          <dl className="m-0 grid grid-cols-[repeat(auto-fill,minmax(160px,1fr))] gap-x-6 gap-y-4 rounded-xl border border-line bg-surface px-5 py-4">
            <Meta label="Yayınevi" value={edition?.publisher} />
            <Meta label="İlk yayın" value={w.year} />
            <Meta label="Sayfa" value={edition?.pageCount} />
            <Meta label="Dil" value={w.language === 'tr' ? 'Türkçe' : w.language} />
            <Meta label="ISBN" value={edition?.isbn13} />
          </dl>

          <ShelfBox key={`${w.id}-${w.me?.shelf?.review ?? ''}`} work={w} />
          {me.data?.profile === 'institution' && <HoldBox work={w} />}
          {me.data?.profile === 'personal' && me.data.permissions.includes('circulation.desk') && <QuickLend work={w} />}

          <DigitalFiles work={w} canWrite={!!me.data?.permissions.includes('catalog.write')} canDelete={!!me.data?.permissions.includes('catalog.delete')} />

          <Reviews work={w} canModerate={!!me.data?.permissions.includes('catalog.write')} />

          <Copies work={w} canWrite={!!me.data?.permissions.includes('catalog.write')} canDelete={!!me.data?.permissions.includes('catalog.delete')} />
        </div>
      </div>

      <RelatedStrips workId={w.id} seriesName={w.series?.name ?? null} />
    </div>
  )
}

const formatNames = { epub: 'EPUB', pdf: 'PDF', cbz: 'Çizgi roman (CBZ)', fb2: 'FB2', fbz: 'FB2', mobi: 'Kindle (MOBI/AZW3)' } as const

const roleNames = { author: 'yazar', translator: 'çeviri', editor: 'editör', illustrator: 'resim' } as const

function Meta({ label, value }: { label: string; value: string | number | null | undefined }) {
  return (
    <div>
      <dt className="text-xs text-muted">{label}</dt>
      <dd className="m-0 mt-0.5 text-sm font-medium">{value ?? '—'}</dd>
    </div>
  )
}

const sizeFmt = (b: number) => b >= 1024 * 1024 ? `${(b / 1024 / 1024).toFixed(1)} MB` : `${Math.max(1, Math.round(b / 1024))} KB`

function DigitalFiles({ work, canWrite, canDelete }: { work: WorkDetail; canWrite: boolean; canDelete: boolean }) {
  const upload = useUploadFile(work.id)
  const del = useDeleteFile(work.id)
  const files = work.editions.flatMap((e) => e.files)
  const edition = work.editions[0]
  const coverEditionId = work.editions.find((e) => e.hasCover)?.id ?? null
  const offlineCapable = isOfflineSupported()
  const [offlineIds, setOfflineIds] = useState<Record<number, boolean>>(() => {
    const map: Record<number, boolean> = {}
    for (const f of files) if (isBookOffline(f.id)) map[f.id] = true
    return map
  })
  const [busyId, setBusyId] = useState<number | null>(null)
  const [offlineError, setOfflineError] = useState<string | null>(null)

  if (files.length === 0 && !canWrite) return null

  const toggleOffline = async (f: { id: number; format: WorkDetail['editions'][0]['files'][0]['format']; sizeBytes: number }) => {
    setOfflineError(null)
    setBusyId(f.id)
    try {
      if (offlineIds[f.id]) {
        await removeBookOffline(f.id)
        setOfflineIds((m) => ({ ...m, [f.id]: false }))
      } else {
        await saveBookOffline({
          fileId: f.id, workId: work.id, title: work.title, authors: work.authors,
          format: f.format, sizeBytes: f.sizeBytes, coverEditionId,
        })
        setOfflineIds((m) => ({ ...m, [f.id]: true }))
      }
    } catch (e) {
      setOfflineError(e instanceof Error ? e.message : 'Çevrimdışı işlem başarısız.')
    } finally {
      setBusyId(null)
    }
  }

  return (
    <Card className="flex flex-col gap-3 px-5 py-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="m-0 text-base font-semibold">E-kitap</h2>
        {canWrite && edition && (
          <label className="inline-flex h-9 cursor-pointer items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-3 text-sm font-medium text-ink hover:bg-subtle">
            <Upload size={16} aria-hidden />{upload.isPending ? 'Yükleniyor…' : 'E-kitap yükle'}
            <input
              type="file"
              accept=".epub,.pdf,.mobi,.azw3,.azw,.fb2,.fbz,.zip,.cbz,application/epub+zip,application/pdf"
              className="sr-only"
              disabled={upload.isPending}
              onChange={(e) => {
                const file = e.target.files?.[0]
                if (file) upload.mutate({ editionId: edition.id, file })
                e.target.value = ''
              }}
            />
          </label>
        )}
      </div>
      {upload.isError && <p role="alert" className="m-0 text-sm text-warn">{upload.error.message}</p>}
      {offlineError && <p role="alert" className="m-0 text-sm text-warn">{offlineError}</p>}
      {files.length === 0 ? (
        <p className="m-0 text-sm text-muted">Bu kitabın dijital kopyası yok.</p>
      ) : (
        <ul className="m-0 flex list-none flex-col gap-2 p-0">
          {files.map((f) => {
            const saved = !!offlineIds[f.id]
            return (
              <li key={f.id} className="flex flex-wrap items-center gap-3">
                <Link to="/oku/$fileId" params={{ fileId: String(f.id) }}
                  className="inline-flex h-10 items-center gap-2 rounded-[10px] bg-accent px-4 text-sm font-semibold text-white no-underline">
                  <BookOpenText size={18} aria-hidden />Oku
                </Link>
                <span className="text-sm text-ink-2">{formatNames[f.format]} · {sizeFmt(f.sizeBytes)}</span>
                {offlineCapable && (
                  <button
                    type="button"
                    disabled={busyId === f.id}
                    onClick={() => void toggleOffline(f)}
                    className={`inline-flex h-9 items-center gap-1.5 rounded-[10px] border px-3 text-xs font-medium ${saved ? 'border-accent bg-accent-soft text-accent-ink' : 'border-line-strong bg-surface text-ink hover:bg-subtle'}`}
                  >
                    {saved ? <Check size={14} aria-hidden /> : <Download size={14} aria-hidden />}
                    {busyId === f.id ? 'Kaydediliyor…' : saved ? 'Cihazda kayıtlı · Kaldır' : 'Çevrimdışı kaydet'}
                  </button>
                )}
                {canDelete && (
                  <button type="button" aria-label="Dosyayı sil"
                    onClick={() => { if (confirm('Dijital dosya silinsin mi? Okuma ilerlemeleri de silinir.')) del.mutate(f.id) }}
                    className="ml-auto flex size-9 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle">
                    <Trash2 size={16} aria-hidden />
                  </button>
                )}
              </li>
            )
          })}
        </ul>
      )}
    </Card>
  )
}

function Copies({ work, canWrite, canDelete }: { work: WorkDetail; canWrite: boolean; canDelete: boolean }) {
  const copies = work.editions.flatMap((e) => e.copies)
  const active = copies.filter((c) => c.status !== 'withdrawn')
  const available = copies.filter((c) => c.status === 'available').length
  const onLoan = copies.filter((c) => c.status === 'onLoan').length
  const [editing, setEditing] = useState<number | null>(null)
  const [showWithdrawn, setShowWithdrawn] = useState(false)
  const [adding, setAdding] = useState(false)
  const [count, setCount] = useState(1)
  const [location, setLocation] = useState(copies[0]?.location ?? '')
  const add = useAddCopies(work.id)
  const del = useDeleteCopy(work.id)
  const edition = work.editions[0]
  const shown = showWithdrawn ? copies : active
  const labelsHref = `/etiket?barkod=${encodeURIComponent(active.map((c) => c.barcode).join(','))}`

  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-center gap-3 border-b border-line px-5 py-3">
        <h2 className="m-0 flex-1 text-base font-semibold">
          Fiziksel kopyalar <span className="font-medium text-muted">· {available} rafta, {onLoan} ödünçte</span>
        </h2>
        {copies.length > active.length && (
          <label className="flex items-center gap-1.5 text-xs text-muted">
            <input type="checkbox" checked={showWithdrawn} onChange={(e) => setShowWithdrawn(e.target.checked)} />Düşülenleri göster
          </label>
        )}
        {canWrite && active.length > 0 && (
          <a href={labelsHref} target="_blank" rel="noopener" className="inline-flex h-9 items-center gap-1.5 rounded-[10px] border border-line-strong px-3 text-sm text-ink no-underline hover:bg-subtle">
            <Printer size={15} aria-hidden />Etiket
          </a>
        )}
        {canWrite && edition && (
          <button type="button" onClick={() => setAdding((a) => !a)} className="inline-flex h-9 items-center gap-1.5 rounded-[10px] border border-line-strong bg-surface px-3 text-sm text-ink hover:bg-subtle">
            <Plus size={15} aria-hidden />Kopya ekle
          </button>
        )}
      </div>
      {adding && edition && (
        <form
          className="flex flex-wrap items-end gap-3 border-b border-line bg-subtle/40 px-5 py-3"
          onSubmit={(e) => {
            e.preventDefault()
            add.mutate({ editionId: edition.id, count, location: location || null }, { onSuccess: () => setAdding(false) })
          }}
        >
          <label className="flex flex-col gap-1 text-xs text-muted">Adet
            <input type="number" min={1} max={200} value={count} onChange={(e) => setCount(Number(e.target.value))} className={`${inputClass} h-10 w-24`} />
          </label>
          <label className="flex flex-col gap-1 text-xs text-muted">Raf
            <input value={location} onChange={(e) => setLocation(e.target.value)} className={`${inputClass} h-10 w-32`} placeholder="A-07" />
          </label>
          <Button type="submit" variant="primary" className="h-10" disabled={add.isPending}>Ekle</Button>
          {add.isError && <span role="alert" className="text-sm text-warn">{add.error.message}</span>}
        </form>
      )}
      {del.isError && <p role="alert" className="m-0 px-5 py-2 text-sm text-warn">{del.error.message}</p>}
      <div className="overflow-x-auto">
        <table className="w-full min-w-[620px] border-collapse text-sm">
          <thead>
            <tr className="text-left text-xs text-muted">
              <th className="px-5 py-2.5 font-semibold">Barkod</th>
              <th className="px-3 py-2.5 font-semibold">Raf</th>
              <th className="px-3 py-2.5 font-semibold">Durum</th>
              <th className="px-3 py-2.5 font-semibold">Kimde</th>
              <th className="px-3 py-2.5 font-semibold">İade tarihi</th>
              {canWrite && <th className="px-5 py-2.5"><span className="sr-only">İşlemler</span></th>}
            </tr>
          </thead>
          <tbody>
            {shown.map((c) => editing === c.id
              ? <CopyEditRow key={c.id} copy={c} workId={work.id} onDone={() => setEditing(null)} />
              : (
                <tr key={c.id} className="border-t border-line">
                  <td className="px-5 py-3 font-mono tabular-nums">{c.barcode}</td>
                  <td className="px-3 py-3 text-ink-2">{c.location ?? '—'}{c.note && <span className="block text-xs text-muted">{c.note}</span>}</td>
                  <td className="px-3 py-3"><CopyStatusPill copy={c} /></td>
                  <td className="px-3 py-3 text-ink-2">{c.borrower ?? '—'}</td>
                  <td className={`px-3 py-3 ${c.overdue ? 'font-semibold text-warn' : 'text-ink-2'}`}>
                    {c.dueAt ? dateFmt.format(new Date(c.dueAt)) : '—'}
                  </td>
                  {canWrite && (
                    <td className="px-5 py-2 text-right whitespace-nowrap">
                      <button type="button" aria-label={`${c.barcode} düzenle`} onClick={() => setEditing(c.id)}
                        className="inline-flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"><Pencil size={15} aria-hidden /></button>
                      {canDelete && c.status !== 'onLoan' && (
                        <button type="button" aria-label={`${c.barcode} sil`}
                          onClick={() => { if (confirm(`${c.barcode} silinsin mi? Ödünç geçmişi varsa silinmez, kayıttan düşülür.`)) del.mutate(c.id) }}
                          className="inline-flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"><Trash2 size={15} aria-hidden /></button>
                      )}
                    </td>
                  )}
                </tr>
              ))}
            {shown.length === 0 && (
              <tr><td colSpan={6} className="px-5 py-4 text-muted">Bu kitabın fiziksel kopyası yok.</td></tr>
            )}
          </tbody>
        </table>
      </div>
    </Card>
  )
}

const editableStatuses: CopyStatus[] = ['available', 'lost', 'damaged', 'withdrawn']

function CopyEditRow({ copy, workId, onDone }: { copy: CopyDto; workId: number; onDone: () => void }) {
  const update = useUpdateCopy(workId)
  const [location, setLocation] = useState(copy.location ?? '')
  const [note, setNote] = useState(copy.note ?? '')
  const [status, setStatus] = useState<CopyStatus>(copy.status)
  const locked = copy.status === 'onLoan' || copy.status === 'onHold'

  return (
    <tr className="border-t border-line bg-subtle/40">
      <td className="px-5 py-2 font-mono tabular-nums">{copy.barcode}</td>
      <td className="px-3 py-2">
        <input aria-label="Raf" value={location} onChange={(e) => setLocation(e.target.value)} className={`${inputClass} h-9 w-24 text-sm`} />
      </td>
      <td className="px-3 py-2">
        <select aria-label="Durum" value={status} disabled={locked} onChange={(e) => setStatus(e.target.value as CopyStatus)} className={`${inputClass} h-9 text-sm`}>
          {(locked ? [copy.status] : editableStatuses).map((s) => <option key={s} value={s}>{copyStatusLabels[s]}</option>)}
        </select>
      </td>
      <td className="px-3 py-2" colSpan={2}>
        <input aria-label="Not" placeholder="Not (ör. sırtı yıpranmış)" value={note} onChange={(e) => setNote(e.target.value)} className={`${inputClass} h-9 w-full text-sm`} />
        {update.isError && <span role="alert" className="text-xs text-warn">{update.error.message}</span>}
      </td>
      <td className="px-5 py-2 text-right whitespace-nowrap">
        <Button variant="primary" className="h-9 px-3" disabled={update.isPending}
          onClick={() => update.mutate({ id: copy.id, location: location || null, note: note || null, status }, { onSuccess: onDone })}>Kaydet</Button>
        <Button variant="ghost" className="h-9 px-2" onClick={onDone}>Vazgeç</Button>
      </td>
    </tr>
  )
}

function HoldBox({ work }: { work: WorkDetail }) {
  const place = usePlaceMyHold()
  const cancel = useCancelMyHold()
  const copies = work.editions.flatMap((e) => e.copies).filter((c) => ['available', 'onLoan', 'onHold'].includes(c.status))
  if (copies.length === 0 || !work.me) return null
  const hold = work.me.hold
  const available = copies.some((c) => c.status === 'available')

  let text: React.ReactNode
  if (work.me.loanDueAt) text = <>Bu kitap sizde; iade tarihi <b>{dateFmt.format(new Date(work.me.loanDueAt))}</b>.</>
  else if (hold?.readyAt) text = <>Kitabınız ayrıldı ({hold.barcode}). <b>{hold.expiresAt && dateFmt.format(new Date(hold.expiresAt))}</b> tarihine kadar kütüphaneden alın.</>
  else if (hold) text = <>Sıradasınız: <b>{hold.queuePosition}.</b> Kitap iade edilince size ayrılacak.</>
  else if (available) text = 'Rafta var. Ayırtırsanız bir kopya sizin için ayrılır.'
  else text = `Şu an bütün kopyalar ödünçte${work.holdsWaiting > 0 ? `, ${work.holdsWaiting} kişi sırada` : ''}.`

  return (
    <Card className="flex flex-wrap items-center gap-3 px-5 py-4">
      <p className="m-0 min-w-0 flex-1 text-sm text-ink-2">{text}</p>
      {!work.me.loanDueAt && (hold
        ? <Button disabled={cancel.isPending} onClick={() => { if (confirm('Ayırtma iptal edilsin mi?')) cancel.mutate(hold.id) }}>Ayırtmayı iptal et</Button>
        : <Button variant="primary" disabled={place.isPending} onClick={() => place.mutate(work.id)}>{available ? 'Ayırt' : 'Sıraya gir'}</Button>)}
      {(place.error ?? cancel.error) && <p role="alert" className="m-0 w-full text-sm text-warn">{(place.error ?? cancel.error)!.message}</p>}
    </Card>
  )
}
