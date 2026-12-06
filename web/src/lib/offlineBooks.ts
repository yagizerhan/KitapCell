import { csrfHeader } from '../api/client'
import type { FileFormat, FileInfo } from '../api/types'

export const BOOKS_CACHE = 'kitapcell-books-v1'
const META_KEY = 'kitapcell.offline.books'
const PROGRESS_PREFIX = 'kitapcell.offline.progress.'

export interface OfflineBookMeta {
  fileId: number
  workId: number
  title: string
  authors: string[]
  format: FileFormat
  sizeBytes: number
  coverEditionId: number | null
  savedAt: string
}

export interface OfflineProgress {
  locator: string
  percent: number
  updatedAt: string
  dirty: boolean
}

export function isOfflineSupported(): boolean {
  return typeof window !== 'undefined' && 'caches' in window && window.isSecureContext
}

export function listOfflineBooks(): OfflineBookMeta[] {
  try {
    const raw = localStorage.getItem(META_KEY)
    if (!raw) return []
    const parsed = JSON.parse(raw) as unknown
    return Array.isArray(parsed) ? (parsed as OfflineBookMeta[]) : []
  } catch {
    return []
  }
}

function writeList(list: OfflineBookMeta[]) {
  try {
    localStorage.setItem(META_KEY, JSON.stringify(list))
  } catch {
    // depolama dolu / gizli pencere
  }
}

export function isBookOffline(fileId: number): boolean {
  return listOfflineBooks().some((b) => b.fileId === fileId)
}

export function getOfflineFileInfo(fileId: number): FileInfo | null {
  const m = listOfflineBooks().find((b) => b.fileId === fileId)
  if (!m) return null
  return { id: m.fileId, format: m.format, sizeBytes: m.sizeBytes, workId: m.workId, title: m.title, authors: m.authors }
}

export async function saveBookOffline(meta: Omit<OfflineBookMeta, 'savedAt'>): Promise<void> {
  if (!isOfflineSupported())
    throw new Error('Çevrimdışı kaydetme yalnızca güvenli bağlantıda (HTTPS / localhost) desteklenir.')
  const url = `/api/v1/files/${meta.fileId}/content`
  const res = await fetch(url, { credentials: 'same-origin' })
  if (!res.ok) throw new Error('E-kitap dosyası indirilemedi.')
  const cache = await caches.open(BOOKS_CACHE)
  await cache.put(url, res.clone())
  const next = listOfflineBooks().filter((b) => b.fileId !== meta.fileId)
  next.unshift({ ...meta, savedAt: new Date().toISOString() })
  writeList(next)
}

export async function removeBookOffline(fileId: number): Promise<void> {
  if (typeof window !== 'undefined' && 'caches' in window) {
    try {
      const cache = await caches.open(BOOKS_CACHE)
      await cache.delete(`/api/v1/files/${fileId}/content`)
    } catch {
      // önbellek erişilemedi
    }
  }
  writeList(listOfflineBooks().filter((b) => b.fileId !== fileId))
  try { localStorage.removeItem(`${PROGRESS_PREFIX}${fileId}`) } catch { /* yoksay */ }
}

export async function clearOfflineBooks(): Promise<void> {
  if (typeof window !== 'undefined' && 'caches' in window) {
    try { await caches.delete(BOOKS_CACHE) } catch { /* yoksay */ }
  }
  try {
    localStorage.removeItem(META_KEY)
    const keys: string[] = []
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i)
      if (k?.startsWith(PROGRESS_PREFIX)) keys.push(k)
    }
    for (const k of keys) localStorage.removeItem(k)
  } catch {
    // yoksay
  }
}

export async function getOfflineBookBlob(fileId: number): Promise<Blob | null> {
  if (typeof window === 'undefined' || !('caches' in window)) return null
  try {
    const cache = await caches.open(BOOKS_CACHE)
    const hit = await cache.match(`/api/v1/files/${fileId}/content`)
    return hit ? await hit.blob() : null
  } catch {
    return null
  }
}

export function saveOfflineProgress(fileId: number, locator: string, percent: number, dirty = false): void {
  try {
    const value: OfflineProgress = {
      locator,
      percent: Math.min(1, Math.max(0, percent)),
      updatedAt: new Date().toISOString(),
      dirty,
    }
    localStorage.setItem(`${PROGRESS_PREFIX}${fileId}`, JSON.stringify(value))
  } catch {
    // yoksay
  }
}

export function getOfflineProgress(fileId: number): OfflineProgress | null {
  try {
    const raw = localStorage.getItem(`${PROGRESS_PREFIX}${fileId}`)
    return raw ? (JSON.parse(raw) as OfflineProgress) : null
  } catch {
    return null
  }
}

export async function flushOfflineProgress(fileId: number, deviceLabel: string): Promise<boolean> {
  const p = getOfflineProgress(fileId)
  if (!p || !p.dirty) return true
  try {
    const res = await fetch(`/api/v1/files/${fileId}/progress`, {
      method: 'PUT',
      credentials: 'same-origin',
      headers: { ...csrfHeader, 'Content-Type': 'application/json' },
      body: JSON.stringify({ locator: p.locator, percent: p.percent, deviceLabel }),
    })
    if (!res.ok) return false
    saveOfflineProgress(fileId, p.locator, p.percent, false)
    return true
  } catch {
    return false
  }
}
