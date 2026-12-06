import { useState, type FormEvent } from 'react'
import { Navigate, useNavigate } from '@tanstack/react-router'
import { Building2, Check, Home, Moon, Palette, Sun } from 'lucide-react'
import { ApiError } from '../api/client'
import { useSetup, useSetupStatus } from '../api/hooks'
import type { LibraryProfile } from '../api/types'
import { ACCENT_OPTIONS, applyAccent, applyThemeMode, getAccent, getTheme, type Accent, type Theme } from '../components/theme'
import { Button, Card, Field, inputClass } from '../components/ui'

const profiles: { id: LibraryProfile; title: string; desc: string; icon: typeof Home; features: string[] }[] = [
  {
    id: 'personal', title: 'Kişisel kütüphane', icon: Home,
    desc: 'Evdeki kitapların, e-kitapların ve okuma geçmişin. Ailen için de hesap açabilirsin.',
    features: ['Okuyorum / okudum / okuyacağım', 'Almak istediklerim listesi', '"Kime ödünç verdim?" takibi'],
  },
  {
    id: 'institution', title: 'Kurum kütüphanesi', icon: Building2,
    desc: 'Okul, sınıf, ofis veya dernek kütüphanesi. Üyeler, barkodlu ödünç masası ve raporlar.',
    features: ['Üye kartı ve barkodla ödünç / iade', 'Gecikme, ceza ve itibar puanı', 'Rol ve yetki yönetimi'],
  },
]

