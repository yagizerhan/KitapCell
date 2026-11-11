import { useState } from 'react'
import { Camera } from 'lucide-react'

interface Detector { detect(source: ImageBitmapSource): Promise<{ rawValue: string }[]> }
type DetectorCtor = new (opts: { formats: string[] }) => Detector

/** Fotoğraftaki barkodu çözer: varsa tarayıcının BarcodeDetector'ı, yoksa ZXing (sadece gerektiğinde yüklenir). */
export async function decodeBarcode(file: File): Promise<string | null> {
  const native = (globalThis as { BarcodeDetector?: DetectorCtor }).BarcodeDetector
  if (native) {
    try {
      const found = await new native({ formats: ['ean_13', 'ean_8', 'upc_a', 'code_128'] }).detect(await createImageBitmap(file))
      if (found[0]?.rawValue) return found[0].rawValue
    } catch { /* ZXing ile dene */ }
  }
  const { BrowserMultiFormatReader, DecodeHintType, BarcodeFormat } = await import('@zxing/library')
  const hints = new Map<import('@zxing/library').DecodeHintType, unknown>([[DecodeHintType.POSSIBLE_FORMATS, [BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.UPC_A, BarcodeFormat.CODE_128]], [DecodeHintType.TRY_HARDER, true]])
  const url = URL.createObjectURL(file)
  try {
    return (await new BrowserMultiFormatReader(hints).decodeFromImageUrl(url)).getText()
  } catch {
    return null
  } finally {
    URL.revokeObjectURL(url)
  }
}

/**
 * Telefonda arka kamerayı açar, çekilen fotoğraftaki ISBN barkodunu okur.
 * Canlı görüntü yerine fotoğraf kullanılır; böylece yerel ağdaki http adresinde de çalışır (canlı kamera HTTPS ister).
 */
export function CameraScan({ onCode, label = 'Kamerayla okut', className = '' }: { onCode: (code: string) => void; label?: string; className?: string }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  return (
    <span className="inline-flex flex-col gap-1">
      <label className={`inline-flex cursor-pointer items-center justify-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink hover:bg-subtle ${className}`}>
        <Camera size={18} aria-hidden />{busy ? 'Okunuyor…' : label}
        <input type="file" accept="image/*" capture="environment" className="sr-only" disabled={busy}
          onChange={async (e) => {
            const file = e.target.files?.[0]
            e.target.value = ''
            if (!file) return
            setBusy(true)
            setError(null)
            const code = await decodeBarcode(file)
            setBusy(false)
            if (code) onCode(code)
            else setError('Barkod okunamadı. Barkoda yakından, net ve ışıklı çekmeyi dene.')
          }} />
      </label>
      {error && <span role="alert" className="text-xs text-warn">{error}</span>}
    </span>
  )
}
