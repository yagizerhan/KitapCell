import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Printer, Upload } from 'lucide-react'
import { api } from '../api/client'
import type { NewMember } from '../api/types'
import { Button, Card, PageTitle, Pill } from '../components/ui'
import { CARDS_KEY, type CardData } from './MemberCards'

interface ImportResult {
  row: number
  displayName: string | null
  memberNo: string | null
  className: string | null
  id: number | null
  temporaryPassword: string | null
  error: string | null
}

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

export function MemberImport() {
  const qc = useQueryClient()
  const [members, setMembers] = useState<NewMember[]>([])
  const [fileName, setFileName] = useState<string | null>(null)
  const run = useMutation({
    mutationFn: (list: NewMember[]) => api.post<ImportResult[]>('/members/import', { members: list }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['members'] }),
  })
  const results = run.data
  const ok = results?.filter((r) => r.id !== null) ?? []

  const load = async (file: File) => {
    const buf = await file.arrayBuffer()
    // Excel'in "CSV" çıktısı çoğu zaman Windows-1254'tür; UTF-8 değilse onu dene.
    let text = new TextDecoder('utf-8').decode(buf)
    if (text.includes('�')) text = new TextDecoder('windows-1254').decode(buf)
    setFileName(file.name)
    setMembers(toMembers(parseCsv(text)))
    run.reset()
  }

  const printCards = () => {
    const cards: CardData[] = ok.map((r) => ({ name: r.displayName ?? '', memberNo: r.memberNo, className: r.className, password: r.temporaryPassword }))
    try { sessionStorage.setItem(CARDS_KEY, JSON.stringify(cards)) } catch { /* gizli pencere */ }
    window.open('/kart?kaynak=ice-aktar', '_blank', 'noopener')
  }

  return (
    <div className="flex max-w-[960px] flex-col gap-6">
      <nav aria-label="Konum" className="text-sm">
        <Link to="/uyeler" className="inline-flex items-center gap-1.5 no-underline"><ArrowLeft size={16} aria-hidden />Üyeler</Link>
      </nav>
      <PageTitle sub="Excel'den CSV olarak kaydedilmiş öğrenci listesi. Sütunlar: Ad Soyad; No; Sınıf; E-posta (başlık satırı isteğe bağlı).">
        CSV'den üye ekle
      </PageTitle>

      <Card className="flex flex-wrap items-center gap-4 p-5">
        <label className="inline-flex h-11 cursor-pointer items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink hover:bg-subtle">
          <Upload size={16} aria-hidden />CSV dosyası seç
          <input type="file" accept=".csv,.txt,text/csv" className="sr-only" onChange={(e) => { const f = e.target.files?.[0]; if (f) void load(f); e.target.value = '' }} />
        </label>
        <span className="text-sm text-muted">{fileName ? `${fileName} · ${members.length} satır` : 'Henüz dosya seçilmedi.'}</span>
        {members.length > 0 && !results && (
          <Button variant="primary" className="ml-auto" disabled={run.isPending || members.some((m) => !m.displayName)} onClick={() => run.mutate(members)}>
            {run.isPending ? 'Ekleniyor…' : `${members.length} üyeyi ekle`}
          </Button>
        )}
        {results && ok.length > 0 && (
          <Button variant="primary" className="ml-auto" onClick={printCards}><Printer size={16} aria-hidden />Kartları ve şifreleri yazdır</Button>
        )}
      </Card>

      {run.isError && <p role="alert" className="m-0 text-sm text-warn">{run.error.message}</p>}
      {results && (
        <p role="status" className="m-0 text-sm">
          <b>{ok.length}</b> üye eklendi{results.length > ok.length && <>, <b className="text-warn">{results.length - ok.length}</b> satır eklenemedi</>}.
          Geçici şifreler sadece şimdi görünür; yazdırın veya not alın. Üyeler ilk girişte şifrelerini değiştirir.
        </p>
      )}

      {(results ?? members).length > 0 && (
        <Card className="overflow-x-auto">
          <table className="w-full min-w-[640px] border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted">
                <th className="px-4 py-2.5 font-semibold">#</th>
                <th className="px-3 py-2.5 font-semibold">Ad Soyad</th>
                <th className="px-3 py-2.5 font-semibold">No</th>
                <th className="px-3 py-2.5 font-semibold">Sınıf</th>
                <th className="px-4 py-2.5 font-semibold">{results ? 'Sonuç' : 'E-posta'}</th>
              </tr>
            </thead>
            <tbody>
              {results
                ? results.map((r) => (
                  <tr key={r.row} className="border-t border-line">
                    <td className="px-4 py-2 text-muted tabular-nums">{r.row}</td>
                    <td className="px-3 py-2">{r.displayName}</td>
                    <td className="px-3 py-2 tabular-nums">{r.memberNo ?? '—'}</td>
                    <td className="px-3 py-2">{r.className ?? '—'}</td>
                    <td className="px-4 py-2">{r.error ? <Pill tone="warn">{r.error}</Pill> : <span className="font-mono">{r.temporaryPassword}</span>}</td>
                  </tr>
                ))
                : members.map((m, i) => (
                  <tr key={i} className="border-t border-line">
                    <td className="px-4 py-2 text-muted tabular-nums">{i + 1}</td>
                    <td className="px-3 py-2">{m.displayName || <Pill tone="warn">Ad yok</Pill>}</td>
                    <td className="px-3 py-2 tabular-nums">{m.memberNo ?? '—'}</td>
                    <td className="px-3 py-2">{m.className ?? '—'}</td>
                    <td className="px-4 py-2">{m.email ?? '—'}</td>
                  </tr>
                ))}
            </tbody>
          </table>
        </Card>
      )}
    </div>
  )
}
