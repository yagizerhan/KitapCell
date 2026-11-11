import { useMemo, useRef, useState, type FormEvent } from 'react'
import { Link } from '@tanstack/react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ScanBarcode } from 'lucide-react'
import { api } from '../api/client'
import type { CopyStatus } from '../api/types'
import { Button, Card, PageTitle, Pill } from '../components/ui'
import { copyStatusLabels } from '../components/labels'

interface InvCopy {
  id: number
  barcode: string
  workId: number
  title: string
  location: string | null
  status: CopyStatus
}

const KEY = 'kitapcell.inventory'

interface Session { shelf: string; scanned: string[]; startedAt: string }

function load(): Session | null {
  try { const raw = localStorage.getItem(KEY); return raw ? (JSON.parse(raw) as Session) : null } catch { return null }
}
function save(s: Session | null) {
  try { if (s) localStorage.setItem(KEY, JSON.stringify(s)); else localStorage.removeItem(KEY) } catch { /* gizli pencere */ }
}

/**
 * Raf sayımı: raftaki kitaplar okutulur; sistemde rafta görünüp okutulmayanlar "eksik",
 * kayıp/ödünçte görünüp okutulanlar "beklenmeyen", başka rafta kayıtlı olanlar "yanlış raf" olarak listelenir.
 * Okutulanlar bu cihazda saklanır, sayım yarıda bırakılıp sonra sürdürülebilir.
 */
export function Inventory() {
  const qc = useQueryClient()
  const copies = useQuery({ queryKey: ['inventory'], queryFn: () => api.get<InvCopy[]>('/inventory') })
  const [session, setSession] = useState<Session | null>(load)
  const [code, setCode] = useState('')
  const [last, setLast] = useState<{ ok: boolean; text: string } | null>(null)
  const input = useRef<HTMLInputElement>(null)
  const apply = useMutation({
    mutationFn: (body: { markLost: number[]; markFound: number[] }) => api.post<{ lost: number; found: number }>('/inventory/apply', body),
    onSuccess: () => { void qc.invalidateQueries({ queryKey: ['inventory'] }); void qc.invalidateQueries({ queryKey: ['works'] }) },
  })

  const all = useMemo(() => copies.data ?? [], [copies.data])
  const shelves = useMemo(() => [...new Set(all.map((c) => c.location ?? ''))].sort((a, b) => a.localeCompare(b, 'tr')), [all])
  const byBarcode = useMemo(() => new Map(all.map((c) => [c.barcode, c])), [all])

  const update = (s: Session | null) => { setSession(s); save(s) }

  const result = useMemo(() => {
    if (!session) return null
    const scanned = new Set(session.scanned)
    const inScope = (c: InvCopy) => session.shelf === '*' || (c.location ?? '') === session.shelf
    const expected = all.filter((c) => inScope(c) && (c.status === 'available' || c.status === 'onHold'))
    return {
      found: expected.filter((c) => scanned.has(c.barcode)),
      missing: expected.filter((c) => !scanned.has(c.barcode)),
      // Okutuldu ama sistemde rafta görünmüyor: kayıp/hasarlı (bulundu) veya ödünçte (iade alınmamış).
      unexpected: session.scanned.map((b) => byBarcode.get(b)).filter((c): c is InvCopy => !!c && c.status !== 'available' && c.status !== 'onHold'),
      wrongShelf: session.shelf === '*' ? [] : session.scanned.map((b) => byBarcode.get(b))
        .filter((c): c is InvCopy => !!c && (c.location ?? '') !== session.shelf && (c.status === 'available' || c.status === 'onHold')),
      unknown: session.scanned.filter((b) => !byBarcode.has(b)),
    }
  }, [session, all, byBarcode])

  const onScan = (e: FormEvent) => {
    e.preventDefault()
    const b = code.trim().toUpperCase()
    setCode('')
    if (!b || !session) return
    if (session.scanned.includes(b)) { setLast({ ok: true, text: `${b} zaten okutuldu.` }); return }
    update({ ...session, scanned: [...session.scanned, b] })
    const c = byBarcode.get(b)
    setLast(c ? { ok: true, text: `${b} · ${c.title}` } : { ok: false, text: `${b} sistemde yok.` })
    input.current?.focus()
  }

  if (copies.isPending) return <p className="text-muted">Yükleniyor…</p>

  if (!session) {
    return (
      <div className="flex max-w-[720px] flex-col gap-5">
        <PageTitle sub="Raftaki kitapları okutun; eksikler ve yanlış yerdekiler listelenir.">Raf sayımı</PageTitle>
        <Card className="flex flex-col gap-4 p-5">
          <p className="m-0 text-sm text-ink-2">Hangi raf sayılacak? Bütün kütüphaneyi tek seferde de sayabilirsiniz.</p>
          <div className="flex flex-wrap gap-2">
            <Button variant="primary" onClick={() => update({ shelf: '*', scanned: [], startedAt: new Date().toISOString() })}>Bütün kütüphane ({all.length})</Button>
            {shelves.map((s) => (
              <Button key={s} onClick={() => update({ shelf: s, scanned: [], startedAt: new Date().toISOString() })}>
                {s || 'Rafı belirtilmemiş'} ({all.filter((c) => (c.location ?? '') === s).length})
              </Button>
            ))}
          </div>
        </Card>
      </div>
    )
  }

  const r = result!
  const lostIds = r.missing.filter((c) => c.status === 'available').map((c) => c.id)
  const foundIds = r.unexpected.filter((c) => c.status === 'lost' || c.status === 'damaged').map((c) => c.id)

  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <PageTitle sub={`${session.shelf === '*' ? 'Bütün kütüphane' : `Raf ${session.shelf || '(belirtilmemiş)'}`} · ${session.scanned.length} okutuldu`}>Raf sayımı</PageTitle>
        <Button variant="ghost" onClick={() => { if (confirm('Sayım bitirilsin mi? Okutulanlar silinir.')) { update(null); apply.reset() } }}>Sayımı bitir</Button>
      </div>

      <form onSubmit={onScan}>
        <label className="flex min-h-[64px] items-center gap-4 rounded-[14px] border-2 border-accent bg-surface px-5">
          <ScanBarcode size={26} aria-hidden className="text-accent-ink" />
          <span className="sr-only">Barkod</span>
          <input ref={input} autoFocus value={code} onChange={(e) => setCode(e.target.value)} placeholder="Raftaki kitabın barkodunu okutun"
            className="min-w-0 flex-1 border-0 bg-transparent text-xl text-ink outline-none" />
        </label>
      </form>
      {last && <p role="status" className={`m-0 text-sm ${last.ok ? 'text-ink-2' : 'text-warn'}`}>{last.text}</p>}

      <div className="grid grid-cols-[repeat(auto-fit,minmax(150px,1fr))] gap-3">
        <Stat label="Beklenen" value={r.found.length + r.missing.length} />
        <Stat label="Bulundu" value={r.found.length} tone="ok" />
        <Stat label="Eksik" value={r.missing.length} tone={r.missing.length ? 'warn' : undefined} />
        <Stat label="Beklenmeyen" value={r.unexpected.length + r.wrongShelf.length + r.unknown.length} tone={r.unexpected.length + r.wrongShelf.length + r.unknown.length ? 'warn' : undefined} />
      </div>

      {(lostIds.length > 0 || foundIds.length > 0) && (
        <Card className="flex flex-wrap items-center gap-3 p-4">
          <span className="flex-1 text-sm text-ink-2">Sayım bitince sonucu kataloğa işleyin. Ödünçteki kitaplara dokunulmaz.</span>
          {lostIds.length > 0 && <Button disabled={apply.isPending} onClick={() => { if (confirm(`${lostIds.length} eksik kopya "Kayıp" işaretlensin mi?`)) apply.mutate({ markLost: lostIds, markFound: [] }) }}>Eksikleri kayıp işaretle ({lostIds.length})</Button>}
          {foundIds.length > 0 && <Button variant="primary" disabled={apply.isPending} onClick={() => apply.mutate({ markLost: [], markFound: foundIds })}>Bulunanları rafa al ({foundIds.length})</Button>}
          {apply.data && <span role="status" className="w-full text-sm text-ok">{apply.data.lost} kopya kayıp işaretlendi, {apply.data.found} kopya rafa alındı.</span>}
          {apply.isError && <span role="alert" className="w-full text-sm text-warn">{apply.error.message}</span>}
        </Card>
      )}

      <div className="grid grid-cols-[repeat(auto-fit,minmax(320px,1fr))] gap-4">
        <Group title="Eksik (rafta görünüyor, okutulmadı)" rows={r.missing} warn />
        <Group title="Beklenmeyen (kayıp / ödünçte görünüyor)" rows={r.unexpected} warn showStatus />
        {r.wrongShelf.length > 0 && <Group title="Yanlış rafta" rows={r.wrongShelf} showShelf />}
        {r.unknown.length > 0 && (
          <Card className="flex flex-col gap-2 p-5">
            <h2 className="m-0 text-base font-semibold">Sistemde olmayan barkodlar</h2>
            <p className="m-0 font-mono text-sm">{r.unknown.join(', ')}</p>
          </Card>
        )}
      </div>
    </div>
  )
}

