import { useEffect, useState } from 'react'
import { Link, Navigate, Outlet } from '@tanstack/react-router'
import { BarChart3, BookMarked, BookOpen, ClipboardCheck, Globe, Highlighter, Home, ListChecks, LogOut, Menu, Moon, PieChart, Repeat, Rss, Settings, SlidersHorizontal, Sun, User, Users, X } from 'lucide-react'
import { NotificationBell } from './NotificationBell'
import { BrandMark } from './BrandMark'
import { ApiError } from '../api/client'
import { useBranding, useLogout, useMe, useSetupStatus } from '../api/hooks'
import { ChangePassword } from '../pages/ChangePassword'
import { roleLabels } from './labels'
import { applyAccent, applyTheme, getTheme, hasUserAccentOverride, type Theme } from './theme'

const nav = [
  { to: '/', label: 'Ana sayfa', icon: Home, perm: 'reports.read' },
  { to: '/katalog', label: 'Katalog', icon: BookOpen, perm: 'catalog.read' },
  { to: '/kitapligim', label: 'Kitaplığım', icon: BookMarked, perm: null },
  { to: '/akis', label: 'Akış', icon: Rss, perm: null },
  { to: '/aglar', label: 'Ortak ağlar', icon: Globe, perm: null },
  { to: '/listeler', label: 'Listeler', icon: ListChecks, perm: null },
  { to: '/istatistik', label: 'İstatistiklerim', icon: PieChart, perm: null },
  { to: '/notlarim', label: 'Notlarım', icon: Highlighter, perm: null },
  { to: '/tercihler', label: 'Ayarlar', icon: SlidersHorizontal, perm: null },
  { to: '/odunc', label: 'Ödünç masası', icon: Repeat, perm: 'circulation.desk' },
  { to: '/uyeler', label: 'Üyeler', icon: Users, perm: 'members.read' },
  { to: '/sayim', label: 'Raf sayımı', icon: ClipboardCheck, perm: 'catalog.write' },
  { to: '/raporlar', label: 'Raporlar', icon: BarChart3, perm: 'reports.read' },
  { to: '/ayarlar', label: 'Kütüphane ayarları', icon: Settings, perm: 'settings.write' },
  { to: '/hesabim', label: 'Hesabım', icon: User, perm: null },
] as const

