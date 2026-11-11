import { useState } from 'react'
import { Link, useParams } from '@tanstack/react-router'
import { ArrowLeft, Heart, MessageCircle, Search, Trash2 } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useAddComment, useDeleteComment, useFeed, useFollow, usePeople, useProfile, useToggleLike } from '../api/hooks'
import type { ActivityDto } from '../api/types'
import { Stars } from '../components/BookSocial'
import { ago } from '../components/NotificationItem'
import { WorkStrip } from '../components/WorkStrip'
import { BookCover, Button, Card, PageTitle, inputClass } from '../components/ui'

const verbs: Record<ActivityDto['kind'], string> = {
  started: 'okumaya başladı', finished: 'bitirdi', rated: 'puan verdi', reviewed: 'hakkında yazdı', abandoned: 'yarım bıraktı',
  wantToRead: 'okumak istiyor', listShared: 'bir liste paylaştı', followed: 'takip etmeye başladı',
}

/** Okuma akışı: takip ettiklerin ya da bütün kütüphane; sağda okur arama. */
export function Feed() {
  const [scope, setScope] = useState<'following' | 'all'>('following')
  const feed = useFeed(scope)
  const items = feed.data?.pages.flat() ?? []
  return (
    <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_320px]">
      <div className="flex min-w-0 flex-col gap-4">
        <div className="flex flex-wrap items-end gap-3">
          <PageTitle sub="Okurların başladığı, bitirdiği ve yazdığı kitaplar.">Akış</PageTitle>
          <div role="tablist" aria-label="Akış" className="ml-auto flex gap-1.5">
            {([['following', 'Takip ettiklerim'], ['all', 'Herkes']] as const).map(([s, l]) => (
              <button key={s} type="button" role="tab" aria-selected={scope === s} onClick={() => setScope(s)}
                className={`h-9 rounded-full border px-3.5 text-[13px] font-medium ${scope === s ? 'border-inverse bg-inverse text-inverse-ink' : 'border-line-strong bg-surface text-ink'}`}>{l}</button>
            ))}
          </div>
        </div>
        {feed.isError && <p className="text-warn">Akış yüklenemedi.</p>}
        {feed.data && items.length === 0 && (
          <Card className="p-6 text-sm text-muted">
            {scope === 'following' ? 'Henüz kimseyi takip etmiyorsun ya da takip ettiklerin bir şey paylaşmadı. Sağdan okur bul ya da “Herkes”e bak.' : 'Henüz paylaşılan bir okuma yok.'}
          </Card>
        )}
        {items.map((a) => <ActivityCard key={a.id} a={a} />)}
        {feed.hasNextPage && <Button className="self-center" disabled={feed.isFetchingNextPage} onClick={() => void feed.fetchNextPage()}>Daha eski</Button>}
      </div>
      <People />
    </div>
  )
}

function People() {
  const [q, setQ] = useState('')
  const people = usePeople(q.trim())
  const follow = useFollow()
  return (
    <Card className="flex h-fit flex-col gap-3 p-4">
      <h2 className="m-0 text-base font-semibold">Okurlar</h2>
      <label className="flex h-10 items-center gap-2 rounded-[10px] border border-line-strong px-3 text-muted">
        <Search size={16} aria-hidden /><span className="sr-only">Okur ara</span>
        <input type="search" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Ad ile ara" className="min-w-0 flex-1 border-0 bg-transparent text-sm text-ink outline-none" />
      </label>
      <ul className="m-0 flex list-none flex-col gap-1 p-0">
        {(people.data ?? []).filter((p) => !p.isMe).map((p) => (
          <li key={p.id} className="flex items-center gap-2.5 py-1">
            <Avatar name={p.name} />
            <Link to="/okur/$id" params={{ id: String(p.id) }} className="flex min-w-0 flex-1 flex-col text-ink no-underline">
              <span className="truncate text-sm font-medium">{p.name}</span>
              <span className="text-xs text-muted">{p.read} kitap · {p.followers} takipçi</span>
            </Link>
            <Button className="h-8 px-2.5 text-xs" variant={p.following ? 'secondary' : 'primary'} disabled={follow.isPending}
              onClick={() => follow.mutate({ id: p.id, follow: !p.following })}>{p.following ? 'Takiptesin' : 'Takip et'}</Button>
          </li>
        ))}
      </ul>
      {people.data?.filter((p) => !p.isMe).length === 0 && <p className="m-0 text-sm text-muted">Okur bulunamadı.</p>}
      {follow.error && <p role="alert" className="m-0 text-sm text-warn">{follow.error.message}</p>}
    </Card>
  )
}

