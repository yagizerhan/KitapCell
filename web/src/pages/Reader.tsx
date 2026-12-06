import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Link, Navigate, useParams, useSearch } from '@tanstack/react-router'
import {
  ArrowLeft, Bookmark, BookmarkCheck, ChevronLeft, ChevronRight, Copy, Highlighter, List, Maximize, Minus, Plus, Search, StickyNote, Trash2, Type, X,
} from 'lucide-react'
import { ApiError, csrfHeader } from '../api/client'
import { getProgress, useAddAnnotation, useAnnotations, useDeleteAnnotation, useFileInfo, useMe, useUpdateAnnotation } from '../api/hooks'
import type { Annotation, HighlightColor } from '../api/types'
import { highlightColors } from '../components/highlight'
import { flushOfflineProgress, getOfflineBookBlob, getOfflineFileInfo, getOfflineProgress, isBookOffline, saveOfflineProgress } from '../lib/offlineBooks'

// ── Okuma tercihleri (cihaza özel, tarayıcıda saklanır) ──────────────────────

type ReaderTheme = 'light' | 'sepia' | 'dark'
type FontChoice = 'publisher' | 'serif' | 'sans' | 'mono'

interface Prefs {
  theme: ReaderTheme
  fontScale: number // EPUB yazı boyutu, %
  zoom: number // PDF yakınlaştırma, sayfa genişliğine göre
  font: FontChoice
  lineHeight: number
  /** Kenar boşluğu: yan boşluk yüzdesi */
  gap: number
  justify: boolean
  flow: 'paginated' | 'scrolled'
  columns: 1 | 2
}

const PREFS_KEY = 'kitapcell.reader'
const defaultPrefs: Prefs = {
  theme: 'dark', fontScale: 100, zoom: 1, font: 'publisher', lineHeight: 1.55, gap: 6, justify: true, flow: 'paginated', columns: 2,
}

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

