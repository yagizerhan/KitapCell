import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api, qs } from '../../api/client'
import { useMe } from '../../api/hooks'
import type { Paged } from '../../api/types'
import { Card } from '../../components/ui'

interface AuditRow {
  id: number
  at: string
  userId: number | null
  userName: string | null
  action: string
  target: string | null
  details: string | null
  ip: string | null
}

const actionLabels: Record<string, string> = {
  'auth.login': 'Giriş', 'auth.login.failed': 'Hatalı giriş denemesi', 'auth.password.change': 'Şifre değiştirdi',
  'catalog.work.create': 'Kitap ekledi', 'catalog.work.update': 'Kitabı düzenledi', 'catalog.work.delete': 'Kitabı sildi',
  'catalog.copy.add': 'Kopya ekledi', 'catalog.copy.update': 'Kopyayı düzenledi', 'catalog.copy.delete': 'Kopyayı sildi',
  'catalog.cover.upload': 'Kapak yükledi', 'catalog.file.upload': 'E-kitap yükledi', 'catalog.file.delete': 'E-kitabı sildi',
  'category.create': 'Kategori ekledi', 'category.update': 'Kategoriyi değiştirdi', 'category.delete': 'Kategoriyi sildi',
  'member.create': 'Üye ekledi', 'member.update': 'Üyeyi düzenledi', 'member.password.reset': 'Üye şifresini sıfırladı', 'member.import': 'CSV ile üye ekledi',
  'settings.update': 'Ayarları değiştirdi', 'hold.cancel': 'Ayırtmayı iptal etti',
  'backup.create': 'Yedek aldı', 'backup.download': 'Yedek indirdi', 'backup.delete': 'Yedek sildi',
  'backup.restore.stage': 'Geri yükleme hazırladı', 'backup.restore.cancel': 'Geri yüklemeyi iptal etti', 'server.restart': 'Sunucuyu yeniden başlattı',
}

const fmt = new Intl.DateTimeFormat('tr-TR', { dateStyle: 'short', timeStyle: 'medium' })

/** Ayarlar → Denetim günlüğü (sadece server.manage). */
export function AuditSection() {
  const me = useMe()
  const allowed = !!me.data?.permissions.includes('server.manage')
  const [page, setPage] = useState(1)
  const [open, setOpen] = useState(false)
  const log = useQuery({
    queryKey: ['audit', page],
    queryFn: () => api.get<Paged<AuditRow>>(`/audit${qs({ page })}`),
    enabled: allowed && open,
    placeholderData: (p) => p,
  })
  if (!allowed) return null
  const pages = log.data ? Math.max(1, Math.ceil(log.data.total / log.data.pageSize)) : 1

  return (
    <Card className="overflow-hidden">
      <details onToggle={(e) => setOpen((e.target as HTMLDetailsElement).open)}>
        <summary className="cursor-pointer px-5 py-4 text-base font-semibold">Denetim günlüğü
          <span className="ml-2 text-sm font-normal text-muted">Kim, ne zaman, neyi değiştirdi</span>
        </summary>
        <div className="overflow-x-auto border-t border-line">
          <table className="w-full min-w-[640px] border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted">
                <th className="px-5 py-2 font-semibold">Zaman</th>
                <th className="px-3 py-2 font-semibold">Kişi</th>
                <th className="px-3 py-2 font-semibold">İşlem</th>
                <th className="px-5 py-2 font-semibold">Ayrıntı</th>
              </tr>
            </thead>
            <tbody>
              {log.data?.items.map((a) => (
                <tr key={a.id} className="border-t border-line align-top">
                  <td className="whitespace-nowrap px-5 py-2 text-ink-2 tabular-nums">{fmt.format(new Date(a.at))}</td>
                  <td className="px-3 py-2">{a.userName ?? '—'}<span className="block text-xs text-muted">{a.ip}</span></td>
                  <td className={`px-3 py-2 ${a.action.endsWith('.failed') ? 'text-warn' : ''}`}>{actionLabels[a.action] ?? a.action}</td>
                  <td className="max-w-[360px] break-words px-5 py-2 text-xs text-muted">{[a.target, a.details].filter(Boolean).join(' · ')}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {pages > 1 && (
          <div className="flex items-center justify-end gap-2 border-t border-line px-5 py-2 text-sm">
            <button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)} className="h-8 rounded-lg px-3 hover:bg-subtle disabled:opacity-40">Önceki</button>
            <span className="text-muted tabular-nums">{page} / {pages}</span>
            <button type="button" disabled={page >= pages} onClick={() => setPage(page + 1)} className="h-8 rounded-lg px-3 hover:bg-subtle disabled:opacity-40">Sonraki</button>
          </div>
        )}
      </details>
    </Card>
  )
}
