import { AlarmClock, BellRing, BookCheck, BookOpen, BookPlus, Coins, Heart, ListChecks, MessageCircle, Sparkles, Star, UserPlus, type LucideIcon } from 'lucide-react'
import type { NotificationDto, NotificationType } from '../api/types'
import { coverUrl } from '../api/client'

const icons: Record<NotificationType, LucideIcon> = {
  dueSoon: AlarmClock, overdue: BellRing, holdReady: BookCheck, fineAdded: Coins,
  newFollower: UserPlus, friendStarted: BookOpen, friendFinished: BookCheck, friendRated: Star, friendReviewed: MessageCircle,
  friendList: ListChecks, activityLiked: Heart, activityComment: MessageCircle,
  newInSeries: BookPlus, newByAuthor: Sparkles, wantedAvailable: BookCheck,
}

const urgent = new Set<NotificationType>(['overdue', 'fineAdded', 'holdReady'])

export const notificationGroups: { label: string; types: { type: NotificationType; label: string }[] }[] = [
  { label: 'Ödünç', types: [
    { type: 'dueSoon', label: 'İade tarihi yaklaştı' }, { type: 'overdue', label: 'İade tarihi geçti' },
    { type: 'holdReady', label: 'Ayırttığım kitap hazır' }, { type: 'fineAdded', label: 'Ceza yazıldı' },
  ] },
  { label: 'Takip ettiklerim', types: [
    { type: 'friendStarted', label: 'Okumaya başladı' }, { type: 'friendFinished', label: 'Bitirdi' },
    { type: 'friendRated', label: 'Puan verdi' }, { type: 'friendReviewed', label: 'Yorum yazdı' }, { type: 'friendList', label: 'Liste paylaştı' },
  ] },
  { label: 'Benimle ilgili', types: [
    { type: 'newFollower', label: 'Beni takip etti' }, { type: 'activityLiked', label: 'Paylaşımımı beğendi' }, { type: 'activityComment', label: 'Paylaşımıma yazdı' },
  ] },
  { label: 'Katalog', types: [
    { type: 'newInSeries', label: 'Okuduğum seriden yeni kitap' }, { type: 'newByAuthor', label: 'Sevdiğim yazardan yeni kitap' },
    { type: 'wantedAvailable', label: 'Okumak istediğim kitap rafta' },
  ] },
]

const rtf = new Intl.RelativeTimeFormat('tr-TR', { numeric: 'auto' })

export function ago(iso: string): string {
  const s = (Date.parse(iso) - Date.now()) / 1000
  const abs = Math.abs(s)
  if (abs < 60) return 'az önce'
  if (abs < 3600) return rtf.format(Math.round(s / 60), 'minute')
  if (abs < 86400) return rtf.format(Math.round(s / 3600), 'hour')
  if (abs < 86400 * 7) return rtf.format(Math.round(s / 86400), 'day')
  return new Date(iso).toLocaleDateString('tr-TR', { day: 'numeric', month: 'short' })
}

export function NotificationItem({ n, onOpen, onDelete, compact = false }: {
  n: NotificationDto; onOpen: () => void; onDelete?: () => void; compact?: boolean
}) {
  const Icon = icons[n.type] ?? BellRing
  return (
    <div className={`flex items-start gap-3 border-b border-line px-4 py-3 last:border-0 ${n.read ? '' : 'bg-accent-soft/50'}`}>
      {n.coverEditionId && !compact ? (
        <img src={coverUrl(n.coverEditionId, 160)} alt="" className="h-12 w-8 shrink-0 rounded object-cover" />
      ) : (
        <span className={`mt-0.5 grid size-8 shrink-0 place-items-center rounded-full ${urgent.has(n.type) ? 'bg-warn-soft text-warn' : 'bg-subtle text-ink-2'}`}>
          <Icon size={16} aria-hidden />
        </span>
      )}
      <button type="button" onClick={onOpen} className="min-w-0 flex-1 text-left">
        <span className={`block text-sm leading-snug ${n.read ? 'text-ink-2' : 'font-medium text-ink'}`}>{n.text}</span>
        <span className="text-xs text-muted">{ago(n.createdAt)}</span>
      </button>
      {!n.read && <span aria-label="Okunmadı" className="mt-2 size-2 shrink-0 rounded-full bg-accent" />}
      {onDelete && <button type="button" onClick={onDelete} className="text-xs text-muted hover:text-warn">Sil</button>}
    </div>
  )
}
