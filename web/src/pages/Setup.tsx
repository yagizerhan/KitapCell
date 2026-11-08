import { useState, type FormEvent } from 'react'
import { Navigate, useNavigate } from '@tanstack/react-router'
import { Building2, Check, Home } from 'lucide-react'
import { ApiError } from '../api/client'
import { useSetup, useSetupStatus } from '../api/hooks'
import type { LibraryProfile } from '../api/types'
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

/** İlk kurulum: varsayılan şifreli admin yok, yönetici hesabını kullanıcı oluşturur. */
export function Setup() {
  const status = useSetupStatus()
  const setup = useSetup()
  const navigate = useNavigate()
  const [step, setStep] = useState<1 | 2>(1)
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
        <p className="m-0 text-sm text-muted">Adım {step} / 2</p>
        {step === 1 ? (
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
        ) : (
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
                <Button onClick={() => setStep(1)}>Geri</Button>
                <Button type="submit" variant="primary" disabled={setup.isPending}>Kurulumu bitir</Button>
              </div>
            </form>
          </Card>
        )}
      </div>
    </div>
  )
}
