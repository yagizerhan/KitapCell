import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Check, Pencil, Plus, Trash2, X } from 'lucide-react'
import { ApiError } from '../api/client'
import { useCategories, useCreateCategory, useDeleteCategory, useSaveSettings, useSettings, useUpdateCategory } from '../api/hooks'
import type { GuestAccess, LibrarySettings, LoanPolicy } from '../api/types'
import { ACCENT_OPTIONS, applyAccent } from '../components/theme'
import { Button, Card, Field, PageTitle, inputClass } from '../components/ui'
import { BackupSection } from './settings/BackupSection'
import { AuditSection } from './settings/AuditSection'
import { BrandingSection } from './settings/BrandingSection'
import { ExternalNotificationsSection } from './settings/ExternalNotificationsSection'
import { NetworkSection } from './settings/NetworkSection'

const guestLabels: Record<GuestAccess, string> = {
  none: 'Kapalı — her şey için giriş gerekir',
  catalog: 'Katalog açık — giriş yapmadan kitaplar aranabilir',
  read: 'Katalog ve e-kitaplar açık — giriş yapmadan okunabilir',
}

export function Settings() {
  const settings = useSettings()
  return (
    <div className="flex max-w-[900px] flex-col gap-6">
      <PageTitle sub="Bu ayarlar bütün kullanıcılar için geçerlidir.">Ayarlar</PageTitle>
      {settings.isPending && <p className="text-muted">Yükleniyor…</p>}
      {settings.isError && <p className="text-warn">Ayarlar yüklenemedi: {settings.error.message}</p>}
      {settings.data && <GeneralForm initial={settings.data} />}
      <BrandingSection />
      <Categories />
      <ExternalNotificationsSection />
      <NetworkSection />
      <BackupSection />
      <AuditSection />
      <About />
    </div>
  )
}

/** Sürüm, lisans ve proje bağlantıları. */
function About() {
  const health = useQuery({ queryKey: ['health'], queryFn: async () => (await fetch('/health')).json() as Promise<{ version: string }>, staleTime: Infinity })
  return (
    <p className="m-0 flex flex-wrap gap-x-3 gap-y-1 border-t border-line pt-4 text-[13px] text-muted">
      <span>KitapCell {health.data?.version ?? ''}</span>
      <span>· Ücretsiz ve açık kaynak (MIT lisansı)</span>
      <a href="https://github.com/yagizerhan/KitapCell" target="_blank" rel="noreferrer noopener">Proje sayfası</a>
      <a href="https://github.com/yagizerhan/KitapCell/releases" target="_blank" rel="noreferrer noopener">Yeni sürümler</a>
      <a href="https://github.com/yagizerhan/KitapCell/issues" target="_blank" rel="noreferrer noopener">Hata bildir</a>
    </p>
  )
}

