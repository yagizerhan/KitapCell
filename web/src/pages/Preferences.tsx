import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import {
  BookOpen, Check, Download, Globe, HardDrive, KeyRound, Monitor, Moon, Palette, Shield, Sun, Type,
} from 'lucide-react'
import { useMe, useSaveSocialSettings, useSocialSettings } from '../api/hooks'
import {
  ACCENT_OPTIONS, applyAccent, applyFontSizePref, applyThemeMode, getAccent, getFontSizePref, getThemeMode,
  type Accent, type FontSizePref, type ThemeMode,
} from '../components/theme'
import { Button, Card, PageTitle, Pill } from '../components/ui'
import { clearOfflineBooks } from '../lib/offlineBooks'

type ReaderTheme = 'light' | 'sepia' | 'dark'
type FontChoice = 'publisher' | 'serif' | 'sans' | 'mono'

interface ReaderPrefs {
  theme: ReaderTheme
  fontScale: number
  zoom: number
  font: FontChoice
  lineHeight: number
  gap: number
  justify: boolean
  flow: 'paginated' | 'scrolled'
  columns: 1 | 2
}

const READER_KEY = 'kitapcell.reader'
const defaultReaderPrefs: ReaderPrefs = {
  theme: 'dark', fontScale: 100, zoom: 1, font: 'publisher', lineHeight: 1.55, gap: 6, justify: true, flow: 'paginated', columns: 2,
}

function loadReaderPrefs(): ReaderPrefs {
  try {
    const raw = localStorage.getItem(READER_KEY)
    return raw ? { ...defaultReaderPrefs, ...(JSON.parse(raw) as Partial<ReaderPrefs>) } : defaultReaderPrefs
  } catch {
    return defaultReaderPrefs
  }
}

function saveReaderPrefs(p: ReaderPrefs) {
  try {
    localStorage.setItem(READER_KEY, JSON.stringify(p))
  } catch { /* gizli pencere */ }
}

