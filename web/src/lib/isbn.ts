const clean = (s: string) => s.toUpperCase().replace(/[^0-9X]/g, '')
const isIsbnLength = (s: string) => /^(\d{9}[\dX]|\d{13})$/.test(s)

/**
 * Metindeki ISBN'ler: satır, virgül veya noktalı virgülle ayrılmış; tire ve boşluk serbest
 * ("978 975 07 0215 4" tek kod). Bir parça 10/13 hane değilse boşluklardan da bölünür
 * ("9780451524935 9780441172719" iki kod). Tekrarlar atılır, sıra korunur.
 */
export function extractIsbns(text: string): string[] {
  const out: string[] = []
  for (const part of text.split(/[\r\n,;]+/)) {
    const whole = clean(part)
    if (isIsbnLength(whole)) { out.push(whole); continue }
    for (const word of part.split(/\s+/)) {
      const w = clean(word)
      if (isIsbnLength(w)) out.push(w)
    }
  }
  return [...new Set(out)]
}
