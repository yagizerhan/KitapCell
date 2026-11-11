import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate } from '@tanstack/react-router'
import { Bell } from 'lucide-react'
import { useMarkRead, useNotifications, useUnreadCount } from '../api/hooks'
import { NotificationItem } from './NotificationItem'

/** Menüdeki zil: okunmamış sayısı, açılınca son bildirimler; açılınca hepsi okundu sayılır. */
export function NotificationBell() {
  const [open, setOpen] = useState(false)
  const unread = useUnreadCount()
  const list = useNotifications(open)
  const markRead = useMarkRead()
  const navigate = useNavigate()
  const box = useRef<HTMLDivElement>(null)
  const count = unread.data?.count ?? 0
  const items = list.data?.pages[0]?.items.slice(0, 8) ?? []

  useEffect(() => {
    if (!open) return
    const onDown = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false) }
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false) }
    document.addEventListener('mousedown', onDown)
    document.addEventListener('keydown', onKey)
    return () => { document.removeEventListener('mousedown', onDown); document.removeEventListener('keydown', onKey) }
  }, [open])

  // Açık listedeki okunmamışlar birkaç saniye sonra okundu sayılır (göz atma yeterli).
  useEffect(() => {
    if (!open || count === 0) return
    const t = window.setTimeout(() => markRead.mutate(null), 2500)
    return () => window.clearTimeout(t)
  }, [open, count, markRead])

  return (
    <div ref={box} className="relative">
      <button type="button" onClick={() => setOpen((o) => !o)} aria-expanded={open} aria-haspopup="dialog"
        aria-label={count > 0 ? `Bildirimler, ${count} okunmamış` : 'Bildirimler'}
        className="relative flex size-9 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle">
        <Bell size={18} aria-hidden />
        {count > 0 && (
          <span aria-hidden className="absolute right-1 top-1 grid h-4 min-w-4 place-items-center rounded-full bg-warn px-1 text-[10px] font-bold leading-none text-white">
            {count > 99 ? '99+' : count}
          </span>
        )}
      </button>
      {open && (
        <div role="dialog" aria-label="Bildirimler"
          className="fixed inset-x-3 top-16 z-50 flex max-h-[70vh] flex-col overflow-hidden rounded-[14px] border border-line bg-surface shadow-2xl md:absolute md:inset-x-auto md:left-0 md:top-11 md:w-[380px]">
          <div className="flex items-center gap-2 border-b border-line px-4 py-3">
            <span className="flex-1 text-sm font-semibold">Bildirimler</span>
            <Link to="/bildirimler" onClick={() => setOpen(false)} className="text-xs">Tümü ve ayarlar</Link>
          </div>
          <div className="min-h-0 flex-1 overflow-y-auto">
            {list.isPending && <p className="m-0 p-4 text-sm text-muted">Yükleniyor…</p>}
            {list.data && items.length === 0 && <p className="m-0 p-4 text-sm text-muted">Henüz bildirim yok.</p>}
            {items.map((n) => (
              <NotificationItem key={n.id} n={n} compact onOpen={() => {
                setOpen(false)
                if (n.link) void navigate({ to: n.link })
              }} />
            ))}
          </div>
        </div>
      )}
    </div>
  )
}
