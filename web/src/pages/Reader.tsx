import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, Navigate, useParams } from '@tanstack/react-router'
import { ArrowLeft, ChevronLeft, ChevronRight, Minus, Plus } from 'lucide-react'
import { ApiError, csrfHeader } from '../api/client'
import { getProgress, useFileInfo, useMe } from '../api/hooks'

// ── Okuma tercihleri (cihaza özel, tarayıcıda saklanır) ──────────────────────

type ReaderTheme = 'light' | 'sepia' | 'dark'

interface Prefs {
  theme: ReaderTheme
  fontScale: number // EPUB yazı boyutu, %
  zoom: number // PDF yakınlaştırma, sayfa genişliğine göre
}

const PREFS_KEY = 'kitapcell.reader'
const defaultPrefs: Prefs = { theme: 'dark', fontScale: 100, zoom: 1 }

function loadPrefs(): Prefs {
  try {
    const raw = localStorage.getItem(PREFS_KEY)
    return raw ? { ...defaultPrefs, ...(JSON.parse(raw) as Partial<Prefs>) } : defaultPrefs
  } catch {
    return defaultPrefs
  }
}

function savePrefs(p: Prefs) {
  try {
    localStorage.setItem(PREFS_KEY, JSON.stringify(p))
  } catch {
    // gizli pencere vb.
  }
}

const palette: Record<ReaderTheme, { bg: string; fg: string; label: string }> = {
  light: { bg: '#FFFFFF', fg: '#1A1A1A', label: 'Açık' },
  sepia: { bg: '#F4ECD8', fg: '#433422', label: 'Sepya' },
  dark: { bg: '#121212', fg: '#D8D8D8', label: 'Koyu' },
}

// PDF'te sayfa rengi değiştirilemediği için filtreyle yaklaşık tema.
const pdfFilter: Record<ReaderTheme, string> = {
  light: 'none',
  sepia: 'sepia(0.35) brightness(0.97)',
  dark: 'invert(0.88) hue-rotate(180deg)',
}

function deviceLabel(): string {
  const ua = navigator.userAgent
  const os = /Android/i.test(ua) ? 'Android' : /iPhone|iPad/i.test(ua) ? 'iOS' : /Windows/i.test(ua) ? 'Windows'
    : /Mac OS/i.test(ua) ? 'macOS' : /Linux/i.test(ua) ? 'Linux' : 'Cihaz'
  const browser = /Edg\//.test(ua) ? 'Edge' : /Firefox\//.test(ua) ? 'Firefox' : /Chrome\//.test(ua) ? 'Chrome'
    : /Safari\//.test(ua) ? 'Safari' : 'Tarayıcı'
  return `${browser} · ${os}`
}

// ── İlerleme kaydı: birkaç saniyede bir ve sayfadan çıkarken ─────────────────

function useProgressSaver(fileId: number) {
  const pending = useRef<{ locator: string; percent: number } | null>(null)
  const timer = useRef<number | undefined>(undefined)

  const flush = useCallback((keepalive = false) => {
    const p = pending.current
    if (!p) return
    pending.current = null
    void fetch(`/api/v1/files/${fileId}/progress`, {
      method: 'PUT',
      credentials: 'same-origin',
      keepalive,
      headers: { ...csrfHeader, 'Content-Type': 'application/json' },
      body: JSON.stringify({ locator: p.locator, percent: Math.min(1, Math.max(0, p.percent)), deviceLabel: deviceLabel() }),
    }).catch(() => {
      // ağ yoksa bir sonraki değişiklikte tekrar denenir
    })
  }, [fileId])

  const report = useCallback((locator: string, percent: number) => {
    pending.current = { locator, percent }
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => flush(), 3000)
  }, [flush])

  useEffect(() => {
    const onHide = () => { if (document.visibilityState === 'hidden') flush(true) }
    document.addEventListener('visibilitychange', onHide)
    window.addEventListener('pagehide', onHide)
    return () => {
      document.removeEventListener('visibilitychange', onHide)
      window.removeEventListener('pagehide', onHide)
      window.clearTimeout(timer.current)
      flush(true)
    }
  }, [flush])

  return report
}

// ── Sayfa ───────────────────────────────────────────────────────────────────

