import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useSearch } from '@tanstack/react-router'
import { CheckSquare, Download, Plus, Search, X } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useBulkUpdate, useCategories, useMe, useSeries, useTags, useWorks, type WorkSort } from '../api/hooks'
import type { Availability } from '../api/types'
import { BookCover, Button, PageTitle, Pill, inputClass } from '../components/ui'

export interface CatalogSearch { tagId?: number; seriesId?: number; authorId?: number; sort?: WorkSort }

const num = (v: unknown) => (typeof v === 'number' || (typeof v === 'string' && v !== '') ? Number(v) || undefined : undefined)

export const validateCatalogSearch = (s: Record<string, unknown>): CatalogSearch => ({
  tagId: num(s.tagId), seriesId: num(s.seriesId), authorId: num(s.authorId),
  sort: typeof s.sort === 'string' ? (s.sort as WorkSort) : undefined,
})

const filters: { value: Availability; label: string }[] = [
  { value: 'any', label: 'Tümü' },
  { value: 'available', label: 'Rafta' },
  { value: 'onLoan', label: 'Ödünçte' },
  { value: 'digital', label: 'Dijital' },
]

export function Catalog() {
  const [q, setQ] = useState('')
  const [availability, setAvailability] = useState<Availability>('any')
  const [categoryId, setCategoryId] = useState<number | undefined>()
  const search = useSearch({ strict: false }) as CatalogSearch
  const navigate = useNavigate()
  const [savedSort, setSort] = useState<WorkSort>(() => {
    try { return (localStorage.getItem('kitapcell.sort') as WorkSort | null) ?? 'new' } catch { return 'new' }
  })
  const sort = search.sort ?? savedSort
  const works = useWorks(q.trim() || undefined, availability, categoryId, sort,
    { tagId: search.tagId, seriesId: search.seriesId, authorId: search.authorId })
  const tags = useTags()
  const series = useSeries()
  const [selecting, setSelecting] = useState(false)
  const [selected, setSelected] = useState<Set<number>>(new Set())
  const setFilter = (patch: Partial<CatalogSearch>) => void navigate({ to: '/katalog', search: { ...search, ...patch } })
  const items = works.data?.pages.flatMap((p) => p.items) ?? []
  const total = works.data?.pages[0]?.total
  const searchBox = useRef<HTMLInputElement>(null)
  const more = useRef<HTMLDivElement>(null)

  // "/" tuşu aramaya odaklar (yazı yazılan bir alandayken değil).
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const t = e.target as HTMLElement
      if (e.key === '/' && !['INPUT', 'TEXTAREA', 'SELECT'].includes(t.tagName) && !t.isContentEditable) {
        e.preventDefault()
        searchBox.current?.focus()
      }
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [])

  // Listenin sonuna gelince sonraki sayfa kendiliğinden yüklenir.
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = works
  useEffect(() => {
    const el = more.current
    if (!el) return
    const io = new IntersectionObserver((entries) => {
      if (entries[0]?.isIntersecting && hasNextPage && !isFetchingNextPage) void fetchNextPage()
    }, { rootMargin: '400px' })
    io.observe(el)
    return () => io.disconnect()
  }, [hasNextPage, isFetchingNextPage, fetchNextPage])

  const changeSort = (s: WorkSort) => {
    setSort(s)
    if (search.sort) setFilter({ sort: undefined })
    try { localStorage.setItem('kitapcell.sort', s) } catch { /* gizli pencere */ }
  }
  const categories = useCategories()
  const me = useMe()

  return (
    <div className="flex flex-col gap-5">
      <label className="flex h-11 items-center gap-2.5 rounded-[10px] border border-line-strong bg-surface px-3.5 text-muted">
        <Search size={18} aria-hidden />
        <span className="sr-only">Katalogda ara</span>
        <input
          ref={searchBox}
          type="search"
          value={q}
          onChange={(e) => setQ(e.target.value)}
          placeholder="Kitap, yazar, ISBN veya barkod ara  ( / )"
          className="min-w-0 flex-1 border-0 bg-transparent text-[15px] text-ink outline-none"
        />
      </label>

      <div className="flex flex-wrap items-end justify-between gap-3">
        <PageTitle sub={total !== undefined ? `${total} kitap` : ' '}>Katalog</PageTitle>
        {me.data?.permissions.includes('catalog.write') && (
          <button type="button" aria-pressed={selecting} onClick={() => { setSelecting((v) => !v); setSelected(new Set()) }}
            className={`inline-flex h-11 items-center gap-2 rounded-[10px] border px-4 text-sm font-medium ${selecting ? 'border-accent bg-accent-soft text-accent-ink' : 'border-line-strong bg-surface text-ink hover:bg-subtle'}`}>
            <CheckSquare size={16} aria-hidden />Seç
          </button>
        )}
        {me.data?.permissions.includes('catalog.write') && (
          <a href="/api/v1/works/export.csv" download className="ml-auto inline-flex h-11 items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink no-underline hover:bg-subtle">
            <Download size={16} aria-hidden />CSV
          </a>
        )}
        {me.data?.permissions.includes('catalog.write') && (
          <Link to="/kitap-ekle" className="inline-flex h-11 items-center gap-2 rounded-[10px] bg-accent px-4.5 text-sm font-semibold text-white no-underline">
            <Plus size={18} aria-hidden />Kitap ekle
          </Link>
        )}
      </div>

      <div className="flex flex-wrap items-center gap-2">
        {filters.map((f) => (
          <button
            key={f.value}
            type="button"
            aria-pressed={availability === f.value}
            onClick={() => setAvailability(f.value)}
            className={`h-9 rounded-full border px-3.5 text-[13px] font-medium ${
              availability === f.value ? 'border-inverse bg-inverse text-inverse-ink' : 'border-line-strong bg-surface text-ink'
            }`}
          >
            {f.label}
          </button>
        ))}
        <span aria-hidden className="mx-1 h-6 w-px bg-line-strong" />
        <label className="sr-only" htmlFor="kategori">Kategori</label>
        <select
          id="kategori"
          value={categoryId ?? ''}
          onChange={(e) => setCategoryId(e.target.value ? Number(e.target.value) : undefined)}
          className="h-9 rounded-lg border border-line-strong bg-surface px-3 text-[13px] text-ink"
        >
          <option value="">Bütün kategoriler</option>
          {categories.data?.map((c) => (
            <option key={c.id} value={c.id}>{c.name} ({c.workCount})</option>
          ))}
        </select>
        {(tags.data?.length ?? 0) > 0 && (
          <select aria-label="Etiket" value={search.tagId ?? ''} onChange={(e) => setFilter({ tagId: e.target.value ? Number(e.target.value) : undefined })}
            className="h-9 rounded-lg border border-line-strong bg-surface px-3 text-[13px] text-ink">
            <option value="">Bütün etiketler</option>
            {tags.data?.map((t) => <option key={t.id} value={t.id}>#{t.name} ({t.workCount})</option>)}
          </select>
        )}
        {(series.data?.length ?? 0) > 0 && (
          <select aria-label="Seri" value={search.seriesId ?? ''}
            onChange={(e) => setFilter({ seriesId: e.target.value ? Number(e.target.value) : undefined, sort: e.target.value ? 'series' : undefined })}
            className="h-9 rounded-lg border border-line-strong bg-surface px-3 text-[13px] text-ink">
            <option value="">Bütün seriler</option>
            {series.data?.map((x) => <option key={x.id} value={x.id}>{x.name} ({x.workCount})</option>)}
          </select>
        )}
        {search.authorId && (
          <button type="button" onClick={() => setFilter({ authorId: undefined })}
            className="inline-flex h-9 items-center gap-1 rounded-full bg-accent-soft px-3 text-[13px] font-medium text-accent-ink">
            Yazar filtresi <X size={14} aria-label="Kaldır" />
          </button>
        )}
        <label className="sr-only" htmlFor="siralama">Sıralama</label>
        <select
          id="siralama"
          value={sort}
          onChange={(e) => changeSort(e.target.value as WorkSort)}
          className="h-9 rounded-lg border border-line-strong bg-surface px-3 text-[13px] text-ink sm:ml-auto"
        >
          <option value="new">Yeni eklenen</option>
          <option value="title">Ada göre (A–Z)</option>
          <option value="author">Yazara göre</option>
          <option value="year">Yayın yılı (yeni → eski)</option>
          <option value="rating">En beğenilen</option>
          <option value="series">Seri sırasına göre</option>
        </select>
      </div>

      {works.isError && <p className="text-warn">Katalog yüklenemedi: {works.error.message}</p>}
      {selecting && <BulkBar selected={[...selected]} onDone={() => { setSelected(new Set()); setSelecting(false) }}
        onSelectAll={() => setSelected(new Set(items.map((w) => w.id)))} />}

      <div className="grid grid-cols-[repeat(auto-fill,minmax(156px,1fr))] gap-x-6 gap-y-7">
        {items.map((w) => (
          <Link key={w.id} to="/kitap/$id" params={{ id: String(w.id) }}
            onClick={(e) => {
              if (!selecting) return
              e.preventDefault()
              setSelected((s) => { const n = new Set(s); if (n.has(w.id)) n.delete(w.id); else n.add(w.id); return n })
            }}
            aria-pressed={selecting ? selected.has(w.id) : undefined}
            className={`relative flex flex-col gap-2.5 text-ink no-underline ${selecting && selected.has(w.id) ? 'rounded-lg outline-2 outline-offset-4 outline-accent' : ''}`}>
            {selecting && (
              <span aria-hidden className={`absolute left-2 top-2 z-10 grid size-6 place-items-center rounded-md border-2 text-xs font-bold ${selected.has(w.id) ? 'border-accent bg-accent text-white' : 'border-white bg-black/30'}`}>
                {selected.has(w.id) ? '✓' : ''}
              </span>
            )}
            <BookCover title={w.title} author={w.authors[0]} src={w.coverEditionId ? coverUrl(w.coverEditionId) : null} />
            <div className="flex flex-col gap-1">
              <span className="text-sm font-semibold leading-snug">{w.title}</span>
              {w.series && <span className="text-xs text-muted">{w.series}{w.seriesIndex != null ? ` #${w.seriesIndex.toLocaleString('tr-TR')}` : ''}</span>}
              <span className="text-[13px] text-muted">{w.authors.join(', ')}</span>
              <span className="mt-1 flex flex-wrap gap-1.5">
                {w.copiesTotal === 0 ? null : w.copiesAvailable > 0 ? (
                  <Pill tone="ok">Rafta · {w.copiesAvailable}/{w.copiesTotal}</Pill>
                ) : (
                  <Pill tone="neutral">Ödünçte</Pill>
                )}
                {w.hasDigital && <Pill tone="neutral" dot={false}>E-kitap</Pill>}
              </span>
            </div>
          </Link>
        ))}
      </div>
      <div ref={more} aria-hidden className="h-px" />
      {hasNextPage && (
        <div className="flex justify-center">
          <button type="button" onClick={() => void fetchNextPage()} disabled={isFetchingNextPage}
            className="h-10 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink hover:bg-subtle">
            {isFetchingNextPage ? 'Yükleniyor…' : `Daha fazla göster (${items.length} / ${total})`}
          </button>
        </div>
      )}
      {works.data && items.length === 0 && (
        <p className="rounded-[14px] border border-dashed border-line-strong p-10 text-center text-muted">Aramaya uyan kitap yok.</p>
      )}
    </div>
  )
}

/** Seçili kitaplara toplu kategori, etiket ve seri. */
function BulkBar({ selected, onDone, onSelectAll }: { selected: number[]; onDone: () => void; onSelectAll: () => void }) {
  const bulk = useBulkUpdate()
  const categories = useCategories()
  const [categoryId, setCategoryId] = useState('')
  const [addTags, setAddTags] = useState('')
  const [removeTags, setRemoveTags] = useState('')
  const [series, setSeries] = useState('')
  const split = (v: string) => v.split(',').map((x) => x.trim()).filter(Boolean)
  return (
    <form className="sticky top-2 z-20 flex flex-wrap items-end gap-2 rounded-[14px] border border-accent bg-surface p-3 shadow-lg"
      onSubmit={(e) => {
        e.preventDefault()
        bulk.mutate({
          workIds: selected, categoryId: categoryId ? Number(categoryId) : null, addTags: split(addTags), removeTags: split(removeTags),
          series: series.trim() || null,
        }, { onSuccess: onDone })
      }}>
      <span className="self-center text-sm font-semibold">{selected.length} kitap seçili</span>
      <button type="button" onClick={onSelectAll} className="self-center text-[13px] text-accent-ink">Görünenlerin hepsi</button>
      <select aria-label="Kategori yap" value={categoryId} onChange={(e) => setCategoryId(e.target.value)} className={`${inputClass} h-9 w-auto text-[13px]`}>
        <option value="">Kategori değişmesin</option>
        {categories.data?.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
      </select>
      <input aria-label="Etiket ekle" value={addTags} onChange={(e) => setAddTags(e.target.value)} placeholder="Etiket ekle (virgülle)" className={`${inputClass} h-9 w-44 text-[13px]`} />
      <input aria-label="Etiket kaldır" value={removeTags} onChange={(e) => setRemoveTags(e.target.value)} placeholder="Etiket kaldır" className={`${inputClass} h-9 w-36 text-[13px]`} />
      <input aria-label="Seri" value={series} onChange={(e) => setSeries(e.target.value)} placeholder="Seriye ekle" className={`${inputClass} h-9 w-36 text-[13px]`} />
      <Button type="submit" variant="primary" className="h-9 px-3 text-[13px]" disabled={selected.length === 0 || bulk.isPending}>Uygula</Button>
      {bulk.error && <span role="alert" className="text-[13px] text-warn">{bulk.error.message}</span>}
    </form>
  )
}