export function AppShell() {
  const setup = useSetupStatus()
  const me = useMe()
  const branding = useBranding()
  const logout = useLogout()
  const [theme, setTheme] = useState<Theme>(getTheme)
  const [menuOpen, setMenuOpen] = useState(false)

  useEffect(() => {
    if (me.data?.accent && !hasUserAccentOverride()) applyAccent(me.data.accent)
  }, [me.data?.accent])

  if (setup.data && !setup.data.isConfigured) return <Navigate to="/kurulum" />
  if (me.error instanceof ApiError && me.error.status === 401) return <Navigate to="/giris" />
  if (!me.data) return <div className="p-8 text-muted">Yükleniyor…</div>

  const user = me.data
  const hasLogo = branding.data?.hasLogo ?? user.hasLogo
  const logoStamp = branding.data?.logoStamp
  const toggleTheme = () => {
    const next = theme === 'dark' ? 'light' : 'dark'
    applyTheme(next)
    setTheme(next)
  }

  return (
    <div className="flex min-h-screen flex-col md:flex-row">
      {/* Telefonda: ince üst çubuk + açılır menü */}
      <div className="sticky top-0 z-20 flex h-14 items-center gap-3 border-b border-line bg-surface px-4 md:hidden">
        <Link to="/" onClick={() => setMenuOpen(false)} className="flex items-center gap-2 text-ink no-underline">
          <BrandMark hasLogo={hasLogo} logoStamp={logoStamp} />
          <span className="text-base font-bold">KitapCell</span>
        </Link>
        <span className="ml-auto"><NotificationBell /></span>
        <button type="button" aria-expanded={menuOpen} aria-controls="ana-menu" onClick={() => setMenuOpen((o) => !o)}
          aria-label={menuOpen ? 'Menüyü kapat' : 'Menüyü aç'} className="flex size-10 items-center justify-center rounded-lg text-ink hover:bg-subtle">
          {menuOpen ? <X size={22} aria-hidden /> : <Menu size={22} aria-hidden />}
        </button>
      </div>
      <nav id="ana-menu" aria-label="Ana menü"
        className={`${menuOpen ? 'flex' : 'hidden'} relative flex-col gap-1 border-b border-line bg-surface px-3.5 py-3 md:sticky md:top-0 md:flex md:h-screen md:w-[240px] md:shrink-0 md:border-r md:border-b-0 md:py-5`}>
        <Link to="/" className="mb-3 hidden items-center gap-2.5 px-2.5 pb-2 text-ink no-underline md:flex">
          <BrandMark hasLogo={hasLogo} logoStamp={logoStamp} />
          <span className="flex min-w-0 flex-1 flex-col leading-tight">
            <span className="text-base font-bold">KitapCell</span>
            <span className="truncate text-xs text-muted">{user.libraryName}</span>
          </span>
        </Link>
        <span className="absolute left-[196px] top-5 hidden md:block"><NotificationBell /></span>
        {/* Menü öğeleri kendi içinde kayar; kullanıcı paneli her zaman en altta sabit kalır. */}
        <div className="flex min-h-0 flex-1 flex-col gap-1 overflow-y-auto">
        {nav
          .filter((n) => n.perm === null || user.permissions.includes(n.perm))
          // Personel olmayanın ana sayfası zaten Hesabım; menüde iki kez görünmesin.
          .filter((n) => !(n.to === '/hesabim' && !user.permissions.includes('reports.read')))
          // Kişisel profilde ödünç masası yok: "kime verdim" kitap sayfasından yapılır.
          .filter((n) => !(user.profile === 'personal' && (n.to === '/odunc' || n.to === '/sayim')))
          .filter((n) => !(user.profile === 'personal' && (n.to === '/hesabim' || n.to === '/kitapligim')))
          .filter((n) => !(n.to === '/akis' && !user.socialEnabled))
          .map(({ to, label, icon: Icon }) => (
            <Link
              key={to}
              to={to}
              onClick={() => setMenuOpen(false)}
              activeOptions={{ exact: to === '/' }}
              className="flex min-h-10 items-center gap-3 rounded-lg px-2.5 text-sm font-medium text-ink-2 no-underline hover:bg-subtle"
              activeProps={{ className: '!bg-accent-soft !text-accent-ink font-semibold', 'aria-current': 'page' }}
            >
              <Icon size={18} aria-hidden />
              {label}
            </Link>
          ))}
        </div>
        <div className="flex shrink-0 items-center gap-2.5 border-t border-line px-2.5 pt-4">
          <span aria-hidden className="flex size-[34px] items-center justify-center rounded-full bg-subtle text-[13px] font-semibold text-ink-2">
            {user.displayName.split(' ').map((p) => p[0]).join('').slice(0, 2)}
          </span>
          <span className="flex min-w-0 flex-1 flex-col leading-tight">
            <span className="truncate text-sm font-semibold">{user.displayName}</span>
            <span className="text-xs text-muted">{roleLabels[user.role] ?? user.role}</span>
          </span>
          <button
            type="button"
            onClick={toggleTheme}
            aria-label={theme === 'dark' ? 'Açık temaya geç' : 'Koyu temaya geç'}
            className="flex size-9 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"
          >
            {theme === 'dark' ? <Sun size={18} aria-hidden /> : <Moon size={18} aria-hidden />}
          </button>
          <button
            type="button"
            onClick={() => logout.mutate()}
            aria-label="Çıkış yap"
            className="flex size-9 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"
          >
            <LogOut size={18} aria-hidden />
          </button>
        </div>
      </nav>
      <main className="min-w-0 flex-1 px-4 pt-5 pb-12 md:px-8 md:pt-7">
        {user.mustChangePassword ? <ChangePassword forced /> : <Outlet />}
      </main>
    </div>
  )
}