export function Reader() {
  const { fileId } = useParams({ strict: false }) as { fileId: string }
  const id = Number(fileId)
  const me = useMe()
  const info = useFileInfo(id)
  const [prefs, setPrefsState] = useState<Prefs>(loadPrefs)
  const [start, setStart] = useState<{ locator: string | null } | null>(null)
  const [percent, setPercent] = useState(0)
  const [label, setLabel] = useState('')
  const nav = useRef<{ prev: () => void; next: () => void } | null>(null)
  const report = useProgressSaver(id)

  const setPrefs = (p: Partial<Prefs>) => {
    setPrefsState((old) => {
      const next = { ...old, ...p }
      savePrefs(next)
      return next
    })
  }

  // Kalınan yeri bir kez oku; misafirde (oturum yok) baştan başlar.
  useEffect(() => {
    let alive = true
    getProgress(id)
      .then((p) => { if (alive) setStart({ locator: p?.locator ?? null }) })
      .catch(() => { if (alive) setStart({ locator: null }) })
    return () => { alive = false }
  }, [id])

  const onMove = useCallback((locator: string, pct: number, text: string) => {
    setPercent(pct)
    setLabel(text)
    if (me.data) report(locator, pct)
  }, [me.data, report])

  if (info.error instanceof ApiError && info.error.status === 401) return <Navigate to="/giris" />
  const colors = palette[prefs.theme]

  return (
    <div className="flex h-dvh flex-col" style={{ background: colors.bg, color: colors.fg, colorScheme: prefs.theme === 'dark' ? 'dark' : 'light' }}>
      <header className="flex h-12 shrink-0 items-center gap-3 border-b px-3" style={{ borderColor: `${colors.fg}22` }}>
        <Link
          to={info.data ? '/kitap/$id' : '/katalog'}
          params={info.data ? { id: String(info.data.workId) } : undefined}
          aria-label="Kitaba dön"
          className="flex size-9 items-center justify-center rounded-lg no-underline"
          style={{ color: colors.fg }}
        >
          <ArrowLeft size={18} aria-hidden />
        </Link>
        <div className="min-w-0 flex-1 leading-tight">
          <div className="truncate text-sm font-semibold">{info.data?.title ?? 'Yükleniyor…'}</div>
          <div className="truncate text-xs opacity-70">{info.data?.authors.join(', ')}</div>
        </div>
        <div role="group" aria-label="Okuma teması" className="flex gap-1">
          {(Object.keys(palette) as ReaderTheme[]).map((t) => (
            <button
              key={t}
              type="button"
              onClick={() => setPrefs({ theme: t })}
              aria-pressed={prefs.theme === t}
              title={palette[t].label}
              className="size-7 rounded-full border-2"
              style={{ background: palette[t].bg, borderColor: prefs.theme === t ? '#3D6AE0' : `${colors.fg}44` }}
            >
              <span className="sr-only">{palette[t].label}</span>
            </button>
          ))}
        </div>
        <div role="group" aria-label={info.data?.format === 'pdf' ? 'Yakınlaştırma' : 'Yazı boyutu'} className="flex items-center gap-1">
          <IconBtn
            label="Küçült"
            color={colors.fg}
            onClick={() => info.data?.format === 'pdf'
              ? setPrefs({ zoom: Math.max(0.5, +(prefs.zoom - 0.1).toFixed(1)) })
              : setPrefs({ fontScale: Math.max(70, prefs.fontScale - 10) })}
          ><Minus size={16} aria-hidden /></IconBtn>
          <span className="w-11 text-center text-xs tabular-nums">
            {info.data?.format === 'pdf' ? `%${Math.round(prefs.zoom * 100)}` : `%${prefs.fontScale}`}
          </span>
          <IconBtn
            label="Büyüt"
            color={colors.fg}
            onClick={() => info.data?.format === 'pdf'
              ? setPrefs({ zoom: Math.min(3, +(prefs.zoom + 0.1).toFixed(1)) })
              : setPrefs({ fontScale: Math.min(200, prefs.fontScale + 10) })}
          ><Plus size={16} aria-hidden /></IconBtn>
        </div>
      </header>

      <div className="relative min-h-0 flex-1">
        {info.isError && !(info.error instanceof ApiError && info.error.status === 401) && (
          <p role="alert" className="p-8">Dosya açılamadı.</p>
        )}
        {info.data && start && (info.data.format === 'pdf'
          ? <PdfView fileId={id} start={start.locator} prefs={prefs} onMove={onMove} navRef={nav} />
          : <EpubView fileId={id} start={start.locator} prefs={prefs} onMove={onMove} navRef={nav} />)}
      </div>

      <footer className="flex h-11 shrink-0 items-center gap-3 border-t px-3 text-xs" style={{ borderColor: `${colors.fg}22` }}>
        <IconBtn label="Önceki sayfa" color={colors.fg} onClick={() => nav.current?.prev()}><ChevronLeft size={18} aria-hidden /></IconBtn>
        <div className="h-1 flex-1 overflow-hidden rounded-full" style={{ background: `${colors.fg}22` }}>
          <div className="h-full rounded-full bg-accent" style={{ width: `${Math.round(percent * 100)}%` }} />
        </div>
        <span className="min-w-24 text-right tabular-nums opacity-80">{label}</span>
        <IconBtn label="Sonraki sayfa" color={colors.fg} onClick={() => nav.current?.next()}><ChevronRight size={18} aria-hidden /></IconBtn>
      </footer>
    </div>
  )
}