function GeneralForm({ initial }: { initial: LibrarySettings }) {
  const save = useSaveSettings()
  const [form, setForm] = useState(initial)
  const [saved, setSaved] = useState(false)

  const setPolicy = <K extends keyof LoanPolicy>(k: K, v: LoanPolicy[K]) =>
    setForm((f) => ({ ...f, loanPolicy: { ...f.loanPolicy, [k]: v } }))
  const num = (k: keyof LoanPolicy, label: string, hint?: string, step = 1) => (
    <Field label={label}>
      <input type="number" step={step} className={inputClass} value={form.loanPolicy[k] as number}
        onChange={(e) => setPolicy(k, Number(e.target.value) as never)} />
      {hint && <span className="text-xs font-normal text-muted">{hint}</span>}
    </Field>
  )

  const errors = save.error instanceof ApiError && save.error.problem?.errors && !Array.isArray(save.error.problem.errors)
    ? Object.values(save.error.problem.errors).flat() : []
  const isInstitution = form.profile === 'institution'

  return (
    <form
      className="flex flex-col gap-6"
      onSubmit={(e) => {
        e.preventDefault()
        setSaved(false)
        save.mutate(form, { onSuccess: () => setSaved(true) })
      }}
    >
      <Card className="flex flex-col gap-4 p-5">
        <h2 className="m-0 text-base font-semibold">Kütüphane</h2>
        <div className="grid grid-cols-[repeat(auto-fill,minmax(260px,1fr))] gap-4">
          <Field label="Kütüphane adı">
            <input required className={inputClass} value={form.libraryName} onChange={(e) => setForm({ ...form, libraryName: e.target.value })} />
          </Field>
          <Field label="Kullanım profili">
            <select className={inputClass} value={form.profile} onChange={(e) => setForm({ ...form, profile: e.target.value as LibrarySettings['profile'] })}>
              <option value="institution">Kurum kütüphanesi (üyeler, ödünç masası, ceza)</option>
              <option value="personal">Kişisel kütüphane (raflar, okuma durumu, kime verdim)</option>
            </select>
          </Field>
        </div>
        <div className="flex flex-col gap-2">
          <span className="text-[13px] font-medium text-ink-2">Vurgu rengi</span>
          <div className="flex flex-wrap gap-2">
            {ACCENT_OPTIONS.map((a) => {
              const active = (form.accent ?? 'blue') === a.id
              return (
                <button
                  key={a.id}
                  type="button"
                  aria-pressed={active}
                  onClick={() => { setForm({ ...form, accent: a.id }); applyAccent(a.id) }}
                  className={`flex h-9 items-center gap-2 rounded-lg border px-3 text-xs font-medium ${active ? 'border-accent bg-accent-soft text-accent-ink' : 'border-line-strong bg-surface text-ink hover:bg-subtle'}`}
                >
                  <span aria-hidden className="size-3.5 rounded-full" style={{ background: a.color }} />
                  {a.label}
                </button>
              )
            })}
          </div>
        </div>
        <fieldset className="m-0 flex flex-col gap-2 border-0 p-0">
          <legend className="mb-1.5 text-[13px] font-medium text-ink-2">Misafir erişimi</legend>
          {(Object.keys(guestLabels) as GuestAccess[]).map((g) => (
            <label key={g} className="flex items-center gap-2.5 text-sm">
              <input type="radio" name="guest" checked={form.guestAccess === g} onChange={() => setForm({ ...form, guestAccess: g })} />
              {guestLabels[g]}
            </label>
          ))}
        </fieldset>
      </Card>

      <Card className="flex flex-col gap-4 p-5">
        <h2 className="m-0 text-base font-semibold">Ödünç kuralları</h2>
        <div className="grid grid-cols-[repeat(auto-fill,minmax(200px,1fr))] gap-4">
          {num('loanDays', 'Ödünç süresi (gün)')}
          {num('maxActiveLoans', 'Kişi başı en fazla kitap', 'Üyeye özel sınır üye sayfasından verilir.')}
          {num('maxRenewals', 'En fazla yenileme')}
          {num('holdDays', 'Ayırtılan kitabın bekleme süresi (gün)')}
          {isInstitution && num('maxActiveHolds', 'Kişi başı en fazla ayırtma')}
          {isInstitution && num('finePerDay', 'Günlük gecikme cezası (₺)', '0 = ceza yok', 0.5)}
          {isInstitution && num('graceDays', 'Tolerans (gün)', 'Bu kadar gün gecikmeye ceza yazılmaz.')}
          {isInstitution && num('fineBlockThreshold', 'Ödünç engelleyen borç (₺)', 'Ödenmemiş ceza bunu aşarsa kitap verilmez. 0 = kapalı', 0.5)}
          {isInstitution && num('lostFee', 'Kayıp kitap ücreti (₺)', '0 = ücret yok', 0.5)}
        </div>
        <label className="flex items-center gap-2.5 text-sm">
          <input type="checkbox" checked={form.loanPolicy.blockWhenOverdue} onChange={(e) => setPolicy('blockWhenOverdue', e.target.checked)} />
          Gecikmiş kitabı olan kişiye yeni kitap verilmesin
        </label>
        <div className="flex flex-col gap-2">
          <span className="text-sm font-medium">Kapalı günler</span>
          <span className="text-xs text-muted">Son tarih kapalı güne ya da tatile denk gelirse ilk açık güne kayar. İade günü, o günün sonuna kadar sürer.</span>
          <div className="flex flex-wrap gap-2">
            {['Pzt', 'Sal', 'Çar', 'Per', 'Cum', 'Cmt', 'Paz'].map((d, i) => {
              const day = (i + 1) % 7
              const on = (form.loanPolicy.closedWeekdays ?? []).includes(day)
              return (
                <button key={d} type="button" aria-pressed={on}
                  onClick={() => setPolicy('closedWeekdays', on ? form.loanPolicy.closedWeekdays.filter((x) => x !== day) : [...(form.loanPolicy.closedWeekdays ?? []), day])}
                  className={`h-8 rounded-lg border px-3 text-xs font-medium ${on ? 'border-accent bg-accent-soft text-accent-ink' : 'border-line-strong text-ink hover:bg-subtle'}`}>{d}</button>
              )
            })}
          </div>
          <Field label="Tatil günleri">
            <textarea rows={2} className={inputClass} placeholder="2026-12-31, 2027-01-01"
              value={(form.loanPolicy.holidays ?? []).join(', ')}
              onChange={(e) => setPolicy('holidays', e.target.value.split(/[\s,;]+/).filter(Boolean))} />
            <span className="text-xs font-normal text-muted">YYYY-AA-GG biçiminde, virgülle ayırın.</span>
          </Field>
        </div>
      </Card>

      <Card className="flex flex-col gap-3 p-5">
        <h2 className="m-0 text-base font-semibold">Sosyal</h2>
        <label className="flex items-start gap-2.5 text-sm">
          <input type="checkbox" className="mt-0.5" checked={form.socialEnabled ?? true} onChange={(e) => setForm((f) => ({ ...f, socialEnabled: e.target.checked }))} />
          <span>Okuma akışı, okur profilleri, takip, beğeni ve yorumlar açık
            <span className="block text-xs text-muted">Kapatılınca akış ve profiller gizlenir; ödünç bildirimleri çalışmaya devam eder. Her okur kendi etkinliğini Bildirimler sayfasından gizleyebilir.</span>
          </span>
        </label>
      </Card>

      {isInstitution && (
        <Card className="flex flex-col gap-4 p-5">
          <h2 className="m-0 text-base font-semibold">İtibar puanı</h2>
          <p className="m-0 text-sm text-muted">Her üye taban puanla başlar; zamanında iade puan kazandırır, geciken iade puan düşürür.</p>
          <div className="grid grid-cols-[repeat(auto-fill,minmax(160px,1fr))] gap-4">
            {num('baseReputation', 'Taban puan')}
            {num('onTimeReputation', 'Zamanında iade')}
            {num('lateReputation', 'Geç iade')}
            {num('minHoursForReputation', 'Puan için en kısa ödünç (saat)')}
            {num('minReputation', 'En düşük')}
            {num('maxReputation', 'En yüksek')}
          </div>
        </Card>
      )}

      {save.isError && (
        <div role="alert" className="text-sm text-warn">{save.error.message}{errors.map((m) => <div key={m}>{m}</div>)}</div>
      )}
      <div className="flex items-center gap-3">
        <Button type="submit" variant="primary" disabled={save.isPending}>Ayarları kaydet</Button>
        {saved && <span role="status" className="inline-flex items-center gap-1.5 text-sm text-ok"><Check size={16} aria-hidden />Kaydedildi</span>}
      </div>
    </form>
  )
}

