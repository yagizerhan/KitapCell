import { useState } from 'react'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { ArrowLeft, Trash2 } from 'lucide-react'
import { ApiError } from '../api/client'
import { useCategories, useDeleteWork, useMe, useUpdateWork, useWork } from '../api/hooks'
import type { WorkDetail, WorkUpdate } from '../api/types'
import { Button, Card, Field, PageTitle, inputClass } from '../components/ui'
import { SeriesTagsFields, splitTags, toIndex } from '../components/SeriesTagsFields'

type Form = Omit<WorkUpdate, 'authors' | 'series' | 'seriesIndex' | 'tags'> & { authors: string; series: string; seriesIndex: string; tags: string }

const toNum = (v: string) => (v.trim() === '' || Number.isNaN(Number(v)) ? null : Number(v))

function toForm(w: WorkDetail): Form {
  const e = w.editions[0]
  return {
    title: w.title,
    subtitle: w.subtitle,
    authors: w.authors.join(', '),
    categoryId: w.categoryId,
    description: w.description,
    language: w.language,
    firstPublishedYear: w.year,
    editionId: e?.id ?? 0,
    isbn: e?.isbn13 ?? null,
    publisher: e?.publisher ?? null,
    publishedYear: e?.publishedYear ?? null,
    pageCount: e?.pageCount ?? null,
    series: w.series?.name ?? '',
    seriesIndex: w.series?.index?.toString() ?? '',
    tags: w.tags.map((t) => t.name).join(', '),
  }
}

export function EditBook() {
  const { id } = useParams({ strict: false }) as { id: string }
  const work = useWork(Number(id))
  if (work.isPending) return <p className="text-muted">Yükleniyor…</p>
  if (work.isError) return <p className="text-warn">Kitap bulunamadı.</p>
  return <EditForm work={work.data} />
}

function EditForm({ work }: { work: WorkDetail }) {
  const navigate = useNavigate()
  const me = useMe()
  const categories = useCategories()
  const update = useUpdateWork(work.id)
  const remove = useDeleteWork(work.id)
  const [form, setForm] = useState<Form>(() => toForm(work))
  const set = <K extends keyof Form>(k: K, v: Form[K]) => setForm((f) => ({ ...f, [k]: v }))
  const canDelete = me.data?.permissions.includes('catalog.delete')

  const fieldErrors = update.error instanceof ApiError && update.error.problem?.errors && !Array.isArray(update.error.problem.errors)
    ? update.error.problem.errors : {}

  const submit = (e: React.FormEvent) => {
    e.preventDefault()
    update.mutate(
      {
        ...form, authors: form.authors.split(',').map((a) => a.trim()).filter(Boolean),
        series: form.series.trim() || null, seriesIndex: toIndex(form.seriesIndex), tags: splitTags(form.tags),
      },
      { onSuccess: () => navigate({ to: '/kitap/$id', params: { id: String(work.id) } }) },
    )
  }

  const onDelete = () => {
    if (!confirm(`"${work.title}" bütün kopyaları ve dijital dosyalarıyla silinsin mi? Bu işlem geri alınamaz.`)) return
    remove.mutate(undefined, { onSuccess: () => navigate({ to: '/katalog' }) })
  }

  return (
    <form onSubmit={submit} className="flex max-w-[860px] flex-col gap-6">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/kitap/$id" params={{ id: String(work.id) }} className="inline-flex items-center gap-1.5 no-underline">
          <ArrowLeft size={16} aria-hidden />{work.title}
        </Link>
      </nav>
      <PageTitle>Kitabı düzenle</PageTitle>

      <Card className="grid grid-cols-[repeat(auto-fill,minmax(240px,1fr))] gap-4 p-5">
        <div className="col-span-full"><Field label="Kitap adı"><input required className={inputClass} value={form.title} onChange={(e) => set('title', e.target.value)} /></Field></div>
        <div className="col-span-full"><Field label="Alt başlık"><input className={inputClass} value={form.subtitle ?? ''} onChange={(e) => set('subtitle', e.target.value || null)} /></Field></div>
        <div className="col-span-full"><Field label="Yazar(lar), virgülle"><input className={inputClass} value={form.authors} onChange={(e) => set('authors', e.target.value)} /></Field></div>
        <Field label="Kategori">
          <select className={inputClass} value={form.categoryId} onChange={(e) => set('categoryId', Number(e.target.value))}>
            {categories.data?.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
        </Field>
        <Field label="Dil">
          <select className={inputClass} value={form.language} onChange={(e) => set('language', e.target.value)}>
            <option value="tr">Türkçe</option>
            <option value="en">İngilizce</option>
            <option value="de">Almanca</option>
            <option value="fr">Fransızca</option>
            <option value="other">Diğer</option>
          </select>
        </Field>
        <Field label="İlk yayın yılı"><input inputMode="numeric" className={inputClass} value={form.firstPublishedYear ?? ''} onChange={(e) => set('firstPublishedYear', toNum(e.target.value))} /></Field>
        <Field label="ISBN"><input className={inputClass} value={form.isbn ?? ''} onChange={(e) => set('isbn', e.target.value || null)} /></Field>
        <Field label="Yayınevi"><input className={inputClass} value={form.publisher ?? ''} onChange={(e) => set('publisher', e.target.value || null)} /></Field>
        <Field label="Basım yılı"><input inputMode="numeric" className={inputClass} value={form.publishedYear ?? ''} onChange={(e) => set('publishedYear', toNum(e.target.value))} /></Field>
        <Field label="Sayfa"><input inputMode="numeric" className={inputClass} value={form.pageCount ?? ''} onChange={(e) => set('pageCount', toNum(e.target.value))} /></Field>
        <SeriesTagsFields series={form.series} seriesIndex={form.seriesIndex} tags={form.tags}
          onChange={(p) => setForm((f) => ({ ...f, ...p }))} />
        <div className="col-span-full">
          <Field label="Açıklama">
            <textarea rows={5} className={`${inputClass} h-auto py-2.5`} value={form.description ?? ''} onChange={(e) => set('description', e.target.value || null)} />
          </Field>
        </div>
      </Card>

      {update.isError && (
        <div role="alert" className="text-sm text-warn">
          {update.error.message}
          {Object.values(fieldErrors).flat().map((m) => <div key={m}>{m}</div>)}
        </div>
      )}
      {remove.isError && <p role="alert" className="m-0 text-sm text-warn">{remove.error.message}</p>}

      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" variant="primary" disabled={update.isPending}>Kaydet</Button>
        <Link to="/kitap/$id" params={{ id: String(work.id) }} className="inline-flex h-11 items-center px-3 text-sm no-underline">Vazgeç</Link>
        {canDelete && (
          <Button onClick={onDelete} disabled={remove.isPending} className="ml-auto !text-warn">
            <Trash2 size={16} aria-hidden />Kitabı sil
          </Button>
        )}
      </div>
    </form>
  )
}