const fonts: Record<FontChoice, { label: string; css: string | null }> = {
  publisher: { label: 'Yayıncının', css: null },
  serif: { label: 'Tırnaklı', css: 'Georgia, "Iowan Old Style", "Times New Roman", serif' },
  sans: { label: 'Tırnaksız', css: 'system-ui, "Segoe UI", Roboto, sans-serif' },
  mono: { label: 'Eş aralıklı', css: 'ui-monospace, Consolas, monospace' },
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
    const pct = Math.min(1, Math.max(0, p.percent))
    saveOfflineProgress(fileId, p.locator, pct, true)
    void fetch(`/api/v1/files/${fileId}/progress`, {
      method: 'PUT',
      credentials: 'same-origin',
      keepalive,
      headers: { ...csrfHeader, 'Content-Type': 'application/json' },
      body: JSON.stringify({ locator: p.locator, percent: pct, deviceLabel: deviceLabel() }),
    }).then((res) => {
      if (res.ok) saveOfflineProgress(fileId, p.locator, pct, false)
    }).catch(() => {
      // ağ yoksa bir sonraki değişiklikte veya bağlantı gelince tekrar denenir
    })
  }, [fileId])

  useEffect(() => {
    const sync = () => void flushOfflineProgress(fileId, deviceLabel())
    if (navigator.onLine) sync()
    window.addEventListener('online', sync)
    return () => window.removeEventListener('online', sync)
  }, [fileId])

  const report = useCallback((locator: string, percent: number) => {
    pending.current = { locator, percent }
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => flush(), 3000)
  }, [flush])

  // Sayfa çevrilmese de açık okuyucu süre saysın: dakikada bir son konumu yeniden gönder.
  const last = useRef<{ locator: string; percent: number } | null>(null)
  useEffect(() => {
    const t = window.setInterval(() => {
      if (document.visibilityState === 'visible' && last.current && !pending.current) {
        pending.current = last.current
        flush()
      }
    }, 60_000)
    return () => window.clearInterval(t)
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

  return useCallback((locator: string, percent: number) => {
    last.current = { locator, percent }
    report(locator, percent)
  }, [report])
}

// ── Görünüm (PDF / EPUB) ile sayfa arasındaki köprü ─────────────────────────

export interface TocItem { label: string; target: string; children: TocItem[] }

export interface SearchHit { locator: string; section: string; pre: string; match: string; post: string }

export interface Selection { locator: string; text: string; clear: () => void }

interface ViewHandle {
  prev: () => void
  next: () => void
  goTo: (locator: string) => void
  toc: () => Promise<TocItem[]>
  search: (query: string, onHit: (hits: SearchHit[]) => void, onProgress: (p: number) => void) => Promise<void>
  clearSearch: () => void
  /** Vurguları çizer (EPUB); PDF'te yok sayılır. */
  setHighlights: (list: Annotation[]) => void
}

interface ViewProps {
  fileId: number
  start: string | null
  prefs: Prefs
  onMove: (locator: string, percent: number, label: string) => void
  navRef: React.RefObject<ViewHandle | null>
  onSelect: (s: Selection | null) => void
  onShowAnnotation: (locator: string) => void
}

type Panel = 'toc' | 'marks' | 'search' | 'type' | null

// ── Sayfa ───────────────────────────────────────────────────────────────────

export function Reader() {
  const { fileId } = useParams({ strict: false }) as { fileId: string }
  const { at } = useSearch({ strict: false }) as { at?: string }
  const id = Number(fileId)
  const me = useMe()
  const info = useFileInfo(id)
  const fileInfo = info.data ?? getOfflineFileInfo(id)
  const signedIn = !!me.data
  const annotations = useAnnotations(id)
  const addAnnotation = useAddAnnotation(id)
  const [prefs, setPrefsState] = useState<Prefs>(loadPrefs)
  const [loadedStart, setLoadedStart] = useState<{ locator: string | null } | null>(null)
  const start = at ? { locator: at } : loadedStart
  const [pos, setPos] = useState({ locator: '', percent: 0, label: '' })
  const [panel, setPanel] = useState<Panel>(null)
  const [selection, setSelection] = useState<Selection | null>(null)
  const [focused, setFocused] = useState<number | null>(null)
  const nav = useRef<ViewHandle | null>(null)
  const report = useProgressSaver(id)
  const isPdf = fileInfo?.format === 'pdf'
  const list = useMemo(() => (signedIn ? annotations.data ?? [] : []), [signedIn, annotations.data])

  const setPrefs = (p: Partial<Prefs>) => {
    setPrefsState((old) => {
      const next = { ...old, ...p }
      savePrefs(next)
      return next
    })
  }

  // Kalınan yeri bir kez oku; "Kitapta aç" bağlantısıyla gelindiyse oraya git; çevrimdışıysa yerel yedeği kullan.
  useEffect(() => {
    if (at) return
    let alive = true
    getProgress(id)
      .then((p) => { if (alive) setLoadedStart({ locator: p?.locator ?? getOfflineProgress(id)?.locator ?? null }) })
      .catch(() => { if (alive) setLoadedStart({ locator: getOfflineProgress(id)?.locator ?? null }) })
    return () => { alive = false }
  }, [id, at])

  const onMove = useCallback((locator: string, pct: number, text: string) => {
    setPos({ locator, percent: pct, label: text })
    if (me.data || isBookOffline(id)) report(locator, pct)
  }, [id, me.data, report])

  // Vurgular yüklendikçe/değiştikçe yeniden çizilir.
  useEffect(() => {
    nav.current?.setHighlights(list.filter((a) => a.kind !== 'bookmark'))
  }, [list])

  const onShowAnnotation = useCallback((locator: string) => {
    const a = (annotations.data ?? []).find((x) => x.locator === locator)
    if (a) { setFocused(a.id); setPanel('marks') }
  }, [annotations.data])

  const bookmarkHere = list.find((a) => a.kind === 'bookmark' && a.locator === pos.locator)
  const del = useDeleteAnnotation()
  const toggleBookmark = () => {
    if (!signedIn || !pos.locator) return
    if (bookmarkHere) del.mutate(bookmarkHere.id)
    else addAnnotation.mutate({ kind: 'bookmark', locator: pos.locator, text: pos.label || null, note: null, color: null, percent: pos.percent })
  }

  const highlight = (color: HighlightColor, withNote = false) => {
    if (!selection) return
    const note = withNote ? prompt('Not') : null
    if (withNote && note === null) return
    addAnnotation.mutate(
      { kind: withNote ? 'note' : 'highlight', locator: selection.locator, text: selection.text.slice(0, 4000), note: note?.trim() || null, color, percent: pos.percent },
      { onSuccess: () => { selection.clear(); setSelection(null) } },
    )
  }

  // Klavye: b = yer imi, t = içindekiler, f / Ctrl+F = ara, Esc = paneli kapat
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (isTyping(e)) return
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') { e.preventDefault(); setPanel('search') }
      else if (e.key === 'Escape') { setPanel(null); setSelection(null) }
      else if (e.key === 't' && !e.ctrlKey) setPanel((p) => (p === 'toc' ? null : 'toc'))
      else if (e.key === 'b' && !e.ctrlKey) toggleBookmark()
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  })

  if (!fileInfo && info.error instanceof ApiError && info.error.status === 401) return <Navigate to="/giris" />
  const colors = palette[prefs.theme]
  const togglePanel = (p: Panel) => setPanel((cur) => (cur === p ? null : p))

  return (
    <div className="flex h-dvh flex-col" style={{ background: colors.bg, color: colors.fg, colorScheme: prefs.theme === 'dark' ? 'dark' : 'light' }}>
      <header className="flex h-12 shrink-0 items-center gap-1.5 border-b px-2 sm:gap-3 sm:px-3" style={{ borderColor: `${colors.fg}22` }}>
        <Link
          to={fileInfo ? '/kitap/$id' : '/katalog'}
          params={fileInfo ? { id: String(fileInfo.workId) } : undefined}
          aria-label="Kitaba dön"
          className="flex size-9 items-center justify-center rounded-lg no-underline"
          style={{ color: colors.fg }}
        >
          <ArrowLeft size={18} aria-hidden />
        </Link>
        <div className="min-w-0 flex-1 leading-tight">
          <div className="truncate text-sm font-semibold">{fileInfo?.title ?? 'Yükleniyor…'}</div>
          <div className="truncate text-xs opacity-70">{fileInfo?.authors.join(', ')}</div>
        </div>
        <IconBtn label="İçindekiler (t)" color={colors.fg} active={panel === 'toc'} onClick={() => togglePanel('toc')}><List size={18} aria-hidden /></IconBtn>
        <IconBtn label="Kitapta ara (Ctrl+F)" color={colors.fg} active={panel === 'search'} onClick={() => togglePanel('search')}><Search size={17} aria-hidden /></IconBtn>
        {signedIn && (
          <>
            <IconBtn label="Yer imleri ve notlar" color={colors.fg} active={panel === 'marks'} onClick={() => togglePanel('marks')}><Highlighter size={17} aria-hidden /></IconBtn>
            <IconBtn label={bookmarkHere ? 'Yer imini kaldır (b)' : 'Yer imi koy (b)'} color={colors.fg} onClick={toggleBookmark}>
              {bookmarkHere ? <BookmarkCheck size={18} aria-hidden className="text-accent" /> : <Bookmark size={18} aria-hidden />}
            </IconBtn>
          </>
        )}
        <IconBtn label="Görünüm" color={colors.fg} active={panel === 'type'} onClick={() => togglePanel('type')}><Type size={17} aria-hidden /></IconBtn>
        <IconBtn label="Tam ekran" color={colors.fg} onClick={() => {
          if (document.fullscreenElement) void document.exitFullscreen()
          else void document.documentElement.requestFullscreen?.().catch(() => undefined)
        }}><Maximize size={16} aria-hidden /></IconBtn>
      </header>

      <div className="relative flex min-h-0 flex-1">
        <div className="relative min-w-0 flex-1">
          {!fileInfo && info.isError && !(info.error instanceof ApiError && info.error.status === 401) && (
            <p role="alert" className="p-8">Dosya açılamadı.</p>
          )}
          {fileInfo && start && (isPdf
            ? <PdfView fileId={id} start={start.locator} prefs={prefs} onMove={onMove} navRef={nav} onSelect={setSelection} onShowAnnotation={onShowAnnotation} />
            : <EpubView fileId={id} format={fileInfo.format} start={start.locator} prefs={prefs} onMove={onMove} navRef={nav} onSelect={setSelection} onShowAnnotation={onShowAnnotation} />)}
        </div>
        {panel && (
          <aside aria-label="Okuyucu paneli" className="absolute inset-y-0 right-0 z-20 flex w-full max-w-[380px] flex-col border-l shadow-2xl sm:relative sm:shadow-none"
            style={{ background: colors.bg, borderColor: `${colors.fg}22` }}>
            <div className="flex h-11 shrink-0 items-center gap-2 border-b px-3" style={{ borderColor: `${colors.fg}22` }}>
              <span className="flex-1 text-sm font-semibold">
                {{ toc: 'İçindekiler', marks: 'Yer imleri ve notlar', search: 'Kitapta ara', type: 'Görünüm' }[panel]}
              </span>
              <IconBtn label="Kapat" color={colors.fg} onClick={() => setPanel(null)}><X size={17} aria-hidden /></IconBtn>
            </div>
            <div className="min-h-0 flex-1 overflow-y-auto">
              {panel === 'toc' && <TocPanel nav={nav} current={pos.label} fg={colors.fg} onPick={() => { if (window.innerWidth < 640) setPanel(null) }} />}
              {panel === 'search' && <SearchPanel nav={nav} fg={colors.fg} />}
              {panel === 'marks' && <MarksPanel list={list} nav={nav} fg={colors.fg} focused={focused} isPdf={isPdf}
                onAddPageNote={() => {
                  const note = prompt('Bu sayfaya not')
                  if (note?.trim()) addAnnotation.mutate({ kind: 'note', locator: pos.locator, text: pos.label || null, note: note.trim(), color: null, percent: pos.percent })
                }} />}
              {panel === 'type' && <TypePanel prefs={prefs} setPrefs={setPrefs} isPdf={isPdf} fg={colors.fg} />}
            </div>
          </aside>
        )}
      </div>

      {selection && signedIn && (
        <div role="toolbar" aria-label="Seçili metin" className="flex shrink-0 flex-wrap items-center gap-2 border-t px-3 py-2 text-sm"
          style={{ borderColor: `${colors.fg}22`, background: `${colors.fg}0D` }}>
          <span className="min-w-0 flex-1 truncate italic opacity-80">“{selection.text}”</span>
          {(Object.keys(highlightColors) as HighlightColor[]).map((c) => (
            <button key={c} type="button" onClick={() => highlight(c)} aria-label={`${highlightColors[c].label} vurgula`} title={`${highlightColors[c].label} vurgula`}
              className="size-7 rounded-full border-2 border-white/40" style={{ background: highlightColors[c].solid }} />
          ))}
          <IconBtn label="Not ekle" color={colors.fg} onClick={() => highlight('yellow', true)}><StickyNote size={17} aria-hidden /></IconBtn>
          <IconBtn label="Kopyala" color={colors.fg} onClick={() => { void navigator.clipboard?.writeText(selection.text); selection.clear(); setSelection(null) }}><Copy size={16} aria-hidden /></IconBtn>
          <a href={`https://sozluk.gov.tr/?ara=${encodeURIComponent(selection.text.trim().split(/\s+/).slice(0, 3).join(' '))}`} target="_blank" rel="noreferrer noopener"
            className="text-xs underline" style={{ color: colors.fg }}>Sözlükte bak</a>
          <IconBtn label="Kapat" color={colors.fg} onClick={() => { selection.clear(); setSelection(null) }}><X size={16} aria-hidden /></IconBtn>
        </div>
      )}

      <footer className="flex h-11 shrink-0 items-center gap-3 border-t px-3 text-xs" style={{ borderColor: `${colors.fg}22` }}>
        <IconBtn label="Önceki sayfa" color={colors.fg} onClick={() => nav.current?.prev()}><ChevronLeft size={18} aria-hidden /></IconBtn>
        <div className="h-1 flex-1 overflow-hidden rounded-full" style={{ background: `${colors.fg}22` }}>
          <div className="h-full rounded-full bg-accent" style={{ width: `${Math.round(pos.percent * 100)}%` }} />
        </div>
        <span className="min-w-24 max-w-[50%] truncate text-right tabular-nums opacity-80">{pos.label}</span>
        <IconBtn label="Sonraki sayfa" color={colors.fg} onClick={() => nav.current?.next()}><ChevronRight size={18} aria-hidden /></IconBtn>
      </footer>
    </div>
  )
}

