import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { Plus, Search } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useCategories, useMe, useWorks } from '../api/hooks'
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
  const works = useWorks(q.trim() || undefined, availability, categoryId)
  const categories = useCategories()
  const me = useMe()

  return (
    <div className="flex flex-col gap-5">
      <label className="flex h-11 items-center gap-2.5 rounded-[10px] border border-line-strong bg-surface px-3.5 text-muted">
        <Search size={18} aria-hidden />
        <span className="sr-only">Katalogda ara</span>
        <input
          type="search"
          value={q}
          onChange={(e) => setQ(e.target.value)}
          placeholder="Kitap, yazar, ISBN veya barkod ara"
          className="min-w-0 flex-1 border-0 bg-transparent text-[15px] text-ink outline-none"
        />
      </label>

      <div className="flex flex-wrap items-end justify-between gap-3">
        <PageTitle sub={works.data ? `${works.data.total} kitap` : ' '}>Katalog</PageTitle>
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
      </div>

      {works.isError && <p className="text-warn">Katalog yüklenemedi: {works.error.message}</p>}

      <div className="grid grid-cols-[repeat(auto-fill,minmax(156px,1fr))] gap-x-6 gap-y-7">
        {works.data?.items.map((w) => (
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
      {works.data && works.data.items.length === 0 && (
        <p className="rounded-[14px] border border-dashed border-line-strong p-10 text-center text-muted">Aramaya uyan kitap yok.</p>
      )}
    </div>
  )
}