function Categories() {
  const categories = useCategories()
  const create = useCreateCategory()
  const update = useUpdateCategory()
  const remove = useDeleteCategory()
  const [name, setName] = useState('')
  const [editing, setEditing] = useState<{ id: number; name: string } | null>(null)
  const error = create.error ?? update.error ?? remove.error

  return (
    <Card className="flex flex-col gap-3 p-5">
      <h2 className="m-0 text-base font-semibold">Kategoriler</h2>
      <ul className="m-0 flex list-none flex-col p-0">
        {categories.data?.map((c) => (
          <li key={c.id} className="flex min-h-11 items-center gap-2 border-b border-line last:border-0">
            {editing?.id === c.id ? (
              <form className="flex flex-1 items-center gap-2" onSubmit={(e) => {
                e.preventDefault()
                update.mutate({ id: c.id, name: editing.name }, { onSuccess: () => setEditing(null) })
              }}>
                <input autoFocus aria-label="Kategori adı" value={editing.name} onChange={(e) => setEditing({ id: c.id, name: e.target.value })} className={`${inputClass} h-9 flex-1 text-sm`} />
                <button type="submit" aria-label="Kaydet" className="flex size-8 items-center justify-center rounded-lg text-ok hover:bg-subtle"><Check size={16} aria-hidden /></button>
                <button type="button" aria-label="Vazgeç" onClick={() => setEditing(null)} className="flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"><X size={16} aria-hidden /></button>
              </form>
            ) : (
              <>
                <span className="flex-1 text-sm">{c.name}</span>
                <span className="text-xs text-muted">{c.workCount} kitap</span>
                <button type="button" aria-label={`${c.name} adını değiştir`} onClick={() => setEditing({ id: c.id, name: c.name })} className="flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle"><Pencil size={15} aria-hidden /></button>
                <button type="button" aria-label={`${c.name} sil`} disabled={c.workCount > 0} title={c.workCount > 0 ? 'İçinde kitap olan kategori silinemez' : undefined}
                  onClick={() => { if (confirm(`"${c.name}" silinsin mi?`)) remove.mutate(c.id) }}
                  className="flex size-8 items-center justify-center rounded-lg text-ink-2 hover:bg-subtle disabled:opacity-30"><Trash2 size={15} aria-hidden /></button>
              </>
            )}
          </li>
        ))}
      </ul>
      <form className="flex items-center gap-2" onSubmit={(e) => {
        e.preventDefault()
        if (name.trim()) create.mutate({ name: name.trim() }, { onSuccess: () => setName('') })
      }}>
        <input aria-label="Yeni kategori" placeholder="Yeni kategori" value={name} onChange={(e) => setName(e.target.value)} className={`${inputClass} h-10 flex-1 text-sm`} />
        <Button type="submit" className="h-10" disabled={create.isPending || !name.trim()}><Plus size={16} aria-hidden />Ekle</Button>
      </form>
      {error && <p role="alert" className="m-0 text-sm text-warn">{error.message}</p>}
    </Card>
  )
}
