import { useState } from 'react'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { ArrowDown, ArrowLeft, ArrowUp, Globe, Lock, Plus, Trash2 } from 'lucide-react'
import { coverUrl } from '../api/client'
import { useCreateList, useDeleteList, useList, useMyLists, usePublicLists, useRemoveFromList, useReorderList, useUpdateList } from '../api/hooks'
import type { BookListSummary } from '../api/types'
import { BookCover, Button, Card, PageTitle, inputClass } from '../components/ui'

/** Listelerim + kütüphanedeki herkese açık okuma listeleri. */
export function Lists() {
  const mine = useMyLists()
  const pub = usePublicLists()
  const create = useCreateList()
  const navigate = useNavigate()
  const [name, setName] = useState('')
  const [isPublic, setIsPublic] = useState(false)
  const others = (pub.data ?? []).filter((l) => !l.isMine)

  return (
    <div className="flex flex-col gap-6">
      <PageTitle sub="Kendi raflarını kur; herkese açık listeler okuma listesi olarak herkese görünür.">Listeler</PageTitle>

      <Card className="p-4">
        <form className="flex flex-wrap items-center gap-2" onSubmit={async (e) => {
          e.preventDefault()
          if (!name.trim()) return
          const { id } = await create.mutateAsync({ name: name.trim(), description: null, isPublic })
          setName('')
          void navigate({ to: '/liste/$id', params: { id: String(id) } })
        }}>
          <input value={name} onChange={(e) => setName(e.target.value)} maxLength={120} placeholder="Yeni liste: Yaz tatili, 9. sınıf okuma listesi…"
            aria-label="Liste adı" className={`${inputClass} h-10 min-w-[220px] flex-1 text-sm`} />
          <label className="flex items-center gap-1.5 text-sm"><input type="checkbox" checked={isPublic} onChange={(e) => setIsPublic(e.target.checked)} /> Herkese açık</label>
          <Button type="submit" variant="primary" className="h-10" disabled={create.isPending}><Plus size={16} aria-hidden />Oluştur</Button>
        </form>
        {create.error && <p role="alert" className="m-0 mt-2 text-sm text-warn">{create.error.message}</p>}
      </Card>

      <section className="flex flex-col gap-3">
        <h2 className="m-0 text-lg font-semibold">Listelerim</h2>
        {mine.data?.length === 0 && <p className="m-0 text-sm text-muted">Henüz listen yok. Kitap sayfasındaki “Listeye ekle” ile de oluşturabilirsin.</p>}
        <ListGrid lists={mine.data ?? []} />
      </section>

      {others.length > 0 && (
        <section className="flex flex-col gap-3">
          <h2 className="m-0 text-lg font-semibold">Okuma listeleri</h2>
          <ListGrid lists={others} />
        </section>
      )}
    </div>
  )
}

function ListGrid({ lists }: { lists: BookListSummary[] }) {
  return (
    <div className="grid grid-cols-[repeat(auto-fill,minmax(240px,1fr))] gap-4">
      {lists.map((l) => (
        <Link key={l.id} to="/liste/$id" params={{ id: String(l.id) }} className="no-underline">
          <Card className="flex h-full flex-col gap-3 p-4 hover:border-line-strong">
            <div className="flex h-[92px] gap-1.5">
              {l.coverEditionIds.length === 0 && <div className="h-full w-full rounded-md bg-subtle" />}
              {l.coverEditionIds.map((c) => (
                <img key={c} src={coverUrl(c, 160)} alt="" loading="lazy" className="h-full w-[60px] rounded object-cover" />
              ))}
            </div>
            <div className="flex flex-col gap-0.5">
              <span className="flex items-center gap-1.5 font-semibold text-ink">
                {l.isPublic ? <Globe size={14} aria-label="Herkese açık" /> : <Lock size={14} aria-label="Gizli" />}{l.name}
              </span>
              <span className="text-xs text-muted">{l.count} kitap{!l.isMine && ` · ${l.owner}`}</span>
            </div>
          </Card>
        </Link>
      ))}
    </div>
  )
}

