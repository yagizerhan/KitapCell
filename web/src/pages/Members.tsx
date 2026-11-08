import { useState, type FormEvent } from 'react'
import { Link } from '@tanstack/react-router'
import { AlertCircle, KeyRound, Plus, Printer, Search, Upload, X } from 'lucide-react'
import { ApiError } from '../api/client'
import { resetMemberPassword, useCreateMember, useMe, useMember, useMembers, useUpdateMember } from '../api/hooks'
import type { MemberDetail, MemberFilter, MemberRow, UserStatus } from '../api/types'
import { permissionLabels, roleLabels } from '../components/labels'
import { Button, Card, Field, PageTitle, Pill, inputClass } from '../components/ui'

const filters: { value: MemberFilter; label: string }[] = [
  { value: 'all', label: 'Tümü' },
  { value: 'overdue', label: 'Gecikmesi olan' },
  { value: 'pending', label: 'Onay bekleyen' },
  { value: 'disabled', label: 'Pasif' },
]

const initials = (name: string) => name.split(' ').map((p) => p[0]).join('').slice(0, 2)

function StatusPill({ m }: { m: Pick<MemberRow, 'status' | 'overdueLoans'> }) {
  if (m.status === 'disabled') return <Pill tone="neutral">Pasif</Pill>
  if (m.status === 'pending') return <Pill tone="accent">Onay bekliyor</Pill>
  if (m.overdueLoans > 0) return <Pill tone="warn">Gecikmesi var</Pill>
  return <Pill tone="ok">Aktif</Pill>
}

function errorText(err: unknown): string[] {
  if (!(err instanceof ApiError)) return err instanceof Error ? [err.message] : []
  const e = err.problem?.errors
  return e && !Array.isArray(e) ? Object.values(e).flat() : [err.message]
}

