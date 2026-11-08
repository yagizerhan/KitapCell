import type { NewMember } from '../api/types'

// Başlık satırındaki olası sütun adları (Türkçe harfler sadeleştirilerek karşılaştırılır).
const columns: Record<keyof Omit<NewMember, 'role'> | 'role', string[]> = {
  displayName: ['ad soyad', 'adi soyadi', 'ad', 'isim', 'ogrenci', 'uye', 'name'],
  memberNo: ['no', 'numara', 'okul no', 'ogrenci no', 'uye no', 'number'],
  className: ['sinif', 'sube', 'class'],
  email: ['e-posta', 'eposta', 'email', 'mail'],
  role: ['rol', 'role'],
}

const fold = (s: string) => s.toLocaleLowerCase('tr').replace(/ı/g, 'i').replace(/ş/g, 's').replace(/ğ/g, 'g')
  .replace(/ü/g, 'u').replace(/ö/g, 'o').replace(/ç/g, 'c').replace(/[._]/g, ' ').trim()

/** Basit CSV ayrıştırıcı: tırnaklı alanlar, ; , veya sekme ayırıcı (ilk satıra göre seçilir). */
export function parseCsv(text: string): string[][] {
  const clean = text.replace(/^﻿/, '')
  const first = clean.split(/\r?\n/, 1)[0] ?? ''
  const sep = [';', '\t', ','].reduce((best, s) => (first.split(s).length > first.split(best).length ? s : best), ';')
  const rows: string[][] = []
  let row: string[] = []
  let field = ''
  let quoted = false
  for (let i = 0; i < clean.length; i++) {
    const ch = clean[i]
    if (quoted) {
      if (ch === '"' && clean[i + 1] === '"') { field += '"'; i++ }
      else if (ch === '"') quoted = false
      else field += ch
    } else if (ch === '"') quoted = true
    else if (ch === sep) { row.push(field.trim()); field = '' }
    else if (ch === '\n' || ch === '\r') {
      if (ch === '\r' && clean[i + 1] === '\n') i++
      row.push(field.trim()); field = ''
      if (row.some((c) => c !== '')) rows.push(row)
      row = []
    } else field += ch
  }
  row.push(field.trim())
  if (row.some((c) => c !== '')) rows.push(row)
  return rows
}

export function toMembers(rows: string[][]): NewMember[] {
  if (rows.length === 0) return []
  const header = rows[0].map(fold)
  const index = (key: keyof typeof columns) => header.findIndex((h) => columns[key].includes(h))
  const hasHeader = index('displayName') >= 0
  const idx = hasHeader
    ? { displayName: index('displayName'), memberNo: index('memberNo'), className: index('className'), email: index('email'), role: index('role') }
    // Başlık yoksa: ad, no, sınıf, e-posta sırası varsayılır.
    : { displayName: 0, memberNo: 1, className: 2, email: 3, role: -1 }
  const cell = (r: string[], i: number) => (i >= 0 && r[i] ? r[i] : null)
  const roles: Record<string, string> = { uye: 'member', ogrenci: 'member', ogretmen: 'member', gonullu: 'volunteer', kutuphaneci: 'librarian' }
  return (hasHeader ? rows.slice(1) : rows).map((r) => ({
    displayName: cell(r, idx.displayName) ?? '',
    memberNo: cell(r, idx.memberNo),
    className: cell(r, idx.className),
    email: cell(r, idx.email),
    role: roles[fold(cell(r, idx.role) ?? '')] ?? 'member',
  }))
}
