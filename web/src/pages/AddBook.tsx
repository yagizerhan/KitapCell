import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from '@tanstack/react-router'
import { ArrowLeft, Check, ScanBarcode } from 'lucide-react'
import { ApiError } from '../api/client'
import { lookupIsbn, useCategories, useCreateBook } from '../api/hooks'
import type { BookMetadata, NewBook } from '../api/types'
import { BookCover, Button, Card, Field, PageTitle, Pill, inputClass } from '../components/ui'
import { SeriesTagsFields, splitTags, toIndex } from '../components/SeriesTagsFields'
import { CameraScan } from '../components/CameraScan'
import { EbookImportCard } from '../components/EbookImportCard'

type Form = Omit<NewBook, 'authors' | 'categoryId' | 'series' | 'seriesIndex' | 'tags'> & { authors: string; categoryId: number | ''; series: string; seriesIndex: string; tags: string }

const empty: Form = {
  title: '', subtitle: null, authors: '', categoryId: '', description: null, language: 'tr',
  firstPublishedYear: null, isbn: null, publisher: null, publishedYear: null, pageCount: null,
  copies: 1, location: null, source: 'manual', coverUrl: null, series: '', seriesIndex: '', tags: '',
}

const sourceLabel: Record<BookMetadata['source'], string> = {
  openLibrary: "Open Library'den dolduruldu",
  googleBooks: "Google Books'tan dolduruldu",
  manual: 'Elle girildi',
}

const toNum = (v: string) => (v.trim() === '' ? null : Number(v))

