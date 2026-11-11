import { Link } from '@tanstack/react-router'
import { BookPlus, FileUp, ListPlus, Settings, Share2, Upload, Users } from 'lucide-react'
import { useCategories, useMe } from '../api/hooks'
import { Card } from './ui'

/**
 * Boş kütüphane karşılaması: katalogda hiç kitap yokken ilk adımlar. Kitap eklenince kendiliğinden kaybolur.
 */
export function GettingStarted() {
  const me = useMe()
  const categories = useCategories()
  const total = (categories.data ?? []).reduce((n, c) => n + c.workCount, 0)
  if (!me.data || !categories.data || total > 0 || !me.data.permissions.includes('catalog.write')) return null
  const institution = me.data.profile === 'institution'
  const admin = me.data.permissions.includes('settings.write')

  const steps = [
    { to: '/kitap-ekle', icon: BookPlus, title: 'ISBN ile kitap ekle', text: 'Barkod okuyucu ya da telefon kamerasıyla; bilgi ve kapak kendiliğinden gelir.' },
    { to: '/kitap-ekle', icon: FileUp, title: 'E-kitaplarını getir', text: 'EPUB, PDF, MOBI, FB2, CBZ dosyalarını seç; ad, yazar, seri ve kapak dosyadan okunur.' },
    { to: '/kitap-ekle/toplu', icon: ListPlus, title: 'ISBN listesiyle toplu ekle', text: 'Bir liste yapıştır, hepsi sırayla eklensin.' },
    ...(institution
      ? [{ to: '/uyeler/ice-aktar', icon: Users, title: 'Üyeleri CSV ile ekle', text: 'Okul listesinden öğrencileri tek seferde aç; geçici şifreler üretilir.' }]
      : [{ to: '/kitapligim/ice-aktar', icon: Upload, title: "Goodreads / StoryGraph'tan aktar", text: 'Okuduğun kitaplar, puanların, raflar ve tarihler gelsin.' }]),
    ...(admin ? [
      { to: '/ayarlar', icon: Settings, title: 'Ödünç kurallarını ayarla', text: 'Süre, sınır, ceza, kapalı günler ve tatiller.' },
      { to: '/ayarlar', icon: Share2, title: 'Ağda paylaş', text: 'Aynı Wi-Fi\'deki telefon ve bilgisayarlar adres ya da QR kodla bağlansın.' },
    ] : []),
  ] as const

  return (
    <Card className="flex flex-col gap-4 p-5">
      <div>
        <h2 className="m-0 text-lg font-semibold">Hoş geldin! Kütüphane henüz boş.</h2>
        <p className="m-0 mt-1 text-sm text-muted">Buradan başlayabilirsin; ilk kitap eklenince bu kart kaybolur.</p>
      </div>
      <div className="grid grid-cols-[repeat(auto-fill,minmax(230px,1fr))] gap-3">
        {steps.map((s) => (
          <Link key={s.title} to={s.to} className="flex gap-3 rounded-[12px] border border-line p-3.5 text-ink no-underline hover:border-accent hover:bg-accent-soft/40">
            <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-accent-soft text-accent-ink"><s.icon size={18} aria-hidden /></span>
            <span className="flex flex-col gap-0.5">
              <span className="text-sm font-semibold">{s.title}</span>
              <span className="text-[13px] leading-snug text-muted">{s.text}</span>
            </span>
          </Link>
        ))}
      </div>
    </Card>
  )
}