function IconBtn({ label, color, onClick, children, active = false }: {
  label: string; color: string; onClick: () => void; children: React.ReactNode; active?: boolean
}) {
  return (
    <button type="button" aria-label={label} title={label} onClick={onClick} aria-pressed={active || undefined}
      className={`flex size-8 shrink-0 items-center justify-center rounded-lg hover:bg-black/10 ${active ? 'bg-black/15' : ''}`} style={{ color }}>
      {children}
    </button>
  )
}

function isTyping(e: KeyboardEvent) {
  const t = e.target as HTMLElement | null
  return !!t && (t.tagName === 'INPUT' || t.tagName === 'TEXTAREA' || t.tagName === 'SELECT' || t.isContentEditable)
}

// ── Paneller ────────────────────────────────────────────────────────────────

function TocPanel({ nav, current, fg, onPick }: { nav: React.RefObject<ViewHandle | null>; current: string; fg: string; onPick: () => void }) {
  const [items, setItems] = useState<TocItem[] | null>(null)
  useEffect(() => { void nav.current?.toc().then(setItems) }, [nav])
  if (!items) return <p className="p-4 text-sm opacity-70">Yükleniyor…</p>
  if (items.length === 0) return <p className="p-4 text-sm opacity-70">Bu kitapta içindekiler yok.</p>
  const render = (list: TocItem[], depth: number) => (
    <ul className="m-0 list-none p-0">
      {list.map((t, i) => (
        <li key={i}>
          <button type="button" onClick={() => { nav.current?.goTo(t.target); onPick() }}
            className={`block w-full truncate py-2 pr-3 text-left text-sm hover:bg-black/10 ${current.startsWith(t.label) ? 'font-semibold' : ''}`}
            style={{ paddingLeft: 16 + depth * 16, color: fg }}>{t.label}</button>
          {t.children.length > 0 && render(t.children, depth + 1)}
        </li>
      ))}
    </ul>
  )
  return <nav aria-label="İçindekiler">{render(items, 0)}</nav>
}