export function Members() {
  const [q, setQ] = useState('')
  const [filter, setFilter] = useState<MemberFilter>('all')
  const [selected, setSelected] = useState<number | null>(null)
  const [creating, setCreating] = useState(false)
  const members = useMembers(q.trim() || undefined, filter)
  const me = useMe()
  const canWrite = me.data?.permissions.includes('members.write') ?? false

  return (
    <div className="flex flex-wrap items-start gap-6">
      <div className="flex min-w-0 flex-[2_1_560px] flex-col gap-4">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <PageTitle sub={members.data ? `${members.data.total} üye` : ' '}>Üyeler</PageTitle>
          {canWrite && (
            <div className="flex flex-wrap gap-2">
              <a href={`/kart?id=${(members.data?.items ?? []).map((m) => m.id).join(',')}`} target="_blank" rel="noopener"
                className="inline-flex h-11 items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink no-underline hover:bg-subtle">
                <Printer size={16} aria-hidden />Kart yazdır
              </a>
              <Link to="/uyeler/ice-aktar" className="inline-flex h-11 items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink no-underline hover:bg-subtle">
                <Upload size={16} aria-hidden />CSV'den ekle
              </Link>
              <Button variant="primary" onClick={() => { setCreating(true); setSelected(null) }}>
                <Plus size={18} aria-hidden />Üye ekle
              </Button>
            </div>
          )}
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <label className="flex h-10 flex-[1_1_260px] items-center gap-2.5 rounded-[10px] border border-line-strong bg-surface px-3 text-muted">
            <Search size={16} aria-hidden />
            <span className="sr-only">Üye ara</span>
            <input type="search" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Ad, üye no, e-posta" className="min-w-0 flex-1 border-0 bg-transparent text-sm text-ink outline-none" />
          </label>
          {filters.map((f) => (
            <button
              key={f.value}
              type="button"
              aria-pressed={filter === f.value}
              onClick={() => setFilter(f.value)}
              className={`h-9 rounded-full border px-3.5 text-[13px] font-medium ${filter === f.value ? 'border-inverse bg-inverse text-inverse-ink' : 'border-line-strong bg-surface text-ink'}`}
            >
              {f.label}
            </button>
          ))}
        </div>
        <Card className="overflow-x-auto">
          <table className="w-full min-w-[640px] border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted">
                <th className="px-5 py-3 font-semibold">Üye</th>
                <th className="px-3 py-3 font-semibold">Sınıf</th>
                <th className="px-3 py-3 font-semibold">Rol</th>
                <th className="px-3 py-3 font-semibold">Elinde</th>
                <th className="px-3 py-3 font-semibold">İtibar</th>
                <th className="px-5 py-3 font-semibold">Durum</th>
              </tr>
            </thead>
            <tbody>
              {members.data?.items.map((m) => (
                <tr key={m.id} className={`border-t border-line ${selected === m.id ? 'bg-accent-soft' : ''}`}>
                  <td className="px-5 py-2.5">
                    <button type="button" onClick={() => { setSelected(m.id); setCreating(false) }} className="flex items-center gap-3 text-left text-ink">
                      <span aria-hidden className="flex size-[34px] items-center justify-center rounded-full bg-subtle text-xs font-bold text-ink-2">{initials(m.displayName)}</span>
                      <span className="flex flex-col">
                        <span className="font-semibold">{m.displayName}</span>
                        <span className="text-xs text-muted">{m.memberNo ? `No ${m.memberNo}` : m.email}</span>
                      </span>
                    </button>
                  </td>
                  <td className="px-3 py-2.5 text-ink-2">{m.className ?? '—'}</td>
                  <td className="px-3 py-2.5 text-ink-2">{roleLabels[m.role] ?? m.role}</td>
                  <td className="px-3 py-2.5 tabular-nums">{m.activeLoans}</td>
                  <td className="px-3 py-2.5 font-semibold tabular-nums">{m.reputation}</td>
                  <td className="px-5 py-2.5"><StatusPill m={m} /></td>
                </tr>
              ))}
            </tbody>
          </table>
          {members.data?.items.length === 0 && <p className="m-0 p-8 text-center text-sm text-muted">Üye bulunamadı.</p>}
        </Card>
      </div>

      {creating && <CreateMemberPanel isAdmin={me.data?.role === 'admin'} onClose={() => setCreating(false)} onCreated={(id) => { setCreating(false); setSelected(id) }} />}
      {selected !== null && !creating && <MemberPanel id={selected} canWrite={canWrite} isAdmin={me.data?.role === 'admin'} selfId={me.data?.id} onClose={() => setSelected(null)} />}
    </div>
  )
}

function PanelShell({ title, onClose, children }: { title: string; onClose: () => void; children: React.ReactNode }) {
  return (
    <Card className="flex flex-[1_1_340px] flex-col gap-4 p-5">
      <div className="flex items-center justify-between">
        <h2 className="m-0 text-lg font-semibold">{title}</h2>
        <button type="button" aria-label="Paneli kapat" onClick={onClose} className="flex size-9 items-center justify-center rounded-lg text-muted hover:bg-subtle"><X size={18} aria-hidden /></button>
      </div>
      {children}
    </Card>
  )
}

function TempPassword({ value }: { value: string }) {
  return (
    <div role="status" className="flex flex-col gap-1.5 rounded-[10px] bg-accent-soft px-4 py-3 text-sm text-ink">
      <span className="flex items-center gap-2 font-semibold"><KeyRound size={16} aria-hidden />Geçici şifre</span>
      <span className="font-mono text-lg tracking-wider">{value}</span>
      <span className="text-[13px] text-ink-2">Bir kez gösterilir. Üye ilk girişte kendi şifresini belirler.</span>
    </div>
  )
}

