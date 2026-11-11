import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Tablet } from 'lucide-react'
import { api } from '../api/client'
import { Button, Card } from './ui'

/** KOReader "İlerleme eşitleme": ayrı bir eşitleme şifresi üretir, sunucu adresini gösterir. */
export function KoreaderCard() {
  const qc = useQueryClient()
  const state = useQuery({ queryKey: ['me', 'kosync'], queryFn: () => api.get<{ enabled: boolean; username: string | null }>('/me/kosync') })
  const enable = useMutation({
    mutationFn: () => api.post<{ username: string; password: string }>('/me/kosync'),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['me', 'kosync'] }),
  })
  const disable = useMutation({ mutationFn: () => api.del('/me/kosync'), onSuccess: () => qc.invalidateQueries({ queryKey: ['me', 'kosync'] }) })
  const [open, setOpen] = useState(false)
  const s = state.data
  if (!s) return null
  const server = `${window.location.origin}/kosync`
  return (
    <Card className="flex flex-col gap-3 p-5">
      <div className="flex items-center gap-2">
        <Tablet size={18} aria-hidden className="text-accent-ink" />
        <h2 className="m-0 flex-1 text-base font-semibold">KOReader eşitleme</h2>
        <span className={`text-xs font-semibold ${s.enabled ? 'text-ok' : 'text-muted'}`}>{s.enabled ? 'Açık' : 'Kapalı'}</span>
      </div>
      <p className="m-0 text-sm text-ink-2">E-okuyucudaki (Kobo, Kindle, PocketBook, Android) KOReader ile kaldığın yer KitapCell'e, KitapCell'deki yer KOReader'a geçer.</p>
      {enable.data ? (
        <div role="status" className="flex flex-col gap-1 rounded-[10px] bg-subtle p-3 text-sm">
          <span>Sunucu: <code className="select-all">{server}</code></span>
          <span>Kullanıcı adı: <code className="select-all">{enable.data.username}</code></span>
          <span>Şifre: <code className="select-all text-base font-bold">{enable.data.password}</code></span>
          <span className="text-xs text-muted">Şifre bir kez gösterilir; KitapCell hesap şifrenden ayrıdır. Unutursan yenisini al.</span>
        </div>
      ) : (
        <div className="flex flex-wrap gap-2">
          <Button className="h-9 px-3 text-sm" variant={s.enabled ? 'secondary' : 'primary'} disabled={enable.isPending} onClick={() => enable.mutate()}>
            {s.enabled ? 'Yeni şifre al' : 'Eşitlemeyi aç'}
          </Button>
          {s.enabled && <Button className="h-9 px-3 text-sm" variant="ghost" onClick={() => disable.mutate()}>Kapat</Button>}
          <button type="button" className="text-sm text-accent-ink" onClick={() => setOpen((o) => !o)} aria-expanded={open}>Nasıl kurulur?</button>
        </div>
      )}
      {open && (
        <ol className="m-0 flex flex-col gap-1 pl-5 text-sm text-ink-2">
          <li>Kitabı KOReader'a KitapCell'in OPDS kataloğundan (<code>{window.location.origin}/opds</code>) ya da bilgisayardan kopyalayarak koy.</li>
          <li>KOReader'da kitap açıkken: Menü → Araçlar → İlerleme eşitleme → Özel eşitleme sunucusu: <code>{server}</code></li>
          <li>Giriş yap: kullanıcı adı ve buradan aldığın eşitleme şifresi.</li>
          <li>Belge eşleştirme yöntemi “İkili” (binary) kalmalı; dosya KitapCell'deki dosyanın aynısı olmalı.</li>
        </ol>
      )}
      {(enable.error ?? disable.error) && <p role="alert" className="m-0 text-sm text-warn">{(enable.error ?? disable.error)!.message}</p>}
    </Card>
  )
}
