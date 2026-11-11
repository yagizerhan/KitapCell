import { useEffect, useRef, useState } from 'react'
import { Link } from '@tanstack/react-router'
import { Download, Plus, Search } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useCategories, useMe, useWorks, type WorkSort } from '../api/hooks'
import type { Availability } from '../api/types'
import { BookCover, PageTitle, Pill } from '../components/ui'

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
  const [sort, setSort] = useState<WorkSort>(() => {
    try { return (localStorage.getItem('kitapcell.sort') as WorkSort | null) ?? 'new' } catch { return 'new' }
  })
  const works = useWorks(q.trim() || undefined, availability, categoryId, sort)
  const items = works.data?.pages.flatMap((p) => p.items) ?? []
  const total = works.data?.pages[0]?.total
  const search = useRef<HTMLInputElement>(null)
  const more = useRef<HTMLDivElement>(null)

  // "/" tuşu aramaya odaklar (yazı yazılan bir alandayken değil).
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const t = e.target as HTMLElement
      if (e.key === '/' && !['INPUT', 'TEXTAREA', 'SELECT'].includes(t.tagName) && !t.isContentEditable) {
        e.preventDefault()
        search.current?.focus()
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
          ref={search}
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
        </select>
      </div>

      {works.isError && <p className="text-warn">Katalog yüklenemedi: {works.error.message}</p>}

      <div className="grid grid-cols-[repeat(auto-fill,minmax(156px,1fr))] gap-x-6 gap-y-7">
        {items.map((w) => (
          <Link key={w.id} to="/kitap/$id" params={{ id: String(w.id) }} className="flex flex-col gap-2.5 text-ink no-underline">
            <BookCover title={w.title} author={w.authors[0]} src={w.coverEditionId ? coverUrl(w.coverEditionId) : null} />
            <div className="flex flex-col gap-1">
              <span className="text-sm font-semibold leading-snug">{w.title}</span>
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
