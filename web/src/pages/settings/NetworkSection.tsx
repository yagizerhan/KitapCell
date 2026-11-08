import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import QRCode from 'qrcode'
import { Wifi } from 'lucide-react'
import { api } from '../../api/client'
import { useMe } from '../../api/hooks'
import { Button, Card, inputClass } from '../../components/ui'

interface ServerInfo {
  version: string
  dataDirectory: string
  listening: string[]
  lanUrls: string[]
  shareOnNetwork: boolean
  port: number
  configuredExternally: boolean
  pendingUrl: string | null
}

function Qr({ text }: { text: string }) {
  const [svg, setSvg] = useState('')
  useEffect(() => {
    let alive = true
    void QRCode.toString(text, { type: 'svg', margin: 1, errorCorrectionLevel: 'M', color: { dark: '#000000', light: '#ffffff' } })
      .then((s) => { if (alive) setSvg(s) })
    return () => { alive = false }
  }, [text])
  // qrcode kütüphanesinin ürettiği SVG; kullanıcı girdisi değil, kendi adresimiz.
  return <div className="size-36 overflow-hidden rounded-lg bg-white p-1" role="img" aria-label={`${text} için QR kod`} dangerouslySetInnerHTML={{ __html: svg }} />
}

/** Ayarlar → Sunucu ve ağ: "Ağda paylaş", telefondan bağlanmak için QR, OPDS adresi. */
export function NetworkSection() {
  const me = useMe()
  const allowed = !!me.data?.permissions.includes('server.manage')
  const qc = useQueryClient()
  const info = useQuery({ queryKey: ['server', 'info'], queryFn: () => api.get<ServerInfo>('/server/info'), enabled: allowed })
  const save = useMutation({
    mutationFn: (body: { shareOnNetwork: boolean; port: number }) => api.put<void>('/server/network', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['server', 'info'] }),
  })
  const restart = useMutation({ mutationFn: () => api.post<void>('/server/restart') })
  const [port, setPort] = useState<number | null>(null)
  if (!allowed || !info.data) return null
  const s = info.data
  const urls = s.lanUrls.length > 0 ? s.lanUrls : [window.location.origin]
  const main = urls[0]

  return (
    <Card className="flex flex-col gap-4 p-5">
      <div className="flex items-center gap-2">
        <Wifi size={18} aria-hidden className="text-accent-ink" />
        <h2 className="m-0 flex-1 text-base font-semibold">Sunucu ve ağ</h2>
        <span className="text-xs text-muted">Sürüm {s.version}</span>
      </div>

      <div className="flex flex-wrap items-start gap-5">
        {s.lanUrls.length > 0 && <Qr text={main} />}
        <div className="flex min-w-0 flex-1 flex-col gap-2 text-sm">
          <p className="m-0">{s.lanUrls.length > 0
            ? "Telefon veya tabletten aynı Wi-Fi'ye bağlanıp QR kodu okutun ya da şu adresi açın:"
            : 'Sunucu şu an sadece bu bilgisayardan açılıyor. Telefon ve tabletten bağlanmak için "Ağda paylaş"ı açın.'}</p>
          {urls.map((u) => <code key={u} className="w-fit rounded bg-subtle px-2 py-1 text-[13px]">{u}</code>)}
          <p className="m-0 text-muted">E-kitap uygulamaları (KOReader, Moon+ Reader, Thorium) için OPDS adresi: <code className="text-[13px]">{main}/opds</code></p>
        </div>
      </div>

      {s.configuredExternally ? (
        <p className="m-0 text-sm text-muted">Dinleme adresi dışarıdan ayarlanmış (Docker / ortam değişkeni): {s.listening.join(', ')}</p>
      ) : (
        <form className="flex flex-col gap-3 border-t border-line pt-4" onSubmit={(e) => {
          e.preventDefault()
          save.mutate({ shareOnNetwork: s.shareOnNetwork, port: port ?? s.port })
        }}>
          <label className="flex items-center gap-2.5 text-sm">
            <input type="checkbox" checked={s.shareOnNetwork} onChange={(e) => save.mutate({ shareOnNetwork: e.target.checked, port: port ?? s.port })} />
            <span><b>Ağda paylaş</b> — kapalıyken sadece bu bilgisayardan açılır. Açınca Windows güvenlik duvarı izin isteyebilir.</span>
          </label>
          <label className="flex items-center gap-2 text-sm">Port
            <input type="number" min={1024} max={65535} value={port ?? s.port} onChange={(e) => setPort(Number(e.target.value))} className={`${inputClass} h-9 w-24 text-sm`} />
            {port !== null && port !== s.port && <Button type="submit" className="h-9 px-3">Kaydet</Button>}
          </label>
          {s.pendingUrl && (
            <div role="status" className="flex flex-wrap items-center gap-3 rounded-[10px] bg-accent-soft px-4 py-3 text-sm text-accent-ink">
              <span className="flex-1">Yeni ayar ({s.pendingUrl}) sunucu yeniden başlayınca geçerli olur.</span>
              <Button onClick={() => restart.mutate()} disabled={restart.isPending || restart.isSuccess}>{restart.isSuccess ? 'Yeniden başlatılıyor…' : 'Şimdi yeniden başlat'}</Button>
            </div>
          )}
          {(save.error ?? restart.error) && <p role="alert" className="m-0 text-sm text-warn">{(save.error ?? restart.error)!.message}</p>}
        </form>
      )}
    </Card>
  )
}