function CreateMemberPanel({ isAdmin, onClose, onCreated }: { isAdmin: boolean; onClose: () => void; onCreated: (id: number) => void }) {
  const create = useCreateMember()
  const [form, setForm] = useState({ displayName: '', memberNo: '', email: '', className: '', role: 'member' })
  const [temp, setTemp] = useState<{ id: number; password: string } | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    const r = await create.mutateAsync({
      displayName: form.displayName, memberNo: form.memberNo || null, email: form.email || null,
      className: form.className || null, role: form.role,
    })
    setTemp({ id: r.id, password: r.temporaryPassword })
  }

  if (temp) {
    return (
      <PanelShell title="Üye eklendi" onClose={onClose}>
        <TempPassword value={temp.password} />
        <Button variant="primary" onClick={() => onCreated(temp.id)}>Üyeyi aç</Button>
      </PanelShell>
    )
  }

  return (
    <PanelShell title="Yeni üye" onClose={onClose}>
      <form onSubmit={submit} className="flex flex-col gap-3.5">
        <Field label="Ad soyad"><input required className={inputClass} value={form.displayName} onChange={(e) => setForm({ ...form, displayName: e.target.value })} /></Field>
        <Field label="Üye / okul no"><input className={inputClass} value={form.memberNo} onChange={(e) => setForm({ ...form, memberNo: e.target.value })} /></Field>
        <Field label="E-posta (isteğe bağlı)"><input type="email" className={inputClass} value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} /></Field>
        <Field label="Sınıf (isteğe bağlı)"><input className={inputClass} value={form.className} onChange={(e) => setForm({ ...form, className: e.target.value })} placeholder="10-B" /></Field>
        <Field label="Rol">
          <select className={inputClass} value={form.role} onChange={(e) => setForm({ ...form, role: e.target.value })}>
            <option value="member">Üye</option>
            <option value="volunteer">Gönüllü</option>
            {isAdmin && <><option value="librarian">Kütüphaneci</option><option value="admin">Yönetici</option></>}
          </select>
        </Field>
        {create.isError && <div role="alert" className="text-sm text-warn">{errorText(create.error).map((m) => <div key={m}>{m}</div>)}</div>}
        <Button type="submit" variant="primary" disabled={create.isPending}>Üyeyi oluştur</Button>
      </form>
    </PanelShell>
  )
}

function MemberPanel({ id, canWrite, isAdmin, selfId, onClose }: { id: number; canWrite: boolean; isAdmin: boolean; selfId?: number; onClose: () => void }) {
  const member = useMember(id)
  const m = member.data
  return (
    <PanelShell title={m?.displayName ?? 'Üye'} onClose={onClose}>
      {!m ? <p className="m-0 text-sm text-muted">Yükleniyor…</p> : <MemberEditor key={m.id} m={m} canWrite={canWrite} isAdmin={isAdmin} isSelf={m.id === selfId} />}
    </PanelShell>
  )
}