function SearchPanel({ nav, fg }: { nav: React.RefObject<ViewHandle | null>; fg: string }) {
  const [q, setQ] = useState('')
  const [hits, setHits] = useState<SearchHit[]>([])
  const [progress, setProgress] = useState<number | null>(null)
  const [searched, setSearched] = useState(false)
  const run = useRef(0)
  useEffect(() => () => nav.current?.clearSearch(), [nav])
  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (q.trim().length < 2) return
    const mine = ++run.current
    setSearched(true)
    setHits([])
    setProgress(0)
    await nav.current?.search(q.trim(),
      (h) => { if (run.current === mine) setHits((old) => [...old, ...h].slice(0, 500)) },
      (p) => { if (run.current === mine) setProgress(p) })
    if (run.current === mine) setProgress(null)
  }
  return (
    <div className="flex flex-col">
      <form onSubmit={submit} className="flex gap-2 p-3">
        <input autoFocus type="search" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Kelime ya da cümle" aria-label="Aranacak metin"
          className="h-9 min-w-0 flex-1 rounded-lg border bg-transparent px-3 text-sm outline-none" style={{ borderColor: `${fg}44`, color: fg }} />
        <button type="submit" className="h-9 rounded-lg bg-accent px-3 text-sm font-semibold text-white">Ara</button>
      </form>
      {progress !== null && <p className="m-0 px-4 pb-2 text-xs opacity-70">Aranıyor… %{Math.round(progress * 100)}</p>}
      {progress === null && hits.length === 0 && q && searched && <p className="m-0 px-4 text-sm opacity-70">Bulunamadı.</p>}
      {hits.length > 0 && <p className="m-0 px-4 pb-1 text-xs opacity-70">{hits.length}{hits.length >= 500 ? '+' : ''} sonuç</p>}
      <ul className="m-0 list-none p-0">
        {hits.map((h, i) => (
          <li key={i}>
            <button type="button" onClick={() => nav.current?.goTo(h.locator)} className="block w-full px-4 py-2 text-left text-sm hover:bg-black/10" style={{ color: fg }}>
              {h.section && <span className="block text-xs opacity-60">{h.section}</span>}
              <span className="opacity-75">{h.pre}</span><mark className="rounded bg-[#FACC15] px-0.5 text-black">{h.match}</mark><span className="opacity-75">{h.post}</span>
            </button>
          </li>
        ))}
      </ul>
    </div>
  )
}