function IconBtn({ label, color, onClick, children }: { label: string; color: string; onClick: () => void; children: React.ReactNode }) {
  return (
    <button type="button" aria-label={label} title={label} onClick={onClick}
      className="flex size-8 items-center justify-center rounded-lg hover:bg-black/10" style={{ color }}>
      {children}
    </button>
  )
}

interface ViewProps {
  fileId: number
  start: string | null
  prefs: Prefs
  onMove: (locator: string, percent: number, label: string) => void
  navRef: React.RefObject<{ prev: () => void; next: () => void } | null>
}

function isTyping(e: KeyboardEvent) {
  const t = e.target as HTMLElement | null
  return !!t && (t.tagName === 'INPUT' || t.tagName === 'TEXTAREA' || t.isContentEditable)
}

// ── PDF: PDF.js ile sayfa sayfa; dosya Range istekleriyle parça parça iner ──

type PdfDoc = import('pdfjs-dist').PDFDocumentProxy

function PdfView({ fileId, start, prefs, onMove, navRef }: ViewProps) {
  const box = useRef<HTMLDivElement>(null)
  const canvas = useRef<HTMLCanvasElement>(null)
  const [doc, setDoc] = useState<PdfDoc | null>(null)
  const [page, setPage] = useState(() => Math.max(1, Number.parseInt(start ?? '1', 10) || 1))
  const [size, setSize] = useState({ w: 0, h: 0 })
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let cancelled = false
    let task: { destroy: () => Promise<void> } | null = null
    void (async () => {
      try {
        const pdfjs = await import('pdfjs-dist')
        pdfjs.GlobalWorkerOptions.workerSrc = new URL('pdfjs-dist/build/pdf.worker.min.mjs', import.meta.url).toString()
        const loading = pdfjs.getDocument({ url: `/api/v1/files/${fileId}/content`, withCredentials: true, disableAutoFetch: true })
        task = loading
        const loaded = await loading.promise
        if (!cancelled) setDoc(loaded)
      } catch {
        if (!cancelled) setError('PDF açılamadı.')
      }
    })()
    return () => { cancelled = true; void task?.destroy() }
  }, [fileId])

  useEffect(() => {
    const el = box.current
    if (!el) return
    const ro = new ResizeObserver(() => setSize({ w: el.clientWidth, h: el.clientHeight }))
    ro.observe(el)
    return () => ro.disconnect()
  }, [])

  const total = doc?.numPages ?? 0
  const go = useCallback((n: number) => setPage((p) => Math.min(Math.max(1, n === 0 ? p : n), total || p)), [total])

  useEffect(() => {
    navRef.current = { prev: () => setPage((p) => Math.max(1, p - 1)), next: () => setPage((p) => Math.min(total || p, p + 1)) }
  }, [navRef, total])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (isTyping(e)) return
      if (['ArrowRight', 'PageDown', ' '].includes(e.key)) { e.preventDefault(); navRef.current?.next() }
      else if (['ArrowLeft', 'PageUp'].includes(e.key)) { e.preventDefault(); navRef.current?.prev() }
      else if (e.key === 'Home') go(1)
      else if (e.key === 'End' && total) go(total)
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [go, navRef, total])

  useEffect(() => {
    if (!doc || !canvas.current || size.w === 0) return
    const n = Math.min(page, doc.numPages)
    let cancelled = false
    let task: { cancel: () => void; promise: Promise<void> } | null = null
    void (async () => {
      const p = await doc.getPage(n)
      if (cancelled) return
      const base = p.getViewport({ scale: 1 })
      // %100 = sayfanın tamamı görünür (genişliğe ve yüksekliğe sığdır)
      const fit = Math.min((size.w - 32) / base.width, (size.h - 32) / base.height)
      const scale = Math.max(0.1, fit) * prefs.zoom
      const viewport = p.getViewport({ scale })
      const ratio = window.devicePixelRatio || 1
      const c = canvas.current!
      c.width = Math.floor(viewport.width * ratio)
      c.height = Math.floor(viewport.height * ratio)
      c.style.width = `${Math.floor(viewport.width)}px`
      c.style.height = `${Math.floor(viewport.height)}px`
      task = p.render({ canvas: c, viewport, transform: ratio === 1 ? undefined : [ratio, 0, 0, ratio, 0, 0] })
      try { await task.promise } catch { /* iptal */ }
    })()
    onMove(String(n), doc.numPages ? n / doc.numPages : 0, `${n} / ${doc.numPages}`)
    box.current?.scrollTo({ top: 0 })
    return () => { cancelled = true; task?.cancel() }
  }, [doc, page, size, prefs.zoom, onMove])

  return (
    <div ref={box} className="absolute inset-0 overflow-auto">
      {error && <p role="alert" className="p-8">{error}</p>}
      {!doc && !error && <p className="p-8 opacity-70">Yükleniyor…</p>}
      <div className="flex min-h-full justify-center p-4">
        <canvas ref={canvas} aria-label={`Sayfa ${page}`} className="h-fit bg-white shadow-lg" style={{ filter: pdfFilter[prefs.theme] }} />
      </div>
    </div>
  )
}

