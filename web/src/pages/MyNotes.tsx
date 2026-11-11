import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { Download, Search } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useDeleteAnnotation, useMyAnnotations, useUpdateAnnotation } from '../api/hooks'
import type { Annotation } from '../api/types'
import { BookCover, Button, Card, PageTitle, inputClass } from '../components/ui'
import { highlightColors } from '../components/highlight'

/** Okuyucuda alınan bütün vurgular ve notlar, kitap kitap. Markdown olarak indirilebilir. */
export function MyNotes() {
  const notes = useMyAnnotations()
  const [q, setQ] = useState('')
  const needle = q.trim().toLocaleLowerCase('tr-TR')
  const groups = (notes.data ?? []).map((g) => ({
    ...g,
    items: needle ? g.items.filter((a) => `${a.text ?? ''} ${a.note ?? ''}`.toLocaleLowerCase('tr-TR').includes(needle)) : g.items,
  })).filter((g) => g.items.length > 0)
  const total = (notes.data ?? []).reduce((n, g) => n + g.items.length, 0)

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-end gap-3">
        <PageTitle sub={`${total} vurgu ve not`}>Notlarım</PageTitle>
        <a href="/api/v1/me/annotations?format=md" download
          className="ml-auto inline-flex h-10 items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-3.5 text-sm font-medium text-ink no-underline hover:bg-subtle">
          <Download size={16} aria-hidden />Markdown indir
        </a>
      </div>
      <label className="flex h-11 items-center gap-2.5 rounded-[10px] border border-line-strong bg-surface px-3.5 text-muted">
        <Search size={18} aria-hidden /><span className="sr-only">Notlarda ara</span>
        <input type="search" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Notlarda ara"
          className="min-w-0 flex-1 border-0 bg-transparent text-[15px] text-ink outline-none" />
      </label>
      {notes.data && total === 0 && (
        <p className="m-0 text-sm text-muted">Henüz not yok. E-kitap okurken bir metni seçip renk seçerek vurgulayabilir, not ekleyebilirsin.</p>
      )}
      {groups.map((g) => (
        <section key={g.workId} className="flex flex-col gap-3">
          <Link to="/kitap/$id" params={{ id: String(g.workId) }} className="flex items-center gap-3 text-ink no-underline">
            <span className="w-[40px] shrink-0 overflow-hidden rounded"><BookCover title={g.title} size="sm" src={g.coverEditionId ? coverUrl(g.coverEditionId, 160) : null} /></span>
            <span className="flex flex-col"><span className="font-semibold">{g.title}</span><span className="text-[13px] text-muted">{g.authors.join(', ')}</span></span>
          </Link>
          <div className="flex flex-col gap-2">
            {g.items.map((a) => <NoteCard key={a.id} a={a} />)}
          </div>
        </section>
      ))}
    </div>
  )
}

function NoteCard({ a }: { a: Annotation }) {
  const update = useUpdateAnnotation()
  const del = useDeleteAnnotation()
  const [edit, setEdit] = useState(false)
  const [note, setNote] = useState(a.note ?? '')
  return (
    <Card className="flex flex-col gap-2 px-4 py-3">
      {a.text && (
        <blockquote className="m-0 border-l-4 pl-3 font-serif text-[15px] leading-relaxed text-ink"
          style={{ borderColor: highlightColors[a.color ?? 'yellow'].solid }}>{a.text}</blockquote>
      )}
      {edit ? (
        <form className="flex flex-col gap-2" onSubmit={(e) => { e.preventDefault(); update.mutate({ id: a.id, note: note.trim() || null, color: a.color }, { onSuccess: () => setEdit(false) }) }}>
          <textarea rows={3} value={note} onChange={(e) => setNote(e.target.value)} maxLength={4000} aria-label="Not" className={`${inputClass} h-auto py-2 text-sm`} />
          <div className="flex gap-2"><Button type="submit" className="h-8 px-3 text-[13px]">Kaydet</Button><Button variant="ghost" className="h-8 px-2 text-[13px]" onClick={() => setEdit(false)}>Vazgeç</Button></div>
        </form>
      ) : a.note && <p className="m-0 whitespace-pre-line text-sm text-ink-2">{a.note}</p>}
      <div className="flex items-center gap-3 text-xs text-muted">
        <span>%{Math.round(a.percent * 100)}</span>
        <span>{new Date(a.createdAt).toLocaleDateString('tr-TR')}</span>
        <Link to="/oku/$fileId" params={{ fileId: String(a.fileId) }} search={{ at: a.locator }} className="text-accent-ink">Kitapta aç</Link>
        <button type="button" onClick={() => setEdit(true)} className="text-accent-ink">{a.note ? 'Notu düzenle' : 'Not ekle'}</button>
        <button type="button" onClick={() => { if (confirm('Silinsin mi?')) del.mutate(a.id) }} className="ml-auto hover:text-warn">Sil</button>
      </div>
    </Card>
  )
}