export function Avatar({ name, size = 32 }: { name: string; size?: number }) {
  return (
    <span aria-hidden className="grid shrink-0 place-items-center rounded-full bg-accent-soft font-semibold text-accent-ink" style={{ width: size, height: size, fontSize: size * 0.38 }}>
      {name.split(' ').map((p) => p[0]).join('').slice(0, 2).toLocaleUpperCase('tr-TR')}
    </span>
  )
}

export function ActivityCard({ a }: { a: ActivityDto }) {
  const like = useToggleLike()
  const comment = useAddComment()
  const delComment = useDeleteComment()
  const [open, setOpen] = useState(false)
  const [text, setText] = useState('')
  return (
    <Card className="flex flex-col gap-3 p-4">
      <div className="flex items-center gap-2.5 text-sm">
        <Avatar name={a.userName} />
        <span className="min-w-0 flex-1">
          <Link to="/okur/$id" params={{ id: String(a.userId) }} className="font-semibold text-ink no-underline hover:underline">{a.userName}</Link>{' '}
          <span className="text-ink-2">
            {a.kind === 'followed' && a.targetUserId
              ? <><Link to="/okur/$id" params={{ id: String(a.targetUserId) }} className="no-underline">{a.targetName}</Link> adlı okuru takip etmeye başladı</>
              : verbs[a.kind]}
          </span>
        </span>
        <span className="shrink-0 text-xs text-muted">{ago(a.createdAt)}</span>
      </div>

      {a.workId && (
        <Link to="/kitap/$id" params={{ id: String(a.workId) }} className="flex gap-3 rounded-[10px] bg-subtle/60 p-3 text-ink no-underline">
          <span className="w-[56px] shrink-0 overflow-hidden rounded"><BookCover title={a.title ?? ''} size="sm" src={a.coverEditionId ? coverUrl(a.coverEditionId, 160) : null} /></span>
          <span className="flex min-w-0 flex-col gap-1">
            <span className="font-serif text-base font-semibold leading-tight">{a.title}</span>
            <span className="text-[13px] text-muted">{a.authors.join(', ')}</span>
            {a.rating && <Stars value={a.rating} size={14} />}
            {a.excerpt && <span className="line-clamp-4 whitespace-pre-line text-sm text-ink-2">“{a.excerpt}”</span>}
          </span>
        </Link>
      )}
      {a.listId && (
        <Link to="/liste/$id" params={{ id: String(a.listId) }} className="rounded-[10px] bg-subtle/60 p-3 text-sm font-semibold text-ink no-underline">{a.listName}</Link>
      )}

      <div className="flex items-center gap-4 text-[13px] text-muted">
        <button type="button" aria-pressed={a.likedByMe} disabled={like.isPending} onClick={() => like.mutate(a.id)}
          className={`inline-flex items-center gap-1.5 ${a.likedByMe ? 'text-warn' : 'hover:text-ink'}`}>
          <Heart size={16} aria-hidden className={a.likedByMe ? 'fill-current' : ''} />{a.likes > 0 ? a.likes : ''} Beğen
        </button>
        <button type="button" onClick={() => setOpen((o) => !o)} aria-expanded={open} className="inline-flex items-center gap-1.5 hover:text-ink">
          <MessageCircle size={16} aria-hidden />{a.comments.length > 0 ? a.comments.length : ''} Yorum
        </button>
      </div>

      {(open || a.comments.length > 0) && (
        <div className="flex flex-col gap-2 border-t border-line pt-3">
          {a.comments.slice(open ? 0 : -2).map((c) => (
            <div key={c.id} className="flex items-start gap-2 text-sm">
              <Avatar name={c.userName} size={24} />
              <p className="m-0 min-w-0 flex-1 whitespace-pre-line">
                <Link to="/okur/$id" params={{ id: String(c.userId) }} className="font-semibold text-ink no-underline">{c.userName}</Link>{' '}
                <span className="text-ink-2">{c.text}</span> <span className="text-xs text-muted">· {ago(c.createdAt)}</span>
              </p>
              {c.canDelete && <button type="button" aria-label="Yorumu sil" onClick={() => delComment.mutate(c.id)} className="text-muted hover:text-warn"><Trash2 size={14} /></button>}
            </div>
          ))}
          {!open && a.comments.length > 2 && <button type="button" onClick={() => setOpen(true)} className="self-start text-xs text-accent-ink">Bütün yorumlar</button>}
          {open && (
            <form className="flex gap-2" onSubmit={(e) => {
              e.preventDefault()
              if (text.trim()) comment.mutate({ id: a.id, text: text.trim() }, { onSuccess: () => setText('') })
            }}>
              <input value={text} onChange={(e) => setText(e.target.value)} maxLength={1000} placeholder="Bir şey yaz…" aria-label="Yorum"
                className={`${inputClass} h-9 min-w-0 flex-1 text-sm`} />
              <Button type="submit" className="h-9 px-3 text-sm" disabled={comment.isPending || !text.trim()}>Gönder</Button>
            </form>
          )}
          {comment.error && <p role="alert" className="m-0 text-sm text-warn">{comment.error.message}</p>}
        </div>
      )}
    </Card>
  )
}

