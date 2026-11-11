import type { ImportRow, ReadingStatus } from '../api/types'
import { parseCsv } from './csv'

export type ImportSource = 'goodreads' | 'storygraph' | 'unknown'

const fold = (s: string) => s.toLocaleLowerCase('tr').replace(/ı/g, 'i').replace(/ş/g, 's').replace(/ğ/g, 'g')
  .replace(/ü/g, 'u').replace(/ö/g, 'o').replace(/ç/g, 'c').replace(/[^a-z0-9/ ]+/g, ' ').replace(/\s+/g, ' ').trim()

/** "2024/03/01", "2024-03-01" → ISO (yerel öğlen; saat dilimi günü kaydırmasın). */
export function parseDate(v: string | undefined): string | null {
  const m = v?.trim().match(/^(\d{4})[/-](\d{1,2})(?:[/-](\d{1,2}))?/)
  if (!m) return null
  const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3] ?? 1), 12)
  return Number.isNaN(d.getTime()) ? null : d.toISOString()
}

/** Goodreads ISBN'i ="0451524934" biçiminde yazar; sadece rakam ve X kalsın. */
const cleanIsbn = (v: string | undefined) => {
  const s = (v ?? '').replace(/[^0-9Xx]/g, '').toUpperCase()
  return s.length === 10 || s.length === 13 ? s : null
}

const statusOf = (v: string | undefined): ReadingStatus => {
  switch (fold(v ?? '')) {
    case 'read': case 'okudum': case 'okundu': return 'read'
    case 'currently reading': case 'okuyorum': return 'reading'
    case 'did not finish': case 'dnf': case 'abandoned': case 'biraktim': return 'abandoned'
    default: return 'wantToRead'
  }
}

const half = (n: number) => Math.round(Math.min(5, Math.max(0.5, n)) * 2) / 2

const exclusive = new Set(['read', 'currently-reading', 'to-read', 'did-not-finish'])

/**
 * Goodreads ("Export Library") ya da StoryGraph CSV'sini KitapCell satırlarına çevirir.
 * KitapCell'in kendi dışa aktarımı da Goodreads biçimindedir, aynı yoldan geri alınır.
 */
export function toImportRows(text: string): { source: ImportSource; rows: ImportRow[] } {
  const table = parseCsv(text)
  if (table.length < 2) return { source: 'unknown', rows: [] }
  const header = table[0]!.map(fold)
  // Adlar öncelik sırasıyla denenir (ör. özgün yayın yılı, baskı yılından önce).
  const col = (...names: string[]) => names.map((n) => header.indexOf(n)).find((i) => i >= 0) ?? -1
  const source: ImportSource = col('exclusive shelf') >= 0 ? 'goodreads' : col('read status') >= 0 ? 'storygraph' : 'unknown'

  const c = {
    title: col('title', 'baslik', 'kitap', 'kitap adi'),
    author: col('author', 'authors', 'yazar'),
    additional: col('additional authors'),
    isbn13: col('isbn13'),
    isbn: col('isbn', 'isbn/uid'),
    rating: col('my rating', 'star rating', 'puan'),
    publisher: col('publisher', 'yayinevi'),
    pages: col('number of pages', 'sayfa'),
    year: col('original publication year', 'year published'),
    dateRead: col('date read', 'last date read'),
    datesRead: col('dates read'),
    dateAdded: col('date added'),
    shelves: col('bookshelves', 'tags'),
    exclusive: col('exclusive shelf', 'read status', 'durum'),
    review: col('my review', 'review', 'yorum'),
    readCount: col('read count'),
  }
  if (c.title < 0) return { source, rows: [] }
  const get = (r: string[], i: number) => (i >= 0 ? r[i]?.trim() ?? '' : '')

  const rows = table.slice(1).map((r): ImportRow | null => {
    const title = get(r, c.title)
    if (!title) return null
    const authors = [get(r, c.author), ...get(r, c.additional).split(',')]
      .flatMap((a) => (source === 'storygraph' ? a.split(',') : [a])).map((a) => a.trim()).filter(Boolean)
    const status = statusOf(get(r, c.exclusive).replace(/-/g, ' '))
    const ratingRaw = Number(get(r, c.rating).replace(',', '.'))
    // StoryGraph "2023/01/02-2023/02/03, 2024/05/01-2024/05/20": en son okuma
    const lastRange = get(r, c.datesRead).split(',').map((s) => s.trim()).filter(Boolean).at(-1)
    const [rangeStart, rangeEnd] = lastRange?.split('-').map((s) => s.trim()) ?? []
    const finishedAt = parseDate(get(r, c.dateRead)) ?? parseDate(rangeEnd)
    const lists = get(r, c.shelves).split(',').map((s) => s.trim()).filter((s) => s && !exclusive.has(s))
    const pages = Number.parseInt(get(r, c.pages), 10)
    const year = Number.parseInt(get(r, c.year), 10)
    const readCount = Number.parseInt(get(r, c.readCount), 10)
    return {
      title,
      authors: [...new Set(authors)],
      isbn: cleanIsbn(get(r, c.isbn13)) ?? cleanIsbn(get(r, c.isbn)),
      status,
      rating: Number.isFinite(ratingRaw) && ratingRaw > 0 ? half(ratingRaw) : null,
      review: get(r, c.review).replace(/<br\s*\/?>/gi, '\n') || null,
      startedAt: parseDate(rangeStart),
      finishedAt: status === 'read' || status === 'abandoned' ? finishedAt : null,
      readCount: Number.isFinite(readCount) ? readCount : status === 'read' ? 1 : 0,
      lists,
      publisher: get(r, c.publisher) || null,
      year: Number.isFinite(year) && year > 0 ? year : null,
      pages: Number.isFinite(pages) && pages > 0 ? pages : null,
    }
  }).filter((r): r is ImportRow => r !== null)
  return { source, rows }
}
