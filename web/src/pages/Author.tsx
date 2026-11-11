import { Link, useParams } from '@tanstack/react-router'
import { ArrowLeft } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useAuthor } from '../api/hooks'
import { Stars } from '../components/BookSocial'
import { BookCover, PageTitle } from '../components/ui'

export function AuthorPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const author = useAuthor(Number(id))
  if (author.isPending) return <p className="text-muted">Yükleniyor…</p>
  if (author.isError) return <p className="text-warn">Yazar bulunamadı.</p>
  const a = author.data
  return (
    <div className="flex flex-col gap-6">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/katalog" className="inline-flex items-center gap-1.5 no-underline"><ArrowLeft size={16} aria-hidden />Katalog</Link>
      </nav>
      <PageTitle sub={`Kütüphanede ${a.works.length} kitabı var`}>{a.name}</PageTitle>
      {a.bio && <p className="m-0 max-w-[720px] whitespace-pre-line leading-relaxed text-ink-2">{a.bio}</p>}
      <div className="grid grid-cols-[repeat(auto-fill,minmax(140px,1fr))] gap-x-5 gap-y-6">
        {a.works.map((w) => (
          <Link key={w.id} to="/kitap/$id" params={{ id: String(w.id) }} className="flex flex-col gap-2 text-ink no-underline">
            <BookCover title={w.title} author={a.name} src={w.coverEditionId ? coverUrl(w.coverEditionId) : null} />
            <span className="line-clamp-2 text-sm font-medium leading-snug">{w.title}</span>
            <span className="-mt-1 text-xs text-muted">{[w.year, w.series && `${w.series}${w.seriesIndex != null ? ` #${w.seriesIndex}` : ''}`].filter(Boolean).join(' · ')}</span>
            {w.ratingAvg > 0 && <Stars value={Math.round(w.ratingAvg * 2) / 2} size={13} />}
          </Link>
        ))}
      </div>
    </div>
  )
}
