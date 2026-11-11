import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Download, RotateCcw, Trash2 } from 'lucide-react'
import { api, upload } from '../../api/client'
import { useMe } from '../../api/hooks'
import { Button, Card, Pill } from '../../components/ui'

interface BackupInfo {
  name: string
  sizeBytes: number
  createdAt: string
  kind: string
}

interface BackupList {
  items: BackupInfo[]
  restorePending: boolean
  dataDirectory: string
}

const kindLabels: Record<string, string> = { manual: 'Elle', auto: 'Otomatik', 'pre-update': 'Güncelleme öncesi' }
const fmt = new Intl.DateTimeFormat('tr-TR', { dateStyle: 'medium', timeStyle: 'short' })
const size = (b: number) => (b > 1024 * 1024 ? `${(b / 1024 / 1024).toFixed(1)} MB` : `${Math.max(1, Math.round(b / 1024))} KB`)

/** Ayarlar → Yedekleme. Sadece server.manage izni olanlara görünür. */
export function BackupSection() {
  const me = useMe()
  const allowed = !!me.data?.permissions.includes('server.manage')
  const qc = useQueryClient()
  const list = useQuery({ queryKey: ['backups'], queryFn: () => api.get<BackupList>('/backups'), enabled: allowed })
  const refresh = () => qc.invalidateQueries({ queryKey: ['backups'] })
  const create = useMutation({ mutationFn: () => api.post<BackupInfo>('/backups'), onSuccess: refresh })
  const remove = useMutation({ mutationFn: (name: string) => api.del<void>(`/backups/${encodeURIComponent(name)}`), onSuccess: refresh })
  const stage = useMutation({ mutationFn: (file: File) => upload('/backups/restore', file), onSuccess: refresh })
  const cancel = useMutation({ mutationFn: () => api.del<void>('/backups/restore'), onSuccess: refresh })
  const restart = useMutation({ mutationFn: () => api.post<void>('/server/restart') })

  if (!allowed) return null
  const error = create.error ?? remove.error ?? stage.error ?? cancel.error ?? restart.error

  return (
    <Card className="flex flex-col gap-4 p-5">
      <div className="flex flex-wrap items-center gap-3">
        <div className="min-w-0 flex-[1_1_240px]">
          <h2 className="m-0 text-base font-semibold">Yedekleme</h2>
          <p className="m-0 mt-1 text-sm text-muted">
            Veritabanı, kapaklar ve e-kitaplar tek zip dosyasında. Her gün otomatik yedek alınır, son 7'si saklanır.
            {list.data && <> Veri klasörü: <code className="text-xs">{list.data.dataDirectory}</code></>}
          </p>
        </div>
        <Button variant="primary" onClick={() => create.mutate()} disabled={create.isPending}>
          {create.isPending ? 'Yedekleniyor…' : 'Şimdi yedekle'}
        </Button>
      </div>

      {list.data?.restorePending && (
        <div role="status" className="flex flex-wrap items-center gap-3 rounded-[10px] bg-warn-soft px-4 py-3 text-sm text-warn-strong">
          <span className="flex-1">Geri yükleme hazır. Sunucu yeniden başladığında mevcut veriler yedektekilerle değiştirilecek (eski hâli ayrıca saklanır).</span>
          <Button onClick={() => { if (confirm('Sunucu yeniden başlatılsın mı? Herkesin bağlantısı birkaç saniye kesilir.')) restart.mutate() }} disabled={restart.isPending || restart.isSuccess}>
            {restart.isSuccess ? 'Yeniden başlatılıyor…' : 'Şimdi yeniden başlat'}
          </Button>
          <Button variant="ghost" onClick={() => cancel.mutate()}>Vazgeç</Button>
        </div>
      )}
      {restart.isSuccess && (
        <p className="m-0 text-sm text-muted">
          Sunucu durduruldu. Windows servisi veya Docker olarak çalışıyorsa kendiliğinden açılır; değilse programı yeniden başlatın, sonra sayfayı yenileyin.
        </p>
      )}

      <ul className="m-0 flex list-none flex-col p-0">
        {list.data?.items.map((b) => (
          <li key={b.name} className="flex min-h-12 flex-wrap items-center gap-3 border-b border-line py-1 last:border-0">
            <span className="flex-1 text-sm">{fmt.format(new Date(b.createdAt))}</span>
            <Pill tone={b.kind === 'manual' ? 'accent' : 'neutral'} dot={false}>{kindLabels[b.kind] ?? b.kind}</Pill>
            <span className="w-20 text-right text-xs text-muted tabular-nums">{size(b.sizeBytes)}</span>
            <a href={`/api/v1/backups/${encodeURIComponent(b.name)}`} download aria-label={`${b.name} indir`}
              className="flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"><Download size={16} aria-hidden /></a>
            <button type="button" aria-label={`${b.name} sil`} onClick={() => { if (confirm('Bu yedek silinsin mi?')) remove.mutate(b.name) }}
              className="flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"><Trash2 size={16} aria-hidden /></button>
          </li>
        ))}
        {list.data?.items.length === 0 && <li className="text-sm text-muted">Henüz yedek yok.</li>}
      </ul>

      <label className="inline-flex h-10 w-fit cursor-pointer items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-3 text-sm font-medium text-ink hover:bg-subtle">
        <RotateCcw size={16} aria-hidden />{stage.isPending ? 'Yedek kontrol ediliyor…' : 'Yedekten geri yükle…'}
        <input type="file" accept=".zip,application/zip" className="sr-only" disabled={stage.isPending}
          onChange={(e) => {
            const file = e.target.files?.[0]
            e.target.value = ''
            if (file && confirm(`"${file.name}" geri yüklensin mi? Sunucu yeniden başlayınca bütün mevcut veriler bu yedektekilerle değişir.`)) stage.mutate(file)
          }} />
      </label>
      {error && <p role="alert" className="m-0 text-sm text-warn">{error.message}</p>}
    </Card>
  )
}
