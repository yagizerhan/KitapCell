import { Link } from '@tanstack/react-router'
import { coverUrl } from '../api/client'
import { useMyReading } from '../api/hooks'
import { BookCover } from './ui'

/** Son okunan, bitirilmemiş e-kitaplar. Liste boşsa hiçbir şey göstermez. */
export function ContinueReading() {
  const reading = useMyReading()
  const items = reading.data ?? []
  if (items.length === 0) return null

  return (
    <section aria-labelledby="continue-reading" className="flex flex-col gap-3">
      <h2 id="continue-reading" className="m-0 text-lg font-semibold">Okumaya devam et</h2>
      <div className="grid grid-cols-[repeat(auto-fill,minmax(132px,1fr))] gap-4">
        {items.map((r) => (
          <Link key={r.fileId} to="/oku/$fileId" params={{ fileId: String(r.fileId) }} className="flex flex-col gap-2 text-ink no-underline">
            <BookCover title={r.title} author={r.authors[0]} src={r.hasCover ? coverUrl(r.editionId) : null} />
            <div className="h-1 overflow-hidden rounded-full bg-subtle">
              <div className="h-full rounded-full bg-accent" style={{ width: `${Math.round(r.percent * 100)}%` }} />
            </div>
            <span className="line-clamp-2 text-sm font-medium leading-snug">{r.title}</span>
            <span className="-mt-1.5 text-xs text-muted">%{Math.round(r.percent * 100)} · {r.format.toUpperCase()}</span>
          </Link>
        ))}
      </div>
    </section>
  )
}