// ── EPUB: foliate-js ────────────────────────────────────────────────────────

interface FoliateView extends HTMLElement {
  open(book: Blob | string): Promise<void>
  init(opts: { lastLocation?: string | null; showTextStart?: boolean }): Promise<void>
  goLeft(): Promise<void>
  goRight(): Promise<void>
  close(): void
  renderer: HTMLElement & { setStyles?: (css: string) => void }
}

interface RelocateDetail {
  fraction: number
  cfi: string
  tocItem?: { label?: string }
}

function epubCss(prefs: Prefs) {
  const c = palette[prefs.theme]
  return `
    html { color-scheme: ${prefs.theme === 'dark' ? 'dark' : 'light'}; }
    html, body { background: transparent !important; color: ${c.fg} !important; }
    body { font-size: ${prefs.fontScale}% !important; }
    body * { color: inherit !important; background-color: transparent !important; }
    a:link, a:visited { color: ${prefs.theme === 'dark' ? '#9DB8FF' : '#1E43A8'} !important; }
    p, li, blockquote, dd { line-height: 1.55; text-align: justify; hyphens: auto; widows: 2; orphans: 2; }
    img, svg { max-width: 100%; height: auto; }
    pre { white-space: pre-wrap !important; }
  `
}

function EpubView({ fileId, start, prefs, onMove, navRef }: ViewProps) {
  const host = useRef<HTMLDivElement>(null)
  const view = useRef<FoliateView | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [ready, setReady] = useState(false)
  const prefsRef = useRef(prefs)
  prefsRef.current = prefs

  useEffect(() => {
    let cancelled = false
    let el: FoliateView | null = null
    const onKey = (e: KeyboardEvent) => {
      if (isTyping(e)) return
      if (['ArrowRight', 'PageDown'].includes(e.key)) { e.preventDefault(); void el?.goRight() }
      else if (['ArrowLeft', 'PageUp'].includes(e.key)) { e.preventDefault(); void el?.goLeft() }
    }
    void (async () => {
      try {
        await import('foliate-js/view.js')
        const res = await fetch(`/api/v1/files/${fileId}/content`, { credentials: 'same-origin' })
        if (!res.ok) throw new Error(String(res.status))
        const blob = await res.blob()
        if (cancelled) return
        el = document.createElement('foliate-view') as FoliateView
        el.style.display = 'block'
        el.style.height = '100%'
        host.current!.append(el)
        view.current = el
        el.addEventListener('relocate', (e) => {
          const d = (e as CustomEvent<RelocateDetail>).detail
          const pct = d.fraction ?? 0
          onMove(d.cfi, pct, d.tocItem?.label ? `${d.tocItem.label} · %${Math.round(pct * 100)}` : `%${Math.round(pct * 100)}`)
        })
        el.addEventListener('load', (e) => {
          const doc = (e as CustomEvent<{ doc: Document }>).detail.doc
          doc.addEventListener('keydown', onKey)
        })
        await el.open(new File([blob], 'kitap.epub', { type: 'application/epub+zip' }))
        el.renderer.setAttribute('max-inline-size', '760px')
        el.renderer.setAttribute('margin', '40px')
        el.renderer.setStyles?.(epubCss(prefsRef.current))
        await el.init({ lastLocation: start, showTextStart: !start })
        if (!cancelled) setReady(true)
      } catch {
        if (!cancelled) setError('EPUB açılamadı.')
      }
    })()
    document.addEventListener('keydown', onKey)
    navRef.current = { prev: () => void view.current?.goLeft(), next: () => void view.current?.goRight() }
    return () => {
      cancelled = true
      document.removeEventListener('keydown', onKey)
      el?.close()
      el?.remove()
      view.current = null
    }
    // start sadece ilk açılışta kullanılır
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [fileId])

  useEffect(() => {
    if (ready) view.current?.renderer.setStyles?.(epubCss(prefs))
  }, [prefs, ready])

  return (
    <div className="absolute inset-0">
      {error && <p role="alert" className="p-8">{error}</p>}
      {!ready && !error && <p className="absolute p-8 opacity-70">Yükleniyor…</p>}
      <div ref={host} className="h-full" />
    </div>
  )
}
