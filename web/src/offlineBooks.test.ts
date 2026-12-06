import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  clearOfflineBooks,
  getOfflineBookBlob,
  getOfflineFileInfo,
  getOfflineProgress,
  isBookOffline,
  isOfflineSupported,
  listOfflineBooks,
  removeBookOffline,
  saveBookOffline,
  saveOfflineProgress,
} from './lib/offlineBooks'

function createStorage() {
  const store = new Map<string, string>()
  return {
    get length() { return store.size },
    key: (i: number) => [...store.keys()][i] ?? null,
    getItem: (k: string) => store.get(k) ?? null,
    setItem: (k: string, v: string) => { store.set(k, v) },
    removeItem: (k: string) => { store.delete(k) },
    clear: () => { store.clear() },
  }
}

function createCaches() {
  const buckets = new Map<string, Map<string, Response>>()
  return {
    open: async (name: string) => {
      let map = buckets.get(name)
      if (!map) buckets.set(name, map = new Map())
      return {
        put: async (url: string, res: Response) => { map!.set(url, res) },
        match: async (url: string) => map!.get(url),
        delete: async (url: string) => map!.delete(url),
      }
    },
    delete: async (name: string) => buckets.delete(name),
  }
}

describe('offlineBooks', () => {
  beforeEach(() => {
    const caches = createCaches()
    vi.stubGlobal('localStorage', createStorage())
    vi.stubGlobal('window', { isSecureContext: true, caches })
    vi.stubGlobal('caches', caches)
    vi.stubGlobal('fetch', vi.fn(async () => new Response('epub-content', { status: 200 })))
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('kitabı önbelleğe kaydeder, listeler, okur ve kaldırır', async () => {
    expect(isOfflineSupported()).toBe(true)
    await saveBookOffline({
      fileId: 42,
      workId: 7,
      title: 'Kürk Mantolu Madonna',
      authors: ['Sabahattin Ali'],
      format: 'epub',
      sizeBytes: 1234,
      coverEditionId: 9,
    })

    expect(isBookOffline(42)).toBe(true)
    expect(listOfflineBooks()).toHaveLength(1)
    expect(getOfflineFileInfo(42)).toMatchObject({ id: 42, workId: 7, title: 'Kürk Mantolu Madonna', format: 'epub' })

    const blob = await getOfflineBookBlob(42)
    expect(blob).not.toBeNull()
    expect(await blob!.text()).toBe('epub-content')

    saveOfflineProgress(42, 'epubcfi(/6/2)', 0.45, true)
    expect(getOfflineProgress(42)).toMatchObject({ locator: 'epubcfi(/6/2)', percent: 0.45, dirty: true })

    await removeBookOffline(42)
    expect(isBookOffline(42)).toBe(false)
    expect(getOfflineProgress(42)).toBeNull()
    expect(await getOfflineBookBlob(42)).toBeNull()
  })

  it('clearOfflineBooks tüm kayıtları ve ilerlemeleri siler', async () => {
    await saveBookOffline({
      fileId: 1, workId: 1, title: 'A', authors: [], format: 'pdf', sizeBytes: 10, coverEditionId: null,
    })
    saveOfflineProgress(1, '3', 0.3, true)
    await clearOfflineBooks()
    expect(listOfflineBooks()).toEqual([])
    expect(getOfflineProgress(1)).toBeNull()
  })
})
