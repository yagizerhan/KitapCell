import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { useQueryClient } from '@tanstack/react-query'
import { ArrowLeft } from 'lucide-react'
import { api } from '../api/client'
import { lookupIsbn, useCategories } from '../api/hooks'
import type { CreateBookResult, NewBook } from '../api/types'
import { Button, Card, Field, PageTitle, Pill, inputClass } from '../components/ui'
import { extractIsbns } from '../lib/isbn'
import { CameraScan } from '../components/CameraScan'

type RowState = 'waiting' | 'working' | 'added' | 'copy' | 'notFound' | 'error'

interface Row {
  isbn: string
  state: RowState
  title?: string
  workId?: number
  message?: string
}

const stateLabel: Record<RowState, string> = {
  waiting: 'Sırada', working: 'Aranıyor…', added: 'Eklendi', copy: 'Kopya eklendi', notFound: 'Bulunamadı', error: 'Hata',
}

/**
 * ISBN listesiyle toplu ekleme: yapıştır veya barkod okuyucuyla art arda okut. Her ISBN için
 * Open Library → Google Books aranır; kütüphanede zaten varsa o baskıya kopya eklenir.
 * Bulunamayanlar listede kalır, sonra tek tek "Kitap ekle" ile elle girilir.
 */
export function BulkAdd() {
  const qc = useQueryClient()
  const categories = useCategories()
  const [text, setText] = useState('')
  const [categoryId, setCategoryId] = useState<number | ''>('')
  const [copies, setCopies] = useState(1)
  const [location, setLocation] = useState('')
  const [rows, setRows] = useState<Row[]>([])
  const [running, setRunning] = useState(false)
  const isbns = extractIsbns(text)

  const patch = (i: number, p: Partial<Row>) => setRows((rs) => rs.map((r, j) => (j === i ? { ...r, ...p } : r)))

  async function run() {
    if (categoryId === '' || isbns.length === 0) return
    const list: Row[] = isbns.map((isbn) => ({ isbn, state: 'waiting' }))
    setRows(list)
    setRunning(true)
    for (let i = 0; i < list.length; i++) {
      patch(i, { state: 'working' })
      try {
        const r = await lookupIsbn(list[i].isbn)
        const m = r.metadata
        if (!m && !r.existingWorkId) { patch(i, { state: 'notFound' }); continue }
        const body: NewBook = {
          title: m?.title ?? r.existingTitle ?? '', subtitle: m?.subtitle ?? null, authors: m?.authors ?? [],
          categoryId, description: m?.description ?? null, language: m?.language ?? 'tr',
          firstPublishedYear: m?.publishedYear ?? null, isbn: r.isbn13, publisher: m?.publisher ?? null,
          publishedYear: m?.publishedYear ?? null, pageCount: m?.pageCount ?? null, copies,
          location: location.trim() || null, source: m?.source ?? 'manual', coverUrl: m?.coverUrl ?? null,
        }
        const res = await api.post<CreateBookResult>('/works', body)
        patch(i, { state: res.addedToExisting ? 'copy' : 'added', title: body.title, workId: res.workId, message: res.barcodes.join(', ') })
      } catch (e) {
        patch(i, { state: 'error', message: e instanceof Error ? e.message : 'Eklenemedi' })
      }
    }
    setRunning(false)
    void qc.invalidateQueries({ queryKey: ['works'] })
    void qc.invalidateQueries({ queryKey: ['categories'] })
  }

  const done = rows.filter((r) => r.state === 'added' || r.state === 'copy').length
  const failed = rows.filter((r) => r.state === 'notFound' || r.state === 'error')

  return (
    <div className="mx-auto flex max-w-[960px] flex-col gap-5">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/kitap-ekle" className="inline-flex items-center gap-1.5 no-underline"><ArrowLeft size={16} aria-hidden />Kitap ekle</Link>
      </nav>
      <PageTitle sub="ISBN'leri yapıştırın ya da barkod okuyucuyla arka arkaya okutun (her biri yeni satıra).">ISBN listesiyle toplu ekle</PageTitle>

      <Card className="flex flex-col gap-4 p-5">
        <Field label={`ISBN listesi · ${isbns.length} geçerli kod`}>
          <textarea rows={8} value={text} onChange={(e) => setText(e.target.value)} disabled={running} autoFocus
            placeholder={'9789750719387\n978-975-07-0215-4\n0451524934'} className={`${inputClass} h-auto py-2.5 font-mono text-sm`} />
        </Field>
        <CameraScan className="h-10 self-start" label="Kamerayla bir tane daha ekle" onCode={(code) => setText((t) => `${t.trimEnd()}\n${code}\n`.trimStart())} />
        <div className="flex flex-wrap items-end gap-3">
          <Field label="Kategori (hepsi için)">
            <select className={`${inputClass} h-11`} value={categoryId} onChange={(e) => setCategoryId(e.target.value ? Number(e.target.value) : '')}>
              <option value="">Seçin</option>
              {categories.data?.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </Field>
          <Field label="Kopya / ISBN"><input type="number" min={0} max={50} value={copies} onChange={(e) => setCopies(Number(e.target.value))} className={`${inputClass} h-11 w-24`} /></Field>
          <Field label="Raf"><input value={location} onChange={(e) => setLocation(e.target.value)} placeholder="A-07" className={`${inputClass} h-11 w-28`} /></Field>
          <Button variant="primary" className="h-11" disabled={running || categoryId === '' || isbns.length === 0} onClick={() => void run()}>
            {running ? `Ekleniyor… ${done}/${rows.length}` : `${isbns.length} kitabı ekle`}
          </Button>
        </div>
        <p className="m-0 text-xs text-muted">Kategori sonra kitap sayfasından değiştirilebilir. Kapaklar bulunursa kendiliğinden iner.</p>
      </Card>

      {rows.length > 0 && (
        <Card className="overflow-x-auto">
          {!running && <p className="m-0 border-b border-line px-5 py-3 text-sm"><b>{done}</b> eklendi{failed.length > 0 && <>, <b className="text-warn">{failed.length}</b> eklenemedi — bunları <Link to="/kitap-ekle">Kitap ekle</Link> sayfasından elle girebilirsiniz</>}.</p>}
          <table className="w-full min-w-[600px] border-collapse text-sm">
            <tbody>
              {rows.map((r) => (
                <tr key={r.isbn} className="border-t border-line first:border-0">
                  <td className="px-5 py-2 font-mono tabular-nums">{r.isbn}</td>
                  <td className="px-3 py-2">{r.workId ? <Link to="/kitap/$id" params={{ id: String(r.workId) }}>{r.title}</Link> : r.message ?? ''}</td>
                  <td className="px-3 py-2 font-mono text-xs text-muted">{r.workId ? r.message : ''}</td>
                  <td className="px-5 py-2 text-right">
                    <Pill tone={r.state === 'added' || r.state === 'copy' ? 'ok' : r.state === 'notFound' || r.state === 'error' ? 'warn' : 'neutral'}>{stateLabel[r.state]}</Pill>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </Card>
      )}
    </div>
  )
}
