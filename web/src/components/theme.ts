export type Theme = 'dark' | 'light'

const KEY = 'kitapcell.theme'

export function getTheme(): Theme {
  try {
    return localStorage.getItem(KEY) === 'light' ? 'light' : 'dark'
  } catch {
    return 'dark'
  }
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

interface WebViewHost { postMessage(message: unknown): void }

/**
 * Masaüstü uygulamasında (WebView2) çalışıyorsak kabuğa temayı bildir; Windows başlık çubuğunu
 * aynı renge boyar. Tarayıcıda window.chrome.webview yoktur, hiçbir şey yapılmaz.
 */
function notifyDesktopShell(theme: Theme) {
  const host = (window as unknown as { chrome?: { webview?: WebViewHost } }).chrome?.webview
  host?.postMessage({ type: 'theme', theme })
}