export function Preferences() {
  const me = useMe()
  const social = useSocialSettings()
  const saveSocial = useSaveSocialSettings()

  const [mode, setMode] = useState<ThemeMode>(getThemeMode)
  const [accent, setAccent] = useState<Accent>(getAccent)
  const [fontSize, setFontSize] = useState<FontSizePref>(getFontSizePref)
  const [reader, setReader] = useState<ReaderPrefs>(loadReaderPrefs)
  const [notice, setNotice] = useState<string | null>(null)

  const resolvedDark = mode === 'dark' || (mode === 'system' && typeof window !== 'undefined' && !window.matchMedia('(prefers-color-scheme: light)').matches)

  const pickMode = (next: ThemeMode) => {
    setMode(next)
    applyThemeMode(next)
  }

  const pickAccent = (next: Accent) => {
    setAccent(next)
    applyAccent(next, true)
  }

  const pickFontSize = (next: FontSizePref) => {
    setFontSize(next)
    applyFontSizePref(next)
  }

  const updateReader = (patch: Partial<ReaderPrefs>) => {
    const next = { ...reader, ...patch }
    setReader(next)
    saveReaderPrefs(next)
  }

  return (
    <div className="mx-auto flex max-w-4xl flex-col gap-6">
      <PageTitle sub="Tema, renk paleti, e-kitap okuyucu varsayılanları, gizlilik ve cihaz tercihleri.">
        Ayarlar
      </PageTitle>

      {notice && (
        <div className="rounded-xl border border-line bg-accent-soft px-4 py-3 text-sm text-accent-ink">
          {notice}
        </div>
      )}

      {/* 1. TEMA VE GÖRÜNÜM */}
      <Card className="flex flex-col gap-5 p-6">
        <div className="flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-xl bg-accent-soft text-accent-ink">
            <Palette size={18} aria-hidden />
          </span>
          <div>
            <h2 className="m-0 text-base font-semibold">Görünüm ve renk teması</h2>
            <p className="m-0 text-xs text-muted">Seçtiğin tema anında uygulanır ve bu cihazda hatırlanır.</p>
          </div>
        </div>

        {/* Açık / Koyu / Sistem */}
        <div className="flex flex-col gap-2">
          <span className="text-xs font-semibold uppercase tracking-wider text-muted">Görünüm modu</span>
          <div className="grid grid-cols-3 gap-2.5">
            {([
              ['dark', 'Koyu', Moon],
              ['light', 'Açık', Sun],
              ['system', 'Sistem', Monitor],
            ] as const).map(([id, label, Icon]) => {
              const on = mode === id
              return (
                <button
                  key={id}
                  type="button"
                  onClick={() => pickMode(id)}
                  className={`flex items-center justify-center gap-2 rounded-xl border px-3 py-3 text-sm font-medium transition ${
                    on
                      ? 'border-accent bg-accent-soft text-accent-ink shadow-[0_0_0_2px_var(--accent-soft)]'
                      : 'border-line bg-surface text-ink-2 hover:bg-subtle'
                  }`}
                >
                  <Icon size={16} aria-hidden />
                  {label}
                </button>
              )
            })}
          </div>
        </div>

        {/* 6 Zengin Renk Teması */}
        <div className="flex flex-col gap-2">
          <span className="text-xs font-semibold uppercase tracking-wider text-muted">Renk teması</span>
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {ACCENT_OPTIONS.map((t) => {
              const on = accent === t.id
              const bg = resolvedDark ? t.darkBg : t.lightBg
              const surf = resolvedDark ? t.darkSurface : t.lightSurface
              return (
                <button
                  key={t.id}
                  type="button"
                  onClick={() => pickAccent(t.id)}
                  className={`group flex flex-col gap-3 rounded-2xl border p-3.5 text-left transition ${
                    on
                      ? 'border-accent bg-accent-soft/50 shadow-[0_0_0_2px_var(--accent-soft)]'
                      : 'border-line bg-surface hover:border-line-strong hover:bg-subtle/60'
                  }`}
                >
                  {/* Mini tema önizleme */}
                  <div
                    className="flex h-14 w-full items-end justify-between rounded-xl border border-black/10 p-2.5"
                    style={{ background: bg }}
                  >
                    <div className="flex h-full w-1/3 flex-col justify-between rounded-md p-1.5" style={{ background: surf }}>
                      <span className="h-1.5 w-8 rounded-full" style={{ background: t.color }} />
                      <span className="h-1 w-5 rounded-full opacity-35" style={{ background: resolvedDark ? '#E6E9EE' : '#15181E' }} />
                    </div>
                    <div className="flex items-center gap-1.5">
                      <span className="h-4 w-10 rounded-full" style={{ background: t.color }} />
                      {on && (
                        <span className="flex size-5 items-center justify-center rounded-full text-white" style={{ background: t.color }}>
                          <Check size={12} />
                        </span>
                      )}
                    </div>
                  </div>
                  <div>
                    <div className="flex items-center gap-2 text-sm font-semibold text-ink">
                      <span className="size-2.5 rounded-full" style={{ background: t.color }} />
                      {t.label}
                    </div>
                    <p className="m-0 mt-0.5 text-xs text-muted">{t.desc}</p>
                  </div>
                </button>
              )
            })}
          </div>
        </div>

        {/* Yazı boyutu */}
        <div className="flex flex-wrap items-center justify-between gap-3 border-t border-line pt-4">
          <div className="flex items-center gap-2">
            <Type size={16} className="text-muted" />
            <div>
              <div className="text-sm font-medium">Arayüz yazı boyutu</div>
              <div className="text-xs text-muted">Menüler ve listeler için genel metin ölçeği</div>
            </div>
          </div>
          <div className="flex gap-1.5 rounded-xl border border-line bg-subtle/60 p-1">
            {([['sm', 'Küçük'], ['md', 'Normal'], ['lg', 'Büyük']] as const).map(([id, label]) => (
              <button
                key={id}
                type="button"
                onClick={() => pickFontSize(id)}
                className={`rounded-lg px-3 py-1.5 text-xs font-semibold transition ${
                  fontSize === id ? 'bg-surface text-ink shadow-xs' : 'text-muted hover:text-ink'
                }`}
              >
                {label}
              </button>
            ))}
          </div>
        </div>
      </Card>

      {/* 2. E-KİTAP OKUYUCU VARSAYILANLARI */}
      <Card className="flex flex-col gap-4 p-6">
        <div className="flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-xl bg-accent-soft text-accent-ink">
            <BookOpen size={18} aria-hidden />
          </span>
          <div>
            <h2 className="m-0 text-base font-semibold">E-kitap okuyucu varsayılanları</h2>
            <p className="m-0 text-xs text-muted">Kitap açtığında kullanılacak sayfa teması, yazı tipi ve okuma düzeni.</p>
          </div>
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <div className="flex flex-col gap-1.5">
            <span className="text-xs font-medium text-ink-2">Sayfa teması</span>
            <div className="grid grid-cols-3 gap-2">
              {([
                ['light', 'Açık', '#FFFFFF', '#1A1A1A'],
                ['sepia', 'Sepya', '#F4ECD8', '#433422'],
                ['dark', 'Koyu', '#121212', '#E5E5E5'],
              ] as const).map(([id, label, bg, fg]) => (
                <button
                  key={id}
                  type="button"
                  onClick={() => updateReader({ theme: id })}
                  className={`flex items-center justify-center gap-1.5 rounded-xl border px-2.5 py-2.5 text-xs font-semibold transition ${
                    reader.theme === id ? 'border-accent ring-2 ring-accent/30' : 'border-line'
                  }`}
                  style={{ background: bg, color: fg }}
                >
                  {label}
                </button>
              ))}
            </div>
          </div>

          <div className="flex flex-col gap-1.5">
            <span className="text-xs font-medium text-ink-2">Yazı tipi</span>
            <select
              value={reader.font}
              onChange={(e) => updateReader({ font: e.target.value as FontChoice })}
              className="h-10 rounded-xl border border-line-strong bg-surface px-3 text-sm text-ink outline-none focus:border-accent"
            >
              <option value="publisher">Yayıncının yazı tipi</option>
              <option value="serif">Tırnaklı (Serif — roman için)</option>
              <option value="sans">Düz (Sans-serif)</option>
              <option value="mono">Eş aralıklı (Mono)</option>
            </select>
          </div>

          <div className="flex flex-col gap-1.5">
            <span className="text-xs font-medium text-ink-2">Okuma düzeni</span>
            <div className="grid grid-cols-2 gap-2">
              {([['paginated', 'Sayfa sayfa'], ['scrolled', 'Kaydırarak']] as const).map(([id, label]) => (
                <button
                  key={id}
                  type="button"
                  onClick={() => updateReader({ flow: id })}
                  className={`rounded-xl border px-3 py-2 text-xs font-semibold transition ${
                    reader.flow === id ? 'border-accent bg-accent-soft text-accent-ink' : 'border-line bg-surface text-ink-2 hover:bg-subtle'
                  }`}
                >
                  {label}
                </button>
              ))}
            </div>
          </div>

          <div className="flex flex-col gap-1.5">
            <div className="flex items-center justify-between text-xs font-medium text-ink-2">
              <span>Okuyucu metin boyutu</span>
              <span className="font-mono text-muted">%{reader.fontScale}</span>
            </div>
            <input
              type="range"
              min={80}
              max={160}
              step={5}
              value={reader.fontScale}
              onChange={(e) => updateReader({ fontScale: Number(e.target.value) })}
              className="mt-2 accent-[var(--accent)]"
            />
          </div>
        </div>

        <div className="flex flex-wrap gap-5 border-t border-line pt-3 text-sm text-ink-2">
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={reader.justify}
              onChange={(e) => updateReader({ justify: e.target.checked })}
            />
            Metni iki yana yasla
          </label>
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={reader.columns === 2}
              onChange={(e) => updateReader({ columns: e.target.checked ? 2 : 1 })}
            />
            Geniş ekranda iki sütun göster
          </label>
        </div>
      </Card>

      {/* 3. SOSYAL, GİZLİLİK VE P2P */}
      <Card className="flex flex-col gap-4 p-6">
        <div className="flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-xl bg-accent-soft text-accent-ink">
            <Shield size={18} aria-hidden />
          </span>
          <div>
            <h2 className="m-0 text-base font-semibold">Gizlilik ve sosyal tercihler</h2>
            <p className="m-0 text-xs text-muted">Okuma etkinliğinin görünürlüğü ve P2P taşınabilir profilin.</p>
          </div>
        </div>

        {social.data && (
          <label className="flex items-center justify-between gap-3 rounded-xl border border-line px-4 py-3 text-sm">
            <div>
              <div className="font-medium text-ink">Okuma etkinliklerimi akışta paylaş</div>
              <div className="text-xs text-muted">Kapalıysa başladığın, bitirdiğin veya puanladığın kitaplar akışa düşmez.</div>
            </div>
            <input
              type="checkbox"
              checked={social.data.shareActivity}
              disabled={saveSocial.isPending}
              onChange={(e) => saveSocial.mutate(
                { shareActivity: e.target.checked, muted: social.data!.muted },
                { onSuccess: () => setNotice('Sosyal gizlilik tercihin kaydedildi.') },
              )}
            />
          </label>
        )}

        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line px-4 py-3">
          <div className="flex items-center gap-2.5">
            <Globe size={18} className="text-accent-ink" />
            <div>
              <div className="text-sm font-medium text-ink">Taşınabilir P2P profili ve ortak ağlar</div>
              <div className="text-xs text-muted">Davet kodları, kapak senkronizasyonu ve CGNAT relay tünelleri.</div>
            </div>
          </div>
          <Link to="/aglar" className="inline-flex h-9 items-center rounded-lg border border-line-strong bg-surface px-3 text-xs font-semibold text-ink no-underline hover:bg-subtle">
            Ortak ağlara git
          </Link>
        </div>
      </Card>

      {/* 4. HESAP, VERİ VE ÇEVRİMDIŞI ÖNBELLEK */}
      <Card className="flex flex-col gap-4 p-6">
        <div className="flex items-center justify-between gap-2">
          <div className="flex items-center gap-2.5">
            <span className="flex size-9 items-center justify-center rounded-xl bg-accent-soft text-accent-ink">
              <HardDrive size={18} aria-hidden />
            </span>
            <div>
              <h2 className="m-0 text-base font-semibold">Hesap ve cihaz verileri</h2>
              <p className="m-0 text-xs text-muted">Şifre, kişisel veri yedekleme ve bu cihazdaki çevrimdışı önbellek.</p>
            </div>
          </div>
          {me.data && <Pill tone="neutral" dot={false}>{me.data.displayName}</Pill>}
        </div>

        <div className="flex flex-wrap gap-2.5">
          <Link
            to="/sifre"
            className="inline-flex h-10 items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink no-underline hover:bg-subtle"
          >
            <KeyRound size={15} /> Şifre değiştir
          </Link>
          <a
            href="/api/v1/me/export"
            download
            className="inline-flex h-10 items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink no-underline hover:bg-subtle"
          >
            <Download size={15} /> Verilerimi indir (JSON)
          </a>
          <Button
            variant="secondary"
            className="h-10"
            onClick={async () => {
              await clearOfflineBooks()
              setNotice('Bu cihazdaki çevrimdışı e-kitap önbelleği temizlendi.')
            }}
          >
            Çevrimdışı önbelleği temizle
          </Button>
          {me.data?.permissions.includes('settings.write') && (
            <Link
              to="/ayarlar"
              className="inline-flex h-10 items-center gap-2 rounded-[10px] bg-accent-soft px-4 text-sm font-semibold text-accent-ink no-underline hover:brightness-105"
            >
              Kütüphane yönetim ayarları →
            </Link>
          )}
        </div>
      </Card>
    </div>
  )
}
