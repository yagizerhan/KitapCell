import { useNavigate } from '@tanstack/react-router'
import { useDeleteNotification, useMarkRead, useMe, useNotifications, useSaveSocialSettings, useSocialSettings } from '../api/hooks'
import type { NotificationType } from '../api/types'
import { NotificationItem, notificationGroups } from '../components/NotificationItem'
import { Button, Card, PageTitle } from '../components/ui'

export function Notifications() {
  const me = useMe()
  const list = useNotifications()
  const markRead = useMarkRead()
  const del = useDeleteNotification()
  const navigate = useNavigate()
  const items = list.data?.pages.flatMap((p) => p.items) ?? []
  const unread = list.data?.pages[0]?.unread ?? 0

  return (
    <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_340px]">
      <div className="flex min-w-0 flex-col gap-4">
        <div className="flex flex-wrap items-end gap-3">
          <PageTitle sub={unread > 0 ? `${unread} okunmamış` : 'Hepsi okundu'}>Bildirimler</PageTitle>
          {unread > 0 && <Button className="ml-auto h-10" onClick={() => markRead.mutate(null)}>Hepsini okundu say</Button>}
        </div>
        <Card className="overflow-hidden">
          {list.data && items.length === 0 && <p className="m-0 p-5 text-sm text-muted">Henüz bildirim yok. İade tarihleri, ayırtmalar ve takip ettiğin okurların etkinlikleri burada görünür.</p>}
          {items.map((n) => (
            <NotificationItem key={n.id} n={n} onDelete={() => del.mutate(n.id)} onOpen={() => {
              if (!n.read) markRead.mutate([n.id])
              if (n.link) void navigate({ to: n.link })
            }} />
          ))}
        </Card>
        {list.hasNextPage && (
          <Button className="self-center" disabled={list.isFetchingNextPage} onClick={() => void list.fetchNextPage()}>Daha eski bildirimler</Button>
        )}
      </div>
      <PreferencesCard social={!!me.data?.socialEnabled} />
    </div>
  )
}

function PreferencesCard({ social }: { social: boolean }) {
  const settings = useSocialSettings()
  const save = useSaveSocialSettings()
  const s = settings.data
  if (!s) return null
  const toggle = (t: NotificationType, on: boolean) =>
    save.mutate({ ...s, muted: on ? s.muted.filter((m) => m !== t) : [...s.muted, t] })
  return (
    <Card className="flex h-fit flex-col gap-4 p-5">
      <h2 className="m-0 text-base font-semibold">Ayarlar</h2>
      {social && (
        <label className="flex items-start gap-2.5 text-sm">
          <input type="checkbox" className="mt-0.5" checked={s.shareActivity} onChange={(e) => save.mutate({ ...s, shareActivity: e.target.checked })} />
          <span>Okuma etkinliğimi paylaş
            <span className="block text-xs text-muted">Kapalıysa profilin ve okuduklarının akışta görünmez, kimse seni takip edemez.</span>
          </span>
        </label>
      )}
      {notificationGroups.filter((g) => social || g.label === 'Ödünç' || g.label === 'Katalog').map((g) => (
        <fieldset key={g.label} className="m-0 flex flex-col gap-1.5 border-0 p-0">
          <legend className="mb-1 text-xs font-semibold uppercase tracking-wide text-muted">{g.label}</legend>
          {g.types.map((t) => (
            <label key={t.type} className="flex items-center gap-2.5 text-sm">
              <input type="checkbox" checked={!s.muted.includes(t.type)} onChange={(e) => toggle(t.type, e.target.checked)} />
              {t.label}
            </label>
          ))}
        </fieldset>
      ))}
      {save.error && <p role="alert" className="m-0 text-sm text-warn">{save.error.message}</p>}
      <div className="flex flex-col gap-1 border-t border-line pt-3 text-sm">
        <span className="font-medium">Verilerim</span>
        <span className="text-xs text-muted">Hesabın, okumaların, notların, listelerin, ödünç geçmişin ve bildirimlerin tek dosyada.</span>
        <a href="/api/v1/me/data.json" download className="self-start">Bütün verilerimi indir (JSON)</a>
      </div>
    </Card>
  )
}