function MarksPanel({ list, nav, fg, focused, isPdf, onAddPageNote }: {
  list: Annotation[]; nav: React.RefObject<ViewHandle | null>; fg: string; focused: number | null; isPdf: boolean; onAddPageNote: () => void
}) {
  const del = useDeleteAnnotation()
  const update = useUpdateAnnotation()
  const sorted = [...list].sort((a, b) => a.percent - b.percent)
  const focusRef = useRef<HTMLLIElement>(null)
  useEffect(() => { focusRef.current?.scrollIntoView({ block: 'center' }) }, [focused])
  return (
    <div className="flex flex-col">
      <p className="m-0 p-3 text-xs opacity-70">
        {isPdf ? 'PDF\'te yer imi ve sayfa notu tutulur.' : 'Metni seçip renge dokunarak vurgula; vurguya dokununca burada açılır.'}
        {' '}<Link to="/notlarim" className="underline" style={{ color: fg }}>Bütün notlarım</Link>
      </p>
      {isPdf && <button type="button" onClick={onAddPageNote} className="mx-3 mb-2 h-9 rounded-lg border text-sm" style={{ borderColor: `${fg}44`, color: fg }}>Bu sayfaya not ekle</button>}
      {sorted.length === 0 && <p className="m-0 px-4 text-sm opacity-70">Henüz yer imi ya da not yok.</p>}
      <ul className="m-0 list-none p-0">
        {sorted.map((a) => (
          <li key={a.id} ref={a.id === focused ? focusRef : undefined}
            className={`flex flex-col gap-1 border-b px-4 py-3 ${a.id === focused ? 'bg-black/10' : ''}`} style={{ borderColor: `${fg}18` }}>
            <button type="button" onClick={() => nav.current?.goTo(a.locator)} className="flex items-start gap-2 text-left text-sm" style={{ color: fg }}>
              {a.kind === 'bookmark'
                ? <Bookmark size={15} aria-label="Yer imi" className="mt-0.5 shrink-0" />
                : <span aria-hidden className="mt-1 size-3 shrink-0 rounded-full" style={{ background: highlightColors[a.color ?? 'yellow'].solid }} />}
              <span className={a.kind === 'bookmark' ? '' : 'font-serif italic'}>{a.text ?? `%${Math.round(a.percent * 100)}`}</span>
            </button>
            {a.note && <p className="m-0 whitespace-pre-line pl-5 text-[13px] opacity-85">{a.note}</p>}
            <div className="flex items-center gap-2 pl-5 text-xs opacity-70">
              <span>%{Math.round(a.percent * 100)}</span>
              {a.kind !== 'bookmark' && (Object.keys(highlightColors) as HighlightColor[]).map((c) => (
                <button key={c} type="button" aria-label={highlightColors[c].label} onClick={() => update.mutate({ id: a.id, note: a.note, color: c })}
                  className={`size-3.5 rounded-full ${a.color === c ? 'ring-2 ring-offset-1' : ''}`} style={{ background: highlightColors[c].solid }} />
              ))}
              {a.kind !== 'bookmark' && (
                <button type="button" className="underline" onClick={() => {
                  const note = prompt('Not', a.note ?? '')
                  if (note !== null) update.mutate({ id: a.id, note: note.trim() || null, color: a.color })
                }}>{a.note ? 'Notu düzenle' : 'Not ekle'}</button>
              )}
              <button type="button" aria-label="Sil" className="ml-auto" onClick={() => del.mutate(a.id)}><Trash2 size={14} aria-hidden /></button>
            </div>
          </li>
        ))}
      </ul>
    </div>
  )
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex flex-col gap-2 px-4 py-3"><span className="text-xs font-semibold uppercase tracking-wide opacity-60">{label}</span><div className="flex flex-wrap items-center gap-2">{children}</div></div>
  )
}

function Stepper({ value, onMinus, onPlus, text, fg }: { value: string; onMinus: () => void; onPlus: () => void; text: string; fg: string }) {
  return (
    <span className="flex items-center gap-1">
      <IconBtn label={`${text} azalt`} color={fg} onClick={onMinus}><Minus size={15} aria-hidden /></IconBtn>
      <span className="w-14 text-center text-sm tabular-nums">{value}</span>
      <IconBtn label={`${text} artır`} color={fg} onClick={onPlus}><Plus size={15} aria-hidden /></IconBtn>
    </span>
  )
}

