export type Theme = 'dark' | 'light'
export type ThemeMode = 'dark' | 'light' | 'system'
export type Accent = 'blue' | 'emerald' | 'teal' | 'amber' | 'rose' | 'violet'
export type FontSizePref = 'sm' | 'md' | 'lg'

const KEY = 'kitapcell.theme'
const MODE_KEY = 'kitapcell.themeMode'
const ACCENT_KEY = 'kitapcell.accent'
const USER_ACCENT_LOCK_KEY = 'kitapcell.accent.user'
const FONT_SIZE_KEY = 'kitapcell.fontSize'

export interface ThemePalette {
  id: Accent
  label: string
  desc: string
  color: string
  darkBg: string
  darkSurface: string
  lightBg: string
  lightSurface: string
}

export const ACCENT_OPTIONS: ThemePalette[] = [
  {
    id: 'blue',
    label: 'Gece Mavisi',
    desc: 'Klasik kobalt ve serin arduvaz',
    color: '#3D6AE0',
    darkBg: '#0F1115',
    darkSurface: '#171A20',
    lightBg: '#F6F7F9',
    lightSurface: '#FFFFFF',
  },
  {
    id: 'emerald',
    label: 'Orman Zümrütü',
    desc: 'Sakin yeşil ve derin orman tonu',
    color: '#1F9D76',
    darkBg: '#0D1412',
    darkSurface: '#141E1B',
    lightBg: '#F3F8F6',
    lightSurface: '#FFFFFF',
  },
  {
    id: 'amber',
    label: 'Klasik Kitaplık',
    desc: 'Sıcak sepya, kâğıt ve kehribar',
    color: '#D9822B',
    darkBg: '#16120E',
    darkSurface: '#201A14',
    lightBg: '#FAF6EE',
    lightSurface: '#FFFDF8',
  },
  {
    id: 'teal',
    label: 'Okyanus',
    desc: 'Ferah turkuaz ve derin deniz',
    color: '#1E94A3',
    darkBg: '#0D1316',
    darkSurface: '#141D22',
    lightBg: '#F2F8FA',
    lightSurface: '#FFFFFF',
  },
  {
    id: 'rose',
    label: 'Bordo Mürekkep',
    desc: 'Zarif gül kurusu ve sıcak bordo',
    color: '#D44F6E',
    darkBg: '#150F12',
    darkSurface: '#1F161A',
    lightBg: '#FBF5F7',
    lightSurface: '#FFFFFF',
  },
  {
    id: 'violet',
    label: 'Lavanta Gece',
    desc: 'Modern mor ve derin indigo',
    color: '#7A5AF8',
    darkBg: '#110F18',
    darkSurface: '#1A1724',
    lightBg: '#F6F5FC',
    lightSurface: '#FFFFFF',
  },
]

export function resolveSystemTheme(): Theme {
  if (typeof window !== 'undefined' && window.matchMedia?.('(prefers-color-scheme: light)').matches)
    return 'light'
  return 'dark'
}

export function getThemeMode(): ThemeMode {
  try {
    const raw = localStorage.getItem(MODE_KEY)
    if (raw === 'light' || raw === 'dark' || raw === 'system') return raw
    const legacy = localStorage.getItem(KEY)
    return legacy === 'light' ? 'light' : 'dark'
  } catch {
    return 'dark'
  }
}

export function getTheme(): Theme {
  const mode = getThemeMode()
  return mode === 'system' ? resolveSystemTheme() : mode
}

export function applyThemeMode(mode: ThemeMode) {
  try {
    localStorage.setItem(MODE_KEY, mode)
  } catch { /* gizli pencere */ }
  const resolved = mode === 'system' ? resolveSystemTheme() : mode
  applyTheme(resolved)
}

export function applyTheme(theme: Theme) {
  const root = document.documentElement
  root.classList.toggle('light', theme === 'light')
  root.classList.toggle('dark', theme === 'dark')
  notifyDesktopShell(theme)
  try {
    localStorage.setItem(KEY, theme)
  } catch {
    // gizli pencere vb.
  }
}

export function getAccent(): Accent {
  try {
    const raw = localStorage.getItem(ACCENT_KEY)
    return ACCENT_OPTIONS.some((a) => a.id === raw) ? (raw as Accent) : 'blue'
  } catch {
    return 'blue'
  }
}

export function hasUserAccentOverride(): boolean {
  try {
    return localStorage.getItem(USER_ACCENT_LOCK_KEY) === '1'
  } catch {
    return false
  }
}

export function applyAccent(accent: string | undefined | null, fromUser = false) {
  const valid: Accent = ACCENT_OPTIONS.some((a) => a.id === accent) ? (accent as Accent) : 'blue'
  document.documentElement.dataset.accent = valid
  try {
    localStorage.setItem(ACCENT_KEY, valid)
    if (fromUser) localStorage.setItem(USER_ACCENT_LOCK_KEY, '1')
  } catch {
    // gizli pencere vb.
  }
}

export function getFontSizePref(): FontSizePref {
  try {
    const raw = localStorage.getItem(FONT_SIZE_KEY)
    return raw === 'sm' || raw === 'lg' ? raw : 'md'
  } catch {
    return 'md'
  }
}

export function applyFontSizePref(size: FontSizePref) {
  const px = size === 'sm' ? '15px' : size === 'lg' ? '17.5px' : '16px'
  document.documentElement.style.fontSize = px
  try {
    localStorage.setItem(FONT_SIZE_KEY, size)
  } catch { /* gizli pencere */ }
}

interface WebViewHost { postMessage(message: unknown): void }

/**
 * Masaüstü uygulamasında (WebView2) çalışıyorsak kabuğa temayı bildir; Windows başlık çubuğunu
 * aynı renge boyar. Tarayıcıda window.chrome.webview yoktur, hiçbir şey yapılmaz.
 */
function notifyDesktopShell(theme: Theme) {
  const host = (window as unknown as { chrome?: { webview?: WebViewHost } }).chrome?.webview
  host?.postMessage({ type: 'theme', theme })
}
