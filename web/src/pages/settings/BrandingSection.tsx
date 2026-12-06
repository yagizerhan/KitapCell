import { Image, Trash2, Upload } from 'lucide-react'
import { useBranding, useDeleteLogo, useMe, useUploadLogo } from '../../api/hooks'
import { BrandMark } from '../../components/BrandMark'
import { Button, Card } from '../../components/ui'

/** Ayarlar → Kurum logosu. Menüde, giriş ekranında ve üye kartlarında görünür. */
export function BrandingSection() {
  const me = useMe()
  const allowed = !!me.data?.permissions.includes('settings.write')
  const branding = useBranding()
  const uploadLogo = useUploadLogo()
  const deleteLogo = useDeleteLogo()

  if (!allowed) return null
  const hasLogo = !!branding.data?.hasLogo
  const error = uploadLogo.error ?? deleteLogo.error

  return (
    <Card className="flex flex-col gap-4 p-5">
      <div className="flex items-center gap-2">
        <Image size={18} aria-hidden className="text-accent-ink" />
        <h2 className="m-0 text-base font-semibold">Kurum logosu</h2>
      </div>
      <p className="m-0 text-sm text-muted">
        Menüde, giriş ekranında ve yazdırılan üye kartlarında görünür. PNG, JPEG veya WebP (en fazla 2 MB).
      </p>
      <div className="flex flex-wrap items-center gap-4">
        <BrandMark hasLogo={hasLogo} logoStamp={branding.data?.logoStamp} size={40} />
        <label className="inline-flex h-10 cursor-pointer items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-3.5 text-sm font-medium text-ink hover:bg-subtle">
          <Upload size={16} aria-hidden />
          {uploadLogo.isPending ? 'Yükleniyor…' : hasLogo ? 'Logoyu değiştir' : 'Logo yükle'}
          <input
            type="file"
            accept="image/png,image/jpeg,image/webp"
            className="sr-only"
            disabled={uploadLogo.isPending}
            onChange={(e) => {
              const file = e.target.files?.[0]
              if (file) uploadLogo.mutate(file)
              e.target.value = ''
            }}
          />
        </label>
        {hasLogo && (
          <Button variant="ghost" disabled={deleteLogo.isPending} onClick={() => deleteLogo.mutate()}>
            <Trash2 size={16} aria-hidden />Kaldır
          </Button>
        )}
      </div>
      {error && <p role="alert" className="m-0 text-sm text-warn">{error.message}</p>}
    </Card>
  )
}