function TypePanel({ prefs, setPrefs, isPdf, fg }: { prefs: Prefs; setPrefs: (p: Partial<Prefs>) => void; isPdf: boolean; fg: string }) {
  const chip = (active: boolean) => `h-8 rounded-lg border px-3 text-[13px] ${active ? 'border-accent bg-accent text-white' : ''}`
  const border = { borderColor: `${fg}44` }
  return (
    <div className="flex flex-col">
      <Row label="Tema">
        {(Object.keys(palette) as ReaderTheme[]).map((t) => (
          <button key={t} type="button" aria-pressed={prefs.theme === t} onClick={() => setPrefs({ theme: t })}
            className="flex h-8 items-center gap-2 rounded-lg border px-3 text-[13px]" style={{ ...border, borderColor: prefs.theme === t ? '#3D6AE0' : `${fg}44` }}>
            <span className="size-4 rounded-full border" style={{ background: palette[t].bg, borderColor: `${fg}44` }} />{palette[t].label}
          </button>
        ))}
      </Row>
      {isPdf ? (
        <Row label="Yakınlaştırma">
          <Stepper fg={fg} text="Yakınlaştırma" value={`%${Math.round(prefs.zoom * 100)}`}
            onMinus={() => setPrefs({ zoom: Math.max(0.5, +(prefs.zoom - 0.1).toFixed(1)) })}
            onPlus={() => setPrefs({ zoom: Math.min(3, +(prefs.zoom + 0.1).toFixed(1)) })} />
        </Row>
      ) : (
        <>
          <Row label="Yazı boyutu">
            <Stepper fg={fg} text="Yazı boyutu" value={`%${prefs.fontScale}`}
              onMinus={() => setPrefs({ fontScale: Math.max(70, prefs.fontScale - 10) })}
              onPlus={() => setPrefs({ fontScale: Math.min(220, prefs.fontScale + 10) })} />
          </Row>
          <Row label="Yazı tipi">
            {(Object.keys(fonts) as FontChoice[]).map((f) => (
              <button key={f} type="button" aria-pressed={prefs.font === f} onClick={() => setPrefs({ font: f })} className={chip(prefs.font === f)}
                style={{ ...border, fontFamily: fonts[f].css ?? undefined }}>{fonts[f].label}</button>
            ))}
          </Row>
          <Row label="Satır aralığı">
            <Stepper fg={fg} text="Satır aralığı" value={prefs.lineHeight.toFixed(2)}
              onMinus={() => setPrefs({ lineHeight: Math.max(1.1, +(prefs.lineHeight - 0.1).toFixed(2)) })}
              onPlus={() => setPrefs({ lineHeight: Math.min(2.4, +(prefs.lineHeight + 0.1).toFixed(2)) })} />
          </Row>
          <Row label="Kenar boşluğu">
            <Stepper fg={fg} text="Kenar boşluğu" value={`%${prefs.gap}`}
              onMinus={() => setPrefs({ gap: Math.max(0, prefs.gap - 2) })}
              onPlus={() => setPrefs({ gap: Math.min(20, prefs.gap + 2) })} />
          </Row>
          <Row label="Düzen">
            <button type="button" aria-pressed={prefs.flow === 'paginated'} onClick={() => setPrefs({ flow: 'paginated' })} className={chip(prefs.flow === 'paginated')} style={border}>Sayfa sayfa</button>
            <button type="button" aria-pressed={prefs.flow === 'scrolled'} onClick={() => setPrefs({ flow: 'scrolled' })} className={chip(prefs.flow === 'scrolled')} style={border}>Kaydırarak</button>
            {prefs.flow === 'paginated' && (
              <button type="button" aria-pressed={prefs.columns === 2} onClick={() => setPrefs({ columns: prefs.columns === 2 ? 1 : 2 })} className={chip(prefs.columns === 2)} style={border}>
                Geniş ekranda iki sütun
              </button>
            )}
          </Row>
          <Row label="Hizalama">
            <button type="button" aria-pressed={prefs.justify} onClick={() => setPrefs({ justify: true })} className={chip(prefs.justify)} style={border}>İki yana yasla</button>
            <button type="button" aria-pressed={!prefs.justify} onClick={() => setPrefs({ justify: false })} className={chip(!prefs.justify)} style={border}>Sola yasla</button>
          </Row>
        </>
      )}
      <p className="m-0 px-4 py-3 text-xs opacity-60">Kısayollar: ← → sayfa · t içindekiler · b yer imi · Ctrl+F ara · Esc kapat</p>
    </div>
  )
}

// ── PDF: PDF.js ile sayfa sayfa; dosya Range istekleriyle parça parça iner ──

type PdfDoc = import('pdfjs-dist').PDFDocumentProxy

interface PdfOutlineNode { title: string; dest: string | unknown[] | null; items: PdfOutlineNode[] }

