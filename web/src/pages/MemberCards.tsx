import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Printer } from 'lucide-react'
import { api } from '../api/client'
import { useBranding, useMe } from '../api/hooks'
import type { MemberRow, Paged } from '../api/types'
import { Barcode } from './Labels'

export const CARDS_KEY = 'kitapcell.cards'

export interface CardData {
  name: string
  memberNo: string | null
  className: string | null
  password?: string | null
}

/**
 * Yazdırılabilir üye kartları (kredi kartı boyu, 85,6×54 mm), A4'e 10 adet.
 * /kart?id=1,2,3 → kayıtlı üyeler; /kart?kaynak=ice-aktar → az önce içe aktarılanlar ve geçici şifreleri
 * (şifreler adres çubuğuna yazılmasın diye sessionStorage'dan okunur ve okununca silinir).
 */
export function MemberCards() {
  const params = new URLSearchParams(window.location.search)
  const ids = (params.get('id') ?? '').split(',').map(Number).filter(Boolean)
  const me = useMe()
  const branding = useBranding()
  const imported = useMemo<CardData[] | null>(() => {
    if (params.get('kaynak') !== 'ice-aktar') return null
    try {
      const raw = sessionStorage.getItem(CARDS_KEY)
      sessionStorage.removeItem(CARDS_KEY)
      return raw ? (JSON.parse(raw) as CardData[]) : []
    } catch { return [] }
    // sadece ilk açılışta
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  const members = useQuery({
    queryKey: ['members', 'cards', ids.join(',')],
    queryFn: () => api.get<Paged<MemberRow>>('/members?pageSize=200&filter=all'),
    enabled: imported === null,
  })
  const cards: CardData[] = imported ?? (members.data?.items ?? [])
    .filter((m) => ids.length === 0 || ids.includes(m.id))
    .map((m) => ({ name: m.displayName, memberNo: m.memberNo, className: m.className }))

  const hasLogo = branding.data?.hasLogo
  const logoSrc = branding.data?.logoStamp
    ? `/api/v1/branding/logo?v=${encodeURIComponent(branding.data.logoStamp)}`
    : '/api/v1/branding/logo'

  return (
    <div className="min-h-screen bg-bg">
      <style>{`
        @page { size: A4; margin: 12mm 10mm; }
        @media print { html, body { background: #fff !important; } .no-print { display: none !important; } .sheet { padding: 0 !important; } }
      `}</style>
      <div className="no-print flex flex-wrap items-center gap-3 border-b border-line bg-surface px-6 py-3">
        <h1 className="m-0 mr-auto text-lg font-semibold">Üye kartları <span className="text-sm font-normal text-muted">· {cards.length} adet</span></h1>
        {imported && <span className="text-sm text-warn">Geçici şifreler kartın altında; sayfayı kapatınca bir daha gösterilmez.</span>}
        <button type="button" onClick={() => window.print()} className="inline-flex h-9 items-center gap-2 rounded-[10px] bg-accent px-4 text-sm font-semibold text-white">
          <Printer size={16} aria-hidden />Yazdır
        </button>
      </div>
      <div className="sheet mx-auto grid w-fit grid-cols-[repeat(2,85.6mm)] gap-[4mm] p-6">
        {cards.map((c, i) => (
          <div key={`${c.memberNo}-${i}`} className="flex h-[54mm] w-[85.6mm] flex-col overflow-hidden rounded-[3mm] bg-white text-black outline outline-1 outline-gray-300"
            style={{ breakInside: 'avoid' }}>
            <div className="flex items-center justify-between gap-2 px-[4mm] py-[2mm] text-white"
              style={{ background: 'var(--accent)', printColorAdjust: 'exact', WebkitPrintColorAdjust: 'exact' }}>
              <span className="flex min-w-0 items-center gap-1.5">
                {hasLogo && (
                  <span className="flex size-[5mm] shrink-0 items-center justify-center overflow-hidden rounded-[1mm] bg-white p-[0.4mm]">
                    <img src={logoSrc} alt="" className="size-full object-contain" />
                  </span>
                )}
                <span className="truncate text-[9pt] font-bold">{me.data?.libraryName ?? branding.data?.libraryName ?? 'KitapCell'}</span>
              </span>
              <span className="shrink-0 text-[7pt] uppercase tracking-wider opacity-85">Üye kartı</span>
            </div>
            <div className="flex flex-1 flex-col justify-between px-[4mm] py-[2mm]">
              <div>
                <div className="text-[12pt] font-semibold leading-tight">{c.name}</div>
                <div className="text-[8.5pt] text-gray-700">{[c.className, c.memberNo && `No ${c.memberNo}`].filter(Boolean).join(' · ')}</div>
              </div>
              {c.memberNo ? <Barcode value={c.memberNo} /> : <div className="text-[8pt] text-gray-500">Üye numarası yok; barkod basılamadı.</div>}
              {c.password && <div className="text-[8pt]">İlk giriş şifresi: <span className="font-mono font-semibold">{c.password}</span></div>}
            </div>
          </div>
        ))}
      </div>
      {cards.length === 0 && <p className="p-6 text-muted">Yazdırılacak kart yok.</p>}
    </div>
  )
}