/** İlk kurulum: profil seçimi → görünüm/renk teması seçimi → yönetici hesabı. */
export function Setup() {
  const status = useSetupStatus()
  const setup = useSetup()
  const navigate = useNavigate()
  const [step, setStep] = useState<1 | 2 | 3>(1)
  const [theme, setTheme] = useState<Theme>(getTheme)
  const [accent, setAccent] = useState<Accent>(getAccent)
  const [form, setForm] = useState({
    profile: 'institution' as LibraryProfile, libraryName: '', adminName: '', adminEmail: '', adminPassword: '',
  })

  if (status.data?.isConfigured) return <Navigate to="/giris" />

  async function submit(e: FormEvent) {
    e.preventDefault()
    try {
      await setup.mutateAsync(form)
      await navigate({ to: '/giris' })
    } catch {
      // hata aşağıda
    }
  }

  const fieldErrors = setup.error instanceof ApiError && setup.error.problem?.errors && !Array.isArray(setup.error.problem.errors)
    ? Object.values(setup.error.problem.errors).flat()
    : []

  return (
    <div className="flex min-h-screen justify-center px-5 py-12">
      <div className="flex w-full max-w-[880px] flex-col gap-8">
        <div className="flex items-center justify-between">
          <p className="m-0 text-sm text-muted">Adım {step} / 3</p>
          <div className="flex gap-1.5">
            {[1, 2, 3].map((n) => (
              <span key={n} className={`h-1.5 w-8 rounded-full transition ${n <= step ? 'bg-accent' : 'bg-subtle'}`} />
            ))}
          </div>
        </div>

        {step === 1 && (
          <>
            <div>
              <h1 className="m-0 text-[34px] font-bold tracking-[-0.015em]">Bu kütüphaneyi nasıl kullanacaksın?</h1>
              <p className="m-0 mt-2 text-base text-muted">Seçimine göre menüler hazırlanır. Ayarlar'dan değiştirebilirsin.</p>
            </div>
            <div role="radiogroup" aria-label="Kullanım profili" className="grid grid-cols-[repeat(auto-fit,minmax(300px,1fr))] gap-5">
              {profiles.map((p) => {
                const on = form.profile === p.id
                return (
                  <button
                    key={p.id}
                    type="button"
                    role="radio"
                    aria-checked={on}
                    onClick={() => setForm({ ...form, profile: p.id })}
                    className={`flex flex-col gap-4 rounded-2xl border-2 bg-surface p-6 text-left text-ink ${on ? 'border-accent shadow-[0_0_0_4px_var(--accent-soft)]' : 'border-line'}`}
                  >
                    <span className="flex size-12 items-center justify-center rounded-xl bg-accent-soft text-accent-ink"><p.icon size={24} aria-hidden /></span>
                    <span className="flex flex-col gap-1.5">
                      <span className="text-xl font-bold">{p.title}</span>
                      <span className="text-[15px] leading-normal text-muted">{p.desc}</span>
                    </span>
                    <span className="flex flex-col gap-2 border-t border-line pt-3.5">
                      {p.features.map((f) => (
                        <span key={f} className="flex items-center gap-2.5 text-sm text-ink-2"><Check size={16} aria-hidden className="text-ok" />{f}</span>
                      ))}
                    </span>
                  </button>
                )
              })}
            </div>
            <div className="flex justify-end">
              <Button variant="primary" className="h-[52px] px-7 text-base" onClick={() => setStep(2)}>Devam et</Button>
            </div>
          </>
        )}

        {step === 2 && (
          <>
            <div>
              <h1 className="m-0 flex items-center gap-3 text-[32px] font-bold tracking-[-0.015em]">
                <Palette size={28} className="text-accent-ink" /> Görünümünü seç
              </h1>
              <p className="m-0 mt-2 text-base text-muted">Sana en rahat gelen renk temasını seç; istediğin zaman Ayarlar'dan değiştirebilirsin.</p>
            </div>

            <div className="flex gap-3">
              {([['dark', 'Koyu tema', Moon], ['light', 'Açık tema', Sun]] as const).map(([id, label, Icon]) => {
                const on = theme === id
                return (
                  <button
                    key={id}
                    type="button"
                    onClick={() => { setTheme(id); applyThemeMode(id) }}
                    className={`flex flex-1 items-center justify-center gap-2 rounded-2xl border-2 px-4 py-3.5 text-sm font-semibold transition ${
                      on ? 'border-accent bg-accent-soft text-accent-ink' : 'border-line bg-surface text-ink-2 hover:bg-subtle'
                    }`}
                  >
                    <Icon size={18} /> {label}
                  </button>
                )
              })}
            </div>

            <div className="grid gap-3.5 sm:grid-cols-2 lg:grid-cols-3">
              {ACCENT_OPTIONS.map((t) => {
                const on = accent === t.id
                const bg = theme === 'dark' ? t.darkBg : t.lightBg
                const surf = theme === 'dark' ? t.darkSurface : t.lightSurface
                return (
                  <button
                    key={t.id}
                    type="button"
                    onClick={() => { setAccent(t.id); applyAccent(t.id, true) }}
                    className={`flex flex-col gap-3 rounded-2xl border-2 p-4 text-left transition ${
                      on ? 'border-accent bg-accent-soft/50 shadow-[0_0_0_3px_var(--accent-soft)]' : 'border-line bg-surface hover:border-line-strong'
                    }`}
                  >
                    <div className="flex h-14 w-full items-end justify-between rounded-xl border border-black/10 p-2.5" style={{ background: bg }}>
                      <div className="flex h-full w-1/3 flex-col justify-between rounded-md p-1.5" style={{ background: surf }}>
                        <span className="h-1.5 w-8 rounded-full" style={{ background: t.color }} />
                        <span className="h-1 w-5 rounded-full opacity-35" style={{ background: theme === 'dark' ? '#E6E9EE' : '#15181E' }} />
                      </div>
                      <div className="flex items-center gap-1.5">
                        <span className="h-4 w-10 rounded-full" style={{ background: t.color }} />
                        {on && (
                          <span className="flex size-5 items-center justify-center rounded-full text-white" style={{ background: t.color }}>
                            <Check size={12} />
                          </span>
                        )}
                      </div>
                    </div>
                    <div>
                      <div className="flex items-center gap-2 text-sm font-semibold text-ink">
                        <span className="size-2.5 rounded-full" style={{ background: t.color }} />
                        {t.label}
                      </div>
                      <p className="m-0 mt-0.5 text-xs text-muted">{t.desc}</p>
                    </div>
                  </button>
                )
              })}
            </div>

            <div className="flex justify-between">
              <Button className="h-[52px] px-6" onClick={() => setStep(1)}>Geri</Button>
              <Button variant="primary" className="h-[52px] px-7 text-base" onClick={() => setStep(3)}>Devam et</Button>
            </div>
          </>
        )}

        {step === 3 && (
          <Card className="p-6">
            <form onSubmit={submit} className="flex flex-col gap-4">
              <h1 className="m-0 text-2xl font-bold">Yönetici hesabı</h1>
              <Field label="Kütüphane adı">
                <input className={inputClass} required value={form.libraryName} onChange={(e) => setForm({ ...form, libraryName: e.target.value })} />
              </Field>
              <Field label="Adın">
                <input className={inputClass} required autoComplete="name" value={form.adminName} onChange={(e) => setForm({ ...form, adminName: e.target.value })} />
              </Field>
              <Field label="E-posta">
                <input type="email" className={inputClass} required autoComplete="email" value={form.adminEmail} onChange={(e) => setForm({ ...form, adminEmail: e.target.value })} />
              </Field>
              <Field label="Şifre (en az 8 karakter)">
                <input type="password" className={inputClass} required minLength={8} autoComplete="new-password" value={form.adminPassword} onChange={(e) => setForm({ ...form, adminPassword: e.target.value })} />
              </Field>
              {setup.isError && (
                <div role="alert" className="text-sm text-warn">
                  {setup.error.message}
                  {fieldErrors.map((m) => <div key={m}>{m}</div>)}
                </div>
              )}
              <div className="flex justify-between">
                <Button onClick={() => setStep(2)}>Geri</Button>
                <Button type="submit" variant="primary" disabled={setup.isPending}>Kurulumu bitir</Button>
              </div>
            </form>
          </Card>
        )}
      </div>
    </div>
  )
}