function PdfView({ fileId, start, prefs, onMove, navRef }: ViewProps) {
  const box = useRef<HTMLDivElement>(null)
  const canvas = useRef<HTMLCanvasElement>(null)
  const [doc, setDoc] = useState<PdfDoc | null>(null)
  const [page, setPage] = useState(() => Math.max(1, Number.parseInt(start ?? '1', 10) || 1))
  const [size, setSize] = useState({ w: 0, h: 0 })
  const [error, setError] = useState<string | null>(null)
  const stopSearch = useRef(false)

  useEffect(() => {
    let cancelled = false
    let task: { destroy: () => Promise<void> } | null = null
    void (async () => {
      try {
        const pdfjs = await import('pdfjs-dist')
        pdfjs.GlobalWorkerOptions.workerSrc = new URL('pdfjs-dist/build/pdf.worker.min.mjs', import.meta.url).toString()
        const localBlob = await getOfflineBookBlob(fileId)
        const loading = localBlob
          ? pdfjs.getDocument({ data: new Uint8Array(await localBlob.arrayBuffer()) })
          : pdfjs.getDocument({ url: `/api/v1/files/${fileId}/content`, withCredentials: true, disableAutoFetch: true })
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
    const pageOf = async (dest: PdfOutlineNode['dest']): Promise<number | null> => {
      if (!doc || !dest) return null
      const explicit = typeof dest === 'string' ? await doc.getDestination(dest) : dest
      const ref = explicit?.[0]
      if (ref == null) return null
      if (typeof ref === 'number') return ref + 1
      try { return (await doc.getPageIndex(ref as Parameters<PdfDoc['getPageIndex']>[0])) + 1 } catch { return null }
    }
    navRef.current = {
      prev: () => setPage((p) => Math.max(1, p - 1)),
      next: () => setPage((p) => Math.min(total || p, p + 1)),
      goTo: (locator) => go(Number.parseInt(locator, 10) || 1),
      toc: async () => {
        if (!doc) return []
        const outline = (await doc.getOutline()) as PdfOutlineNode[] | null
        const walk = async (items: PdfOutlineNode[]): Promise<TocItem[]> => Promise.all(items.map(async (o) => ({
          label: o.title, target: String((await pageOf(o.dest)) ?? 1), children: await walk(o.items ?? []),
        })))
        return outline ? walk(outline) : []
      },
      search: async (query, onHit, onProgress) => {
        if (!doc) return
        stopSearch.current = false
        const needle = query.toLocaleLowerCase('tr-TR')
        let found = 0
        for (let n = 1; n <= doc.numPages && !stopSearch.current && found < 500; n++) {
          const content = await (await doc.getPage(n)).getTextContent()
          const text = content.items.map((i) => ('str' in i ? i.str : '')).join(' ').replace(/\s+/g, ' ')
          const lower = text.toLocaleLowerCase('tr-TR')
          const hits: SearchHit[] = []
          for (let at = lower.indexOf(needle); at >= 0 && hits.length < 20; at = lower.indexOf(needle, at + needle.length)) {
            hits.push({ locator: String(n), section: `Sayfa ${n}`, pre: `…${text.slice(Math.max(0, at - 40), at)}`, match: text.slice(at, at + needle.length), post: `${text.slice(at + needle.length, at + needle.length + 40)}…` })
          }
          found += hits.length
          if (hits.length) onHit(hits)
          onProgress(n / doc.numPages)
        }
      },
      clearSearch: () => { stopSearch.current = true },
      setHighlights: () => undefined,
    }
  }, [navRef, total, doc, go])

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

  // Sayfanın kenarlarına dokunmak/tıklamak sayfa çevirir (telefon).
  const onTap = (e: React.MouseEvent<HTMLDivElement>) => {
    const r = e.currentTarget.getBoundingClientRect()
    const x = (e.clientX - r.left) / r.width
    if (x < 0.25) navRef.current?.prev()
    else if (x > 0.75) navRef.current?.next()
  }

  return (
    <div ref={box} className="absolute inset-0 overflow-auto" onClick={onTap}>
      {error && <p role="alert" className="p-8">{error}</p>}
      {!doc && !error && <p className="p-8 opacity-70">Yükleniyor…</p>}
      <div className="flex min-h-full justify-center p-4">
        <canvas ref={canvas} aria-label={`Sayfa ${page}`} className="h-fit bg-white shadow-lg" style={{ filter: pdfFilter[prefs.theme] }} />
      </div>
    </div>
  )
}

// ── EPUB: foliate-js ────────────────────────────────────────────────────────

interface FoliateTocItem { label?: string; href?: string; subitems?: FoliateTocItem[] | null }

interface FoliateView extends HTMLElement {
  open(book: Blob | string): Promise<void>
  init(opts: { lastLocation?: string | null; showTextStart?: boolean }): Promise<void>
  goLeft(): Promise<void>
  goRight(): Promise<void>
  goTo(target: string): Promise<unknown>
  goToFraction(frac: number): Promise<unknown>
  getCFI(index: number, range: Range): string
  addAnnotation(a: { value: string; color?: string }): Promise<unknown>
  deleteAnnotation(a: { value: string }): Promise<unknown>
  search(opts: { query: string }): AsyncGenerator<'done' | { progress: number } | { label: string; subitems: { cfi: string; excerpt: { pre: string; match: string; post: string } }[] }>
  clearSearch(): void
  close(): void
  book: { toc?: FoliateTocItem[] }
  renderer: HTMLElement & { setStyles?: (css: string) => void }
}

interface RelocateDetail {
  fraction: number
  cfi: string
  tocItem?: { label?: string }
}

function epubCss(prefs: Prefs) {
  const c = palette[prefs.theme]
  const font = fonts[prefs.font].css
  return `
    html { color-scheme: ${prefs.theme === 'dark' ? 'dark' : 'light'}; }
    html, body { background: transparent !important; color: ${c.fg} !important; }
    body { font-size: ${prefs.fontScale}% !important; }
    ${font ? `body, body * { font-family: ${font} !important; }` : ''}
    body * { color: inherit !important; background-color: transparent !important; }
    a:link, a:visited { color: ${prefs.theme === 'dark' ? '#9DB8FF' : '#1E43A8'} !important; }
    p, li, blockquote, dd { line-height: ${prefs.lineHeight} !important; text-align: ${prefs.justify ? 'justify' : 'start'} !important; hyphens: auto; widows: 2; orphans: 2; }
    img, svg { max-width: 100%; height: auto; }
    pre { white-space: pre-wrap !important; }
    ::selection { background: rgba(61, 106, 224, .35); }
  `
}

function applyLayout(el: FoliateView, prefs: Prefs) {
  el.renderer.setAttribute('flow', prefs.flow)
  el.renderer.setAttribute('gap', `${prefs.gap}%`)
  el.renderer.setAttribute('max-column-count', String(prefs.columns))
  el.renderer.setStyles?.(epubCss(prefs))
}

const fileNames: Record<string, { name: string; type: string }> = {
  epub: { name: 'kitap.epub', type: 'application/epub+zip' },
  cbz: { name: 'kitap.cbz', type: 'application/vnd.comicbook+zip' },
  fb2: { name: 'kitap.fb2', type: 'application/x-fictionbook+xml' },
  fbz: { name: 'kitap.fb2.zip', type: 'application/x-zip-compressed-fb2' },
  mobi: { name: 'kitap.azw3', type: 'application/x-mobipocket-ebook' },
}

function EpubView({ fileId, format, start, prefs, onMove, navRef, onSelect, onShowAnnotation }: ViewProps & { format: string }) {
  const host = useRef<HTMLDivElement>(null)
  const view = useRef<FoliateView | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [ready, setReady] = useState(false)
  const prefsRef = useRef(prefs)
  prefsRef.current = prefs
  const highlights = useRef<Annotation[]>([])
  const drawn = useRef<Set<string>>(new Set())
  const callbacks = useRef({ onSelect, onShowAnnotation })
  callbacks.current = { onSelect, onShowAnnotation }

  useEffect(() => {
    let cancelled = false
    let el: FoliateView | null = null
    const onKey = (e: KeyboardEvent) => {
      if (isTyping(e)) return
      if (['ArrowRight', 'PageDown'].includes(e.key)) { e.preventDefault(); void el?.goRight() }
      else if (['ArrowLeft', 'PageUp'].includes(e.key)) { e.preventDefault(); void el?.goLeft() }
    }
    const drawAll = () => {
      for (const a of highlights.current) void el?.addAnnotation({ value: a.locator, color: a.color ?? 'yellow' })
    }
    void (async () => {
      try {
        await import('foliate-js/view.js')
        const { Overlayer } = await import('foliate-js/overlayer.js')
        let blob = await getOfflineBookBlob(fileId)
        if (!blob) {
          const res = await fetch(`/api/v1/files/${fileId}/content`, { credentials: 'same-origin' })
          if (!res.ok) throw new Error(String(res.status))
          blob = await res.blob()
        }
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
          const { doc, index } = (e as CustomEvent<{ doc: Document; index: number }>).detail
          doc.addEventListener('keydown', onKey)
          // Metin seçilince alttaki araç çubuğu açılır.
          const check = () => {
            const sel = doc.getSelection()
            if (!sel || sel.isCollapsed || sel.rangeCount === 0) return
            const text = sel.toString().trim()
            if (text.length < 2) return
            const range = sel.getRangeAt(0)
            try {
              callbacks.current.onSelect({ locator: el!.getCFI(index, range), text, clear: () => sel.removeAllRanges() })
            } catch { /* CFI üretilemedi */ }
          }
          doc.addEventListener('pointerup', () => window.setTimeout(check, 10))
          doc.addEventListener('keyup', (ev) => { if (ev.shiftKey) check() })
        })
        el.addEventListener('create-overlay', drawAll)
        el.addEventListener('draw-annotation', (e) => {
          const { draw, annotation } = (e as CustomEvent<{ draw: (f: unknown, o: unknown) => void; annotation: { color?: HighlightColor } }>).detail
          draw(Overlayer.highlight, { color: highlightColors[annotation.color ?? 'yellow'].solid })
        })
        el.addEventListener('show-annotation', (e) => callbacks.current.onShowAnnotation((e as CustomEvent<{ value: string }>).detail.value))
        // foliate biçimi dosya adı/türünden anlar; sunucunun bildirdiği biçimi ona göre adlandır.
        const kind = fileNames[format] ?? fileNames.epub
        await el.open(new File([blob], kind.name, { type: kind.type }))
        el.renderer.setAttribute('max-inline-size', '760px')
        el.renderer.setAttribute('margin', '40px')
        applyLayout(el, prefsRef.current)
        // KOReader'dan gelen konum yüzde olarak saklanır ("fraction:0.42").
        if (start?.startsWith('fraction:')) {
          await el.init({ showTextStart: false })
          await el.goToFraction(Number(start.slice(9)) || 0)
        } else await el.init({ lastLocation: start, showTextStart: !start })
        if (!cancelled) setReady(true)
      } catch {
        if (!cancelled) setError('EPUB açılamadı.')
      }
    })()
    document.addEventListener('keydown', onKey)
    navRef.current = {
      prev: () => void view.current?.goLeft(),
      next: () => void view.current?.goRight(),
      goTo: (target) => void view.current?.goTo(target),
      toc: async () => {
        const map = (items?: FoliateTocItem[] | null): TocItem[] => (items ?? []).map((t) => ({ label: (t.label ?? '').trim(), target: t.href ?? '', children: map(t.subitems) }))
        return map(view.current?.book.toc)
      },
      search: async (query, onHit, onProgress) => {
        const v = view.current
        if (!v) return
        for await (const r of v.search({ query })) {
          if (r === 'done') break
          if ('progress' in r) onProgress(r.progress)
          else if ('subitems' in r) onHit(r.subitems.map((s) => ({ locator: s.cfi, section: r.label, ...s.excerpt })))
        }
      },
      clearSearch: () => view.current?.clearSearch(),
      setHighlights: (list) => {
        highlights.current = list
        const v = view.current
        if (!v) return
        const now = new Set(list.map((a) => a.locator))
        for (const old of drawn.current) if (!now.has(old)) void v.deleteAnnotation({ value: old })
        drawn.current = now
        for (const a of list) void v.addAnnotation({ value: a.locator, color: a.color ?? 'yellow' })
      },
    }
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
    if (ready && view.current) applyLayout(view.current, prefs)
  }, [prefs, ready])

  // Kitap hazır olunca, daha önce gelmiş vurguları çiz.
  useEffect(() => {
    if (ready) navRef.current?.setHighlights(highlights.current)
  }, [ready, navRef])

  return (
    <div className="absolute inset-0">
      {error && <p role="alert" className="p-8">{error}</p>}
      {!ready && !error && <p className="absolute p-8 opacity-70">Yükleniyor…</p>}
      <div ref={host} className="h-full" />
    </div>
  )
}
