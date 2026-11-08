import { useMemo, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Printer } from 'lucide-react'
import { api, qs } from '../api/client'
import { code128 } from '../components/barcode'

interface CopyLabel {
  barcode: string
  title: string
  author: string | null
  location: string | null
}

/** Barkodu SVG olarak çizer; yazıcıda keskin çıkar. */
export function Barcode({ value, height = 44 }: { value: string; height?: number }) {
  const modules = useMemo(() => code128(value), [value])
  const quiet = 10
  const width = modules.length + quiet * 2
  const rects: React.ReactNode[] = []
  for (let i = 0; i < modules.length; i++) {
    if (!modules[i]) continue
    let w = 1
    while (modules[i + w]) w++
    rects.push(<rect key={i} x={quiet + i} y={0} width={w} height={height} />)
    i += w - 1
  }
  return (
    <svg viewBox={`0 0 ${width} ${height}`} preserveAspectRatio="none" className="mx-auto block h-[13mm] w-full" style={{ maxWidth: `${width * 0.4}mm` }} role="img" aria-label={`Barkod ${value}`}>
      <rect width={width} height={height} fill="#fff" />
      <g fill="#000">{rects}</g>
    </svg>
  )
}

type Layout = 'a4-3x8' | 'a4-2x7' | 'roll'

const layouts: Record<Layout, { label: string; cols: number; w: string; h: string }> = {
  'a4-3x8': { label: 'A4, 3×8 (70×37 mm)', cols: 3, w: '70mm', h: '37mm' },
  'a4-2x7': { label: 'A4, 2×7 (99×38 mm)', cols: 2, w: '99mm', h: '38mm' },
  roll: { label: 'Rulo etiket (50×30 mm)', cols: 1, w: '50mm', h: '30mm' },
}

/**
 * Barkod etiketi yazdırma sayfası: /etiket?barkod=KC-00001,KC-00002
 * Uygulama kabuğu olmadan açılır; tarayıcının yazdır penceresinden PDF de alınabilir.
 */
export function Labels() {
  const codes = new URLSearchParams(window.location.search).get('barkod') ?? ''
  const [layout, setLayout] = useState<Layout>('a4-3x8')
  const [skip, setSkip] = useState(0)
  const labels = useQuery({
    queryKey: ['labels', codes],
    queryFn: () => api.get<CopyLabel[]>(`/copies/labels${qs({ barcodes: codes })}`),
    enabled: codes.length > 0,
  })
  const l = layouts[layout]

  return (
    <div className="min-h-screen bg-bg">
      <style>{`
        @page { size: ${layout === 'roll' ? '50mm 30mm' : 'A4'}; margin: ${layout === 'roll' ? '0' : '10mm 0 0 0'}; }
        @media print {
          html, body { background: #fff !important; }
          .no-print { display: none !important; }
          .sheet { padding: 0 !important; gap: 0 !important; }
        }
      `}</style>
      <div className="no-print flex flex-wrap items-center gap-3 border-b border-line bg-surface px-6 py-3">
        <h1 className="m-0 mr-auto text-lg font-semibold">Barkod etiketleri <span className="text-sm font-normal text-muted">· {labels.data?.length ?? 0} adet</span></h1>
        <label className="flex items-center gap-2 text-sm">Kâğıt
          <select value={layout} onChange={(e) => setLayout(e.target.value as Layout)} className="h-9 rounded-lg border border-line-strong bg-surface px-2 text-ink">
            {(Object.keys(layouts) as Layout[]).map((k) => <option key={k} value={k}>{layouts[k].label}</option>)}
          </select>
        </label>
        {layout !== 'roll' && (
          <label className="flex items-center gap-2 text-sm">Baştan boş bırak
            <input type="number" min={0} max={30} value={skip} onChange={(e) => setSkip(Math.max(0, Number(e.target.value)))} className="h-9 w-16 rounded-lg border border-line-strong bg-surface px-2 text-ink" />
          </label>
        )}
        <button type="button" onClick={() => window.print()} className="inline-flex h-9 items-center gap-2 rounded-[10px] bg-accent px-4 text-sm font-semibold text-white">
          <Printer size={16} aria-hidden />Yazdır
        </button>
      </div>
      {labels.isError && <p className="p-6 text-warn">Etiketler yüklenemedi: {labels.error.message}</p>}
      {!codes && <p className="p-6 text-muted">Yazdırılacak barkod seçilmedi.</p>}
      <div className="sheet mx-auto grid w-fit gap-2 p-6" style={{ gridTemplateColumns: `repeat(${l.cols}, ${l.w})` }}>
        {layout !== 'roll' && Array.from({ length: skip }, (_, i) => <div key={`s${i}`} style={{ width: l.w, height: l.h }} />)}
        {labels.data?.map((x) => (
          <div key={x.barcode} className="flex flex-col justify-between overflow-hidden bg-white px-[3mm] py-[2mm] text-black outline outline-1 outline-dashed outline-gray-300 print:outline-none"
            style={{ width: l.w, height: l.h, breakInside: 'avoid' }}>
            <div className="truncate text-[9pt] font-semibold leading-tight">{x.title}</div>
            <div className="truncate text-[7.5pt] leading-tight text-gray-700">{[x.author, x.location].filter(Boolean).join(' · ')}</div>
            <Barcode value={x.barcode} />
            <div className="text-center font-mono text-[8pt] tracking-wider">{x.barcode}</div>
          </div>
        ))}
      </div>
    </div>
  )
}