export function ListDetail() {
  const { id } = useParams({ strict: false }) as { id: string }
  const listId = Number(id)
  const list = useList(listId)
  const update = useUpdateList()
  const del = useDeleteList()
  const removeItem = useRemoveFromList()
  const reorder = useReorderList()
  const navigate = useNavigate()
  const [editing, setEditing] = useState(false)

  if (list.isPending) return <p className="text-muted">Yükleniyor…</p>
  if (list.isError) return <p className="text-warn">Liste bulunamadı.</p>
  const l = list.data
  const move = (i: number, d: number) => {
    const ids = l.works.map((w) => w.id)
    const j = i + d
    if (j < 0 || j >= ids.length) return
    ;[ids[i], ids[j]] = [ids[j]!, ids[i]!]
    reorder.mutate({ listId, workIds: ids }, { onSuccess: () => void list.refetch() })
  }

  return (
    <div className="flex flex-col gap-6">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/listeler" className="inline-flex items-center gap-1.5 no-underline"><ArrowLeft size={16} aria-hidden />Listeler</Link>
      </nav>
      {editing ? (
        <ListForm initial={l} pending={update.isPending} onCancel={() => setEditing(false)}
          onSave={(body) => update.mutate({ id: listId, body }, { onSuccess: () => { setEditing(false); void list.refetch() } })} />
      ) : (
        <div className="flex flex-wrap items-end gap-3">
          <PageTitle sub={`${l.works.length} kitap · ${l.isPublic ? 'herkese açık' : 'sadece sen'}${l.isMine ? '' : ` · ${l.owner}`}`}>{l.name}</PageTitle>
          {l.isMine && (
            <div className="ml-auto flex gap-2">
              <Button className="h-10" onClick={() => setEditing(true)}>Düzenle</Button>
              <Button className="h-10" onClick={() => {
                if (confirm(`"${l.name}" listesi silinsin mi? Kitaplar katalogda kalır.`)) del.mutate(listId, { onSuccess: () => void navigate({ to: '/listeler' }) })
              }}><Trash2 size={16} aria-hidden />Sil</Button>
            </div>
          )}
        </div>
      )}
      {l.description && !editing && <p className="m-0 max-w-[720px] whitespace-pre-line text-ink-2">{l.description}</p>}

      {l.works.length === 0 && <p className="m-0 text-sm text-muted">Liste boş. Kitap sayfasından “Listeye ekle” ile kitap ekleyebilirsin.</p>}
      <ol className="m-0 flex list-none flex-col gap-2 p-0">
        {l.works.map((w, i) => (
          <li key={w.id}>
            <Card className="flex items-center gap-4 p-3">
              <span className="w-6 text-center text-sm tabular-nums text-muted">{i + 1}</span>
              <Link to="/kitap/$id" params={{ id: String(w.id) }} className="flex min-w-0 flex-1 items-center gap-3 text-ink no-underline">
                <span className="w-[44px] shrink-0 overflow-hidden rounded"><BookCover title={w.title} size="sm" src={w.coverEditionId ? coverUrl(w.coverEditionId, 160) : null} /></span>
                <span className="flex min-w-0 flex-col">
                  <span className="truncate font-medium">{w.title}</span>
                  <span className="truncate text-[13px] text-muted">{w.authors.join(', ')}{w.year ? ` · ${w.year}` : ''}</span>
                </span>
              </Link>
              {l.isMine && (
                <span className="flex items-center gap-1">
                  <button type="button" aria-label="Yukarı" disabled={i === 0} onClick={() => move(i, -1)} className="rounded p-1.5 hover:bg-subtle disabled:opacity-30"><ArrowUp size={16} /></button>
                  <button type="button" aria-label="Aşağı" disabled={i === l.works.length - 1} onClick={() => move(i, 1)} className="rounded p-1.5 hover:bg-subtle disabled:opacity-30"><ArrowDown size={16} /></button>
                  <button type="button" aria-label="Listeden çıkar" onClick={() => removeItem.mutate({ listId, workId: w.id }, { onSuccess: () => void list.refetch() })}
                    className="rounded p-1.5 text-muted hover:bg-subtle hover:text-warn"><Trash2 size={16} /></button>
                </span>
              )}
            </Card>
          </li>
        ))}
      </ol>
    </div>
  )
}

function ListForm({ initial, onSave, onCancel, pending }: {
  initial: { name: string; description: string | null; isPublic: boolean }
  onSave: (b: { name: string; description: string | null; isPublic: boolean }) => void; onCancel: () => void; pending: boolean
}) {
  const [name, setName] = useState(initial.name)
  const [description, setDescription] = useState(initial.description ?? '')
  const [isPublic, setIsPublic] = useState(initial.isPublic)
  return (
    <Card className="p-4">
      <form className="flex flex-col gap-3" onSubmit={(e) => { e.preventDefault(); onSave({ name: name.trim(), description: description.trim() || null, isPublic }) }}>
        <input value={name} onChange={(e) => setName(e.target.value)} maxLength={120} aria-label="Liste adı" className={`${inputClass} text-base font-semibold`} />
        <textarea rows={3} value={description} onChange={(e) => setDescription(e.target.value)} maxLength={2000} placeholder="Açıklama (isteğe bağlı)"
          aria-label="Açıklama" className={`${inputClass} h-auto py-2 text-sm`} />
        <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={isPublic} onChange={(e) => setIsPublic(e.target.checked)} /> Herkese açık (okuma listesi)</label>
        <div className="flex gap-2"><Button type="submit" variant="primary" disabled={pending || !name.trim()}>Kaydet</Button><Button variant="ghost" onClick={onCancel}>Vazgeç</Button></div>
      </form>
    </Card>
  )
}
