import { Link, useParams } from '@tanstack/react-router'
import { ArrowLeft, BookOpenText, Trash2, Upload } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useDeleteFile, useMe, useUploadCover, useUploadFile, useWork } from '../api/hooks'
import type { CopyDto, WorkDetail } from '../api/types'
import { BookCover, Card, Pill } from '../components/ui'

const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long' })

function CopyStatusPill({ copy }: { copy: CopyDto }) {
  if (copy.overdue) return <Pill tone="warn">Gecikmiş</Pill>
  if (copy.status === 'available') return <Pill tone="ok">Rafta</Pill>
  if (copy.status === 'onLoan') return <Pill tone="neutral">Ödünçte</Pill>
  return <Pill tone="neutral">{copy.status}</Pill>
}

export function BookDetail() {
  const { id } = useParams({ strict: false }) as { id: string }
  const work = useWork(Number(id))
  const me = useMe()
  const uploadCover = useUploadCover(Number(id))

  if (work.isPending) return <p className="text-muted">Yükleniyor…</p>
  if (work.isError) return <p className="text-warn">Kitap bulunamadı.</p>

  const w = work.data
  const copies = w.editions.flatMap((e) => e.copies)
  const available = copies.filter((c) => c.status === 'available').length
  const edition = w.editions[0]

  return (
    <div className="flex flex-col gap-7">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/katalog" className="inline-flex items-center gap-1.5 no-underline">
          <ArrowLeft size={16} aria-hidden />Katalog
        </Link>
      </nav>

      <div className="flex flex-wrap items-start gap-10">
        <div className="flex flex-[0_1_260px] flex-col gap-3">
          <BookCover title={w.title} author={w.authors[0]} size="lg" src={edition?.hasCover ? `${coverUrl(edition.id)}?v=${uploadCover.submittedAt}` : null} />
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
            <p className="m-0 text-[15px] text-accent-ink">{w.authors.join(', ')}</p>
          </div>
          {w.description && <p className="m-0 max-w-[680px] text-base leading-relaxed text-ink-2">{w.description}</p>}

          <dl className="m-0 grid grid-cols-[repeat(auto-fill,minmax(160px,1fr))] gap-x-6 gap-y-4 rounded-xl border border-line bg-surface px-5 py-4">
            <Meta label="Yayınevi" value={edition?.publisher} />
            <Meta label="İlk yayın" value={w.year} />
            <Meta label="Sayfa" value={edition?.pageCount} />
            <Meta label="Dil" value={w.language === 'tr' ? 'Türkçe' : w.language} />
            <Meta label="ISBN" value={edition?.isbn13} />
          </dl>

          <DigitalFiles work={w} canWrite={!!me.data?.permissions.includes('catalog.write')} canDelete={!!me.data?.permissions.includes('catalog.delete')} />

          <Card className="overflow-hidden">
            <h2 className="m-0 border-b border-line px-5 py-3.5 text-base font-semibold">
              Fiziksel kopyalar <span className="font-medium text-muted">· {available} rafta, {copies.length - available} ödünçte</span>
            </h2>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[560px] border-collapse text-sm">
                <thead>
                  <tr className="text-left text-xs text-muted">
                    <th className="px-5 py-2.5 font-semibold">Barkod</th>
                    <th className="px-3 py-2.5 font-semibold">Raf</th>
                    <th className="px-3 py-2.5 font-semibold">Durum</th>
                    <th className="px-3 py-2.5 font-semibold">Kimde</th>
                    <th className="px-5 py-2.5 font-semibold">İade tarihi</th>
                  </tr>
                </thead>
                <tbody>
                  {copies.map((c) => (
                    <tr key={c.id} className="border-t border-line">
                      <td className="px-5 py-3 font-mono tabular-nums">{c.barcode}</td>
                      <td className="px-3 py-3 text-ink-2">{c.location ?? '—'}</td>
                      <td className="px-3 py-3"><CopyStatusPill copy={c} /></td>
                      <td className="px-3 py-3 text-ink-2">{c.borrower ?? '—'}</td>
                      <td className={`px-5 py-3 ${c.overdue ? 'font-semibold text-warn' : 'text-ink-2'}`}>
                        {c.dueAt ? dateFmt.format(new Date(c.dueAt)) : '—'}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        </div>
      </div>
    </div>
  )
}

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
  if (files.length === 0 && !canWrite) return null

  return (
    <Card className="flex flex-col gap-3 px-5 py-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="m-0 text-base font-semibold">E-kitap</h2>
        {canWrite && edition && (
          <label className="inline-flex h-9 cursor-pointer items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-3 text-sm font-medium text-ink hover:bg-subtle">
            <Upload size={16} aria-hidden />{upload.isPending ? 'Yükleniyor…' : 'EPUB / PDF yükle'}
            <input
              type="file"
              accept=".epub,.pdf,application/epub+zip,application/pdf"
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
      {files.length === 0 ? (
        <p className="m-0 text-sm text-muted">Bu kitabın dijital kopyası yok.</p>
      ) : (
        <ul className="m-0 flex list-none flex-col gap-2 p-0">
          {files.map((f) => (
            <li key={f.id} className="flex flex-wrap items-center gap-3">
              <Link to="/oku/$fileId" params={{ fileId: String(f.id) }}
                className="inline-flex h-10 items-center gap-2 rounded-[10px] bg-accent px-4 text-sm font-semibold text-white no-underline">
                <BookOpenText size={18} aria-hidden />Oku
              </Link>
              <span className="text-sm text-ink-2">{f.format.toUpperCase()} · {sizeFmt(f.sizeBytes)}</span>
              {canDelete && (
                <button type="button" aria-label="Dosyayı sil"
                  onClick={() => { if (confirm('Dijital dosya silinsin mi? Okuma ilerlemeleri de silinir.')) del.mutate(f.id) }}
                  className="ml-auto flex size-9 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle">
                  <Trash2 size={16} aria-hidden />
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