function MemberEditor({ m, canWrite, isAdmin, isSelf }: { m: MemberDetail; canWrite: boolean; isAdmin: boolean; isSelf: boolean }) {
  const update = useUpdateMember(m.id)
  const [role, setRole] = useState(m.role)
  const [status, setStatus] = useState<UserStatus>(m.status)
  const [extra, setExtra] = useState<string[]>(m.extraPermissions)
  const [limit, setLimit] = useState(m.maxActiveLoansOverride?.toString() ?? '')
  const [temp, setTemp] = useState<string | null>(null)
  // "Kaydedildi" sadece kaydedilen değerler değişmediği sürece görünür.
  const formKey = JSON.stringify([role, status, extra, limit])
  const [savedKey, setSavedKey] = useState<string | null>(null)
  const saved = savedKey === formKey
  const c = m.circulation
  const locked = !canWrite || (!isAdmin && (m.role === 'admin' || m.role === 'librarian'))

  async function save() {
    await update.mutateAsync({
      ...(role !== m.role ? { role } : {}),
      ...(status !== m.status ? { status } : {}),
      extraPermissions: extra,
      ...(limit.trim() === '' ? { clearMaxActiveLoans: true } : { maxActiveLoans: Number(limit) }),
    })
    setSavedKey(formKey)
  }

  const overdue = c.loans.filter((l) => l.overdue)

  return (
    <div className="flex flex-col gap-4">
      <span className="text-[13px] text-muted">{[m.className, m.memberNo && `No ${m.memberNo}`, m.email].filter(Boolean).join(' · ')}</span>
      {overdue.length > 0 && (
        <div className="flex items-start gap-2.5 rounded-[10px] bg-warn-soft px-3.5 py-3 text-[13px] text-warn-strong">
          <AlertCircle size={18} aria-hidden className="mt-px shrink-0" />
          <span>{overdue.map((l) => l.title).join(', ')} gecikti. Yeni ödünç alamaz.</span>
        </div>
      )}
      <div className="flex gap-2.5">
        <div className="flex-1 rounded-[10px] bg-bg p-3"><div className="text-xl font-bold tabular-nums">{c.reputation}</div><div className="text-xs text-muted">itibar</div></div>
        <div className="flex-1 rounded-[10px] bg-bg p-3"><div className="text-xl font-bold tabular-nums">{c.activeLoans} / {c.maxActiveLoans}</div><div className="text-xs text-muted">elinde</div></div>
        <div className="flex-1 rounded-[10px] bg-bg p-3"><div className="text-xl font-bold tabular-nums">{c.outstandingFines} ₺</div><div className="text-xs text-muted">borç</div></div>
      </div>

      <fieldset disabled={locked} className="m-0 flex flex-col gap-3 border-0 p-0">
        <Field label="Rol">
          <select className={inputClass} value={role} disabled={isSelf} onChange={(e) => setRole(e.target.value)}>
            {Object.entries(roleLabels)
              .filter(([k]) => isAdmin || k === 'member' || k === 'volunteer' || k === m.role)
              .map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select>
        </Field>
        <Field label="Durum">
          <select className={inputClass} value={status} disabled={isSelf} onChange={(e) => setStatus(e.target.value as UserStatus)}>
            <option value="active">Aktif</option><option value="pending">Onay bekliyor</option><option value="disabled">Pasif</option>
          </select>
        </Field>
        <span className="mt-1 text-[13px] font-medium text-ink-2">Ek izinler</span>
        {Object.entries(permissionLabels).map(([perm, label]) => (
          <label key={perm} className="flex min-h-10 items-center justify-between gap-3 border-b border-line text-sm">
            {label}
            <input type="checkbox" className="size-[18px]" checked={extra.includes(perm) || m.permissions.includes(perm) && !m.extraPermissions.includes(perm)}
              disabled={m.permissions.includes(perm) && !m.extraPermissions.includes(perm)}
              onChange={(e) => setExtra((x) => (e.target.checked ? [...x, perm] : x.filter((p) => p !== perm)))} />
          </label>
        ))}
        <label className="flex min-h-11 items-center justify-between gap-3 text-sm">
          Ödünç sınırı (boş = varsayılan)
          <input inputMode="numeric" aria-label="Ödünç sınırı" className="h-9 w-20 rounded-lg border border-line-strong bg-bg px-2.5 text-sm text-ink" value={limit} onChange={(e) => setLimit(e.target.value.replace(/\D/g, ''))} />
        </label>
      </fieldset>

      {temp && <TempPassword value={temp} />}
      {update.isError && <div role="alert" className="text-sm text-warn">{errorText(update.error).map((x) => <div key={x}>{x}</div>)}</div>}
      {saved && <p role="status" className="m-0 text-sm text-ok">Kaydedildi.</p>}
      {!locked && (
        <div className="flex gap-2.5">
          <Button className="flex-1" onClick={async () => setTemp((await resetMemberPassword(m.id)).temporaryPassword)}>Şifre sıfırla</Button>
          <Button className="flex-1" variant="primary" onClick={save} disabled={update.isPending}>Kaydet</Button>
        </div>
      )}
    </div>
  )
}