export function ProfilePage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const profile = useProfile(Number(id))
  const follow = useFollow()
  if (profile.isPending) return <p className="text-muted">Yükleniyor…</p>
  if (profile.isError) return <p className="text-warn">Bu okurun profili görünmüyor.</p>
  const p = profile.data
  return (
    <div className="flex flex-col gap-6">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/akis" className="inline-flex items-center gap-1.5 no-underline"><ArrowLeft size={16} aria-hidden />Akış</Link>
      </nav>
      <div className="flex flex-wrap items-center gap-4">
        <Avatar name={p.name} size={64} />
        <div className="flex min-w-0 flex-1 flex-col gap-1">
          <h1 className="m-0 text-3xl font-bold">{p.name}</h1>
          <span className="text-sm text-muted">
            {p.readTotal} kitap okudu · bu yıl {p.readThisYear} · {p.followers} takipçi · {p.followingCount} takip
            {p.followsYou && !p.isMe && ' · seni takip ediyor'}
          </span>
        </div>
        {!p.isMe && (
          <Button variant={p.following ? 'secondary' : 'primary'} disabled={follow.isPending}
            onClick={() => follow.mutate({ id: p.id, follow: !p.following }, { onSuccess: () => void profile.refetch() })}>
            {p.following ? 'Takibi bırak' : 'Takip et'}
          </Button>
        )}
      </div>
      {follow.error && <p role="alert" className="m-0 text-sm text-warn">{follow.error.message}</p>}
      <WorkStrip title="Şu an okuyor" works={p.reading} />
      {p.lists.length > 0 && (
        <section className="flex flex-col gap-2">
          <h2 className="m-0 text-base font-semibold">Listeleri</h2>
          <div className="flex flex-wrap gap-2">
            {p.lists.map((l) => (
              <Link key={l.id} to="/liste/$id" params={{ id: String(l.id) }} className="rounded-full border border-line-strong px-3 py-1.5 text-sm text-ink no-underline hover:bg-subtle">
                {l.name} <span className="text-muted">· {l.count}</span>
              </Link>
            ))}
          </div>
        </section>
      )}
      <section className="flex max-w-[720px] flex-col gap-3">
        <h2 className="m-0 text-base font-semibold">Son etkinlik</h2>
        {p.activity.length === 0 && <p className="m-0 text-sm text-muted">Henüz paylaşılan bir şey yok.</p>}
        {p.activity.map((a) => <ActivityCard key={a.id} a={a} />)}
      </section>
    </div>
  )
}