function Stat({ label, value, tone }: { label: string; value: number; tone?: 'ok' | 'warn' }) {
  return (
    <Card className="flex flex-col gap-1 px-4 py-3">
      <span className="text-xs text-muted">{label}</span>
      <span className={`text-2xl font-bold tabular-nums ${tone === 'ok' ? 'text-ok' : tone === 'warn' ? 'text-warn' : ''}`}>{value}</span>
    </Card>
  )
}

function Group({ title, rows, warn, showStatus, showShelf }: { title: string; rows: InvCopy[]; warn?: boolean; showStatus?: boolean; showShelf?: boolean }) {
  return (
    <Card className="flex flex-col overflow-hidden">
      <h2 className="m-0 border-b border-line px-5 py-3 text-base font-semibold">{title} <span className={`text-sm ${warn && rows.length ? 'text-warn' : 'text-muted'}`}>· {rows.length}</span></h2>
      {rows.length === 0 ? <p className="m-0 px-5 py-4 text-sm text-muted">Yok.</p> : (
        <ul className="m-0 max-h-[420px] list-none overflow-y-auto p-0 text-sm">
          {rows.map((c) => (
            <li key={c.id} className="flex items-center gap-3 border-t border-line px-5 py-2 first:border-0">
              <span className="font-mono text-xs tabular-nums">{c.barcode}</span>
              <Link to="/kitap/$id" params={{ id: String(c.workId) }} className="min-w-0 flex-1 truncate">{c.title}</Link>
              {showShelf && <span className="text-xs text-muted">kayıtlı raf: {c.location ?? '—'}</span>}
              {showStatus && <Pill tone="warn">{copyStatusLabels[c.status]}</Pill>}
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
