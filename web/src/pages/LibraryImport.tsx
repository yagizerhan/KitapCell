import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { ArrowLeft, Upload } from 'lucide-react'
import { useImportLibrary, useMe } from '../api/hooks'
import type { ImportRow } from '../api/types'
import { statusLabels } from '../components/labels'
import { Button, Card, PageTitle } from '../components/ui'
import { toImportRows, type ImportSource } from '../lib/importCsv'

const sourceLabels: Record<ImportSource, string> = { goodreads: 'Goodreads', storygraph: 'StoryGraph', unknown: 'Tanınmayan biçim' }

/** Goodreads / StoryGraph / KitapCell CSV'sinden kitaplığı içe alma. */
export function LibraryImport() {
  const me = useMe()
  const run = useImportLibrary()
  const [source, setSource] = useState<ImportSource | null>(null)
  const [rows, setRows] = useState<ImportRow[]>([])
  const [createMissing, setCreateMissing] = useState(true)
  const canCreate = me.data?.profile === 'personal' || !!me.data?.permissions.includes('catalog.write')

  const onFile = async (file: File) => {
    run.reset()
    const parsed = toImportRows(await file.text())
    setSource(parsed.source)
    setRows(parsed.rows)
  }
  const counts = rows.reduce<Record<string, number>>((m, r) => ({ ...m, [r.status]: (m[r.status] ?? 0) + 1 }), {})

  return (
    <div className="flex max-w-[860px] flex-col gap-6">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/kitapligim" className="inline-flex items-center gap-1.5 no-underline"><ArrowLeft size={16} aria-hidden />Kitaplığım</Link>
      </nav>
      <PageTitle sub="Okuma geçmişini başka uygulamadan getir: durum, puan, yorum, okuma tarihleri ve raflar.">İçe aktar</PageTitle>

      <Card className="flex flex-col gap-3 p-5 text-sm text-ink-2">
        <p className="m-0"><b className="text-ink">Goodreads:</b> My Books → Import and export → Export Library. İnen <code>goodreads_library_export.csv</code> dosyasını seç.</p>
        <p className="m-0"><b className="text-ink">StoryGraph:</b> Manage Account → Export StoryGraph Library.</p>
        <p className="m-0"><b className="text-ink">KitapCell:</b> Kitaplığım → Dışa aktar ile alınan dosya da buradan geri yüklenir.</p>
        <label className="inline-flex h-11 w-fit cursor-pointer items-center gap-2 rounded-[10px] bg-accent px-4 font-semibold text-white">
          <Upload size={16} aria-hidden />CSV dosyası seç
          <input type="file" accept=".csv,text/csv" className="sr-only" onChange={(e) => { const f = e.target.files?.[0]; if (f) void onFile(f); e.target.value = '' }} />
        </label>
      </Card>

      {source && (
        <Card className="flex flex-col gap-4 p-5">
          <p className="m-0 text-sm">
            <b>{sourceLabels[source]}</b> · {rows.length} kitap
            {Object.entries(counts).map(([s, n]) => <span key={s} className="text-muted"> · {statusLabels[s as keyof typeof statusLabels]} {n}</span>)}
          </p>
          {rows.length === 0 && <p className="m-0 text-sm text-warn">Dosyada kitap bulunamadı. İlk satırda “Title” sütunu olmalı.</p>}
          {rows.length > 0 && (
            <>
              <ul className="m-0 max-h-[280px] list-none overflow-y-auto rounded-[10px] border border-line p-0 text-[13px]">
                {rows.slice(0, 200).map((r, i) => (
                  <li key={i} className="flex gap-3 border-b border-line px-3 py-1.5 last:border-0">
                    <span className="min-w-0 flex-1 truncate">{r.title} <span className="text-muted">· {r.authors[0]}</span></span>
                    <span className="text-muted">{statusLabels[r.status]}</span>
                    {r.rating && <span className="tabular-nums">★ {r.rating.toLocaleString('tr-TR')}</span>}
                  </li>
                ))}
              </ul>
              {canCreate ? (
                <label className="flex items-center gap-2 text-sm">
                  <input type="checkbox" checked={createMissing} onChange={(e) => setCreateMissing(e.target.checked)} />
                  Katalogda olmayan kitapları kataloğa ekle (kopyasız; kapak ve ayrıntı sonradan ISBN ile doldurulabilir)
                </label>
              ) : (
                <p className="m-0 text-[13px] text-muted">Katalogda olmayan kitaplar atlanır; kütüphaneciden eklemesini isteyebilirsin.</p>
              )}
              <div className="flex items-center gap-3">
                <Button variant="primary" disabled={run.isPending} onClick={() => run.mutate({ rows, createMissing: canCreate && createMissing })}>
                  {run.isPending ? 'Aktarılıyor…' : `${rows.length} kitabı aktar`}
                </Button>
                {run.isPending && <span className="text-sm text-muted">Büyük kitaplıklarda bir dakika sürebilir.</span>}
              </div>
            </>
          )}
          {run.error && <p role="alert" className="m-0 text-sm text-warn">{run.error.message}</p>}
          {run.data && (
            <div role="status" className="flex flex-col gap-1 rounded-[10px] bg-ok-soft p-3 text-sm text-ok">
              <b>Tamam: {run.data.matched} kitap kitaplığına işlendi{run.data.created > 0 && `, ${run.data.created} tanesi kataloğa yeni eklendi`}.</b>
              {run.data.skipped > 0 && (
                <details className="text-ink-2">
                  <summary>{run.data.skipped} kitap katalogda bulunamadığı için atlandı</summary>
                  <ul className="m-0 mt-1 pl-5">{run.data.skippedTitles.map((t, i) => <li key={i}>{t}</li>)}</ul>
                </details>
              )}
              <Link to="/kitapligim">Kitaplığıma git</Link>
            </div>
          )}
        </Card>
      )}
    </div>
  )
}
