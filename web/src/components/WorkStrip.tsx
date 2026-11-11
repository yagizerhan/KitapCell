import { Link } from '@tanstack/react-router'
import { coverUrl } from '../api/client'
import { useRelated } from '../api/hooks'
import type { WorkListItem } from '../api/types'
import { BookCover } from './ui'

/** Yatay kaydırılan kapak şeridi: seri, aynı yazar, birlikte okunanlar. */
export function WorkStrip({ title, works, currentId, showIndex = false }: {
  title: string; works: WorkListItem[]; currentId?: number; showIndex?: boolean
}) {
  if (works.length === 0) return null
  return (
    <section className="flex flex-col gap-3">
      <h2 className="m-0 text-base font-semibold">{title}</h2>
      <ul className="m-0 flex list-none gap-4 overflow-x-auto p-0 pb-2">
        {works.map((w) => (
          <li key={w.id} className="w-[112px] shrink-0">
            <Link to="/kitap/$id" params={{ id: String(w.id) }} aria-current={w.id === currentId ? 'page' : undefined}
              className={`flex flex-col gap-1.5 no-underline ${w.id === currentId ? 'opacity-60' : ''}`}>
              <BookCover title={w.title} author={w.authors[0]} size="sm" src={w.coverEditionId ? coverUrl(w.coverEditionId) : null} />
              <span className="line-clamp-2 text-[13px] font-medium leading-snug text-ink">
                {showIndex && w.seriesIndex != null && <span className="text-muted">{w.seriesIndex.toLocaleString('tr-TR')}. </span>}
                {w.title}
              </span>
              <span className="truncate text-xs text-muted">{w.authors[0]}</span>
            </Link>
          </li>
        ))}
      </ul>
    </section>
  )
}

export function RelatedStrips({ workId, seriesName }: { workId: number; seriesName: string | null }) {
  const related = useRelated(workId)
  if (!related.data) return null
  return (
    <div className="flex flex-col gap-6">
      {related.data.series.length > 1 && <WorkStrip title={`Seri: ${seriesName ?? ''}`} works={related.data.series} currentId={workId} showIndex />}
      <WorkStrip title="Yazarın diğer kitapları" works={related.data.sameAuthor} />
      <WorkStrip title="Bunu okuyanlar şunları da okudu" works={related.data.readersAlsoRead} />
    </div>
  )
}