export function AddBook() {
  const navigate = useNavigate()
  const categories = useCategories()
  const create = useCreateBook()
  const [isbn, setIsbn] = useState('')
  const [form, setForm] = useState<Form | null>(null)
  const [lookupState, setLookupState] = useState<{ busy: boolean; message: string | null; existing: { id: number; title: string } | null }>(
    { busy: false, message: null, existing: null },
  )

  const set = <K extends keyof Form>(key: K, value: Form[K]) => setForm((f) => (f ? { ...f, [key]: value } : f))

  async function onLookup(e: FormEvent) {
    e.preventDefault()
    if (!isbn.trim()) return
    setLookupState({ busy: true, message: null, existing: null })
    try {
      const r = await lookupIsbn(isbn.trim())
      const m = r.metadata
      setForm({
        ...empty,
        isbn: r.isbn13,
        title: m?.title ?? r.existingTitle ?? '',
        subtitle: m?.subtitle ?? null,
        authors: m?.authors.join(', ') ?? '',
        publisher: m?.publisher ?? null,
        publishedYear: m?.publishedYear ?? null,
        pageCount: m?.pageCount ?? null,
        description: m?.description ?? null,
        language: m?.language ?? 'tr',
        source: m?.source ?? 'manual',
        coverUrl: m?.coverUrl ?? null,
      })
      setLookupState({
        busy: false,
        existing: r.existingWorkId ? { id: r.existingWorkId, title: r.existingTitle ?? '' } : null,
        message: m ? null : 'Bu ISBN dış kaynaklarda bulunamadı; bilgileri elle doldurabilirsin.',
      })
    } catch (err) {
      setLookupState({ busy: false, existing: null, message: err instanceof ApiError ? err.message : 'Arama başarısız.' })
    }
  }

  async function onSave(e: FormEvent) {
    e.preventDefault()
    if (!form || form.categoryId === '') return
    const result = await create.mutateAsync({
      ...form,
      categoryId: form.categoryId,
      authors: form.authors.split(',').map((a) => a.trim()).filter(Boolean),
      series: form.series.trim() || null, seriesIndex: toIndex(form.seriesIndex), tags: splitTags(form.tags),
    })
    await navigate({ to: '/kitap/$id', params: { id: String(result.workId) } })
  }

  const fieldErrors = create.error instanceof ApiError && create.error.problem?.errors && !Array.isArray(create.error.problem.errors)
    ? Object.values(create.error.problem.errors).flat()
    : []

  return (
    <div className="mx-auto flex max-w-[1040px] flex-col gap-5">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/katalog" className="inline-flex items-center gap-1.5 no-underline"><ArrowLeft size={16} aria-hidden />Katalog</Link>
      </nav>
      <div className="flex flex-wrap items-end justify-between gap-3">
        <PageTitle>Kitap ekle</PageTitle>
        <Link to="/kitap-ekle/toplu" className="text-sm">Çok kitap mı var? ISBN listesiyle toplu ekle →</Link>
      </div>

      <EbookImportCard />

      <Card className="flex flex-col gap-3 px-6 py-5">
        <h2 className="m-0 text-base font-semibold">1 · ISBN ile bul</h2>
        <form onSubmit={onLookup} className="flex flex-wrap gap-2.5">
          <label className="flex h-[52px] flex-[1_1_320px] items-center gap-3 rounded-xl border-2 border-accent bg-bg px-4">
            <ScanBarcode size={22} aria-hidden className="text-accent-ink" />
            <span className="sr-only">ISBN</span>
            <input autoFocus value={isbn} onChange={(e) => setIsbn(e.target.value)} placeholder="978…" className="min-w-0 flex-1 border-0 bg-transparent font-mono text-lg text-ink outline-none" />
          </label>
          <Button type="submit" variant="primary" className="h-[52px] px-6 text-[15px]" disabled={lookupState.busy}>{lookupState.busy ? 'Aranıyor…' : 'Bul'}</Button>
          <CameraScan className="h-[52px]" onCode={(code) => setIsbn(code)} />
          <Button className="h-[52px]" onClick={() => { setForm({ ...empty }); setLookupState({ busy: false, message: null, existing: null }) }}>ISBN'siz elle gir</Button>
        </form>
        <p className="m-0 text-[13px] text-muted">Barkod okuyucuyla ya da telefon kamerasıyla okutabilirsin. Önce Open Library, bulunamazsa Google Books aranır.</p>
        {lookupState.message && <p role="status" className="m-0 text-sm text-warn">{lookupState.message}</p>}
        {lookupState.existing && (
          <p role="status" className="m-0 text-sm text-ink-2">
            Bu ISBN zaten kayıtlı: <Link to="/kitap/$id" params={{ id: String(lookupState.existing.id) }}>{lookupState.existing.title}</Link>. Kaydedersen yeni kopya olarak eklenir.
          </p>
        )}
      </Card>

      {form && (
        <form onSubmit={onSave} className="flex flex-col gap-5">
          <Card className="flex flex-col gap-4 px-6 py-5">
            <div className="flex flex-wrap items-center justify-between gap-2.5">
              <h2 className="m-0 text-base font-semibold">2 · Bilgileri kontrol et</h2>
              {form.source !== 'manual' && <Pill tone="ok" dot={false}><Check size={14} aria-hidden />{sourceLabel[form.source]}</Pill>}
            </div>
            <div className="flex flex-wrap gap-6">
              <div className="w-[180px] flex-none">
                <BookCover title={form.title || 'Kitap adı'} author={form.authors.split(',')[0]} src={form.coverUrl} />
                {form.coverUrl && <p className="m-0 mt-2 text-center text-xs text-muted">Kapak kaydedince indirilecek</p>}
              </div>
              <div className="grid flex-[1_1_420px] content-start gap-x-4 gap-y-3.5 [grid-template-columns:repeat(auto-fill,minmax(220px,1fr))]">
                <div className="col-span-full">
                  <Field label="Kitap adı"><input required className={inputClass} value={form.title} onChange={(e) => set('title', e.target.value)} /></Field>
                </div>
                <Field label="Yazar(lar), virgülle"><input className={inputClass} value={form.authors} onChange={(e) => set('authors', e.target.value)} /></Field>
                <Field label="Kategori">
                  <select required className={inputClass} value={form.categoryId} onChange={(e) => set('categoryId', e.target.value ? Number(e.target.value) : '')}>
                    <option value="">Seç…</option>
                    {categories.data?.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                  </select>
                </Field>
                <Field label="Yayınevi"><input className={inputClass} value={form.publisher ?? ''} onChange={(e) => set('publisher', e.target.value || null)} /></Field>
                <Field label="Basım yılı"><input inputMode="numeric" className={inputClass} value={form.publishedYear ?? ''} onChange={(e) => set('publishedYear', toNum(e.target.value))} /></Field>
                <Field label="Sayfa"><input inputMode="numeric" className={inputClass} value={form.pageCount ?? ''} onChange={(e) => set('pageCount', toNum(e.target.value))} /></Field>
                <SeriesTagsFields series={form.series} seriesIndex={form.seriesIndex} tags={form.tags}
                  onChange={(p) => setForm((f) => (f ? { ...f, ...p } : f))} />
                <Field label="Dil">
                  <select className={inputClass} value={form.language} onChange={(e) => set('language', e.target.value)}>
                    <option value="tr">Türkçe</option><option value="en">İngilizce</option><option value="de">Almanca</option><option value="fr">Fransızca</option>
                  </select>
                </Field>
                <div className="col-span-full">
                  <Field label="Açıklama">
                    <textarea rows={3} className={`${inputClass} h-auto py-2.5`} value={form.description ?? ''} onChange={(e) => set('description', e.target.value || null)} />
                  </Field>
                </div>
              </div>
            </div>
          </Card>

          <Card className="flex flex-col gap-3.5 px-6 py-5">
            <h2 className="m-0 text-base font-semibold">3 · Fiziksel kopyalar</h2>
            <div className="flex flex-wrap gap-3.5">
              <Field label="Adet"><input type="number" min={0} max={200} className={`${inputClass} w-[110px]`} value={form.copies} onChange={(e) => set('copies', Number(e.target.value))} /></Field>
              <Field label="Raf"><input className={`${inputClass} w-[140px]`} value={form.location ?? ''} onChange={(e) => set('location', e.target.value || null)} placeholder="A-07" /></Field>
            </div>
            <p className="m-0 text-[13px] text-muted">Barkodlar kaydedince otomatik verilir (KC-00001 gibi). Sadece e-kitap ekliyorsan adet 0 olabilir.</p>
          </Card>

          {create.isError && (
            <div role="alert" className="text-sm text-warn">
              {create.error.message}
              {fieldErrors.map((m) => <div key={m}>{m}</div>)}
            </div>
          )}
          <div className="flex justify-end gap-2.5">
            <Link to="/katalog" className="inline-flex h-12 items-center rounded-[10px] border border-line-strong bg-surface px-4.5 text-[15px] font-medium text-ink no-underline">Vazgeç</Link>
            <Button type="submit" variant="primary" className="h-12 px-6 text-[15px]" disabled={create.isPending || form.categoryId === ''}>Kaydet</Button>
          </div>
        </form>
      )}
    </div>
  )
}
