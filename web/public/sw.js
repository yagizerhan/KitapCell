// KitapCell service worker: uygulama kabuğunu önbellekte tutar; sunucuya ulaşılamasa da arayüz açılır.
// - /assets/* (adı içerik özetli, değişmez): önce önbellek
// - sayfa gezinmesi: önce ağ, olmazsa önbellekteki index.html
// - /api/v1/files/*/content: önce ağ, ağ yoksa kullanıcının çevrimdışı kaydettiği kitaplar (BOOKS_CACHE)
// - diğer /api istekleri: hiç önbelleğe alınmaz (kişisel veri cihazda birikmesin)
// Yeni index.html gelince, artık kullanılmayan eski paket dosyaları önbellekten silinir.
const CACHE = 'kitapcell-shell-v1'
const BOOKS_CACHE = 'kitapcell-books-v1'

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(CACHE).then((c) => c.addAll(['/', '/manifest.webmanifest', '/favicon.svg'])).then(() => self.skipWaiting()))
})

self.addEventListener('activate', (event) => {
  event.waitUntil((async () => {
    for (const key of await caches.keys()) {
      if (key !== CACHE && key !== BOOKS_CACHE) await caches.delete(key)
    }
    await self.clients.claim()
  })())
})

async function prune(html) {
  const used = new Set([...html.matchAll(/\/assets\/[^"'\s)]+/g)].map((m) => m[0]))
  const cache = await caches.open(CACHE)
  for (const req of await cache.keys()) {
    const path = new URL(req.url).pathname
    // Tembel yüklenen sayfa parçaları index.html'de geçmez; sadece aynı adlı (özeti farklı) eski sürümler silinir.
    if (!path.startsWith('/assets/') || used.has(path)) continue
    const base = path.replace(/-[A-Za-z0-9_-]{8}\.(js|css)$/, '')
    if ([...used].some((u) => u.replace(/-[A-Za-z0-9_-]{8}\.(js|css)$/, '') === base)) await cache.delete(req)
  }
}

self.addEventListener('fetch', (event) => {
  const req = event.request
  if (req.method !== 'GET') return
  const url = new URL(req.url)
  if (url.origin !== self.location.origin) return

  if (url.pathname.startsWith('/assets/')) {
    event.respondWith((async () => {
      const cache = await caches.open(CACHE)
      const hit = await cache.match(req)
      if (hit) return hit
      const res = await fetch(req)
      if (res.ok) await cache.put(req, res.clone())
      return res
    })())
    return
  }

  if (url.pathname.startsWith('/api/v1/files/') && url.pathname.endsWith('/content')) {
    event.respondWith((async () => {
      try {
        return await fetch(req)
      } catch {
        const cache = await caches.open(BOOKS_CACHE)
        return (await cache.match(req)) ?? Response.error()
      }
    })())
    return
  }

  if (req.mode === 'navigate') {
    event.respondWith((async () => {
      const cache = await caches.open(CACHE)
      try {
        const res = await fetch(req)
        if (res.ok && (res.headers.get('content-type') ?? '').includes('text/html')) {
          const copy = res.clone()
          const html = await copy.text()
          await cache.put('/', new Response(html, { headers: { 'Content-Type': 'text/html; charset=utf-8' } }))
          event.waitUntil(prune(html))
        }
        return res
      } catch {
        return (await cache.match('/')) ?? Response.error()
      }
    })())
  }
})
