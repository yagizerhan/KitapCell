import { useEffect, useState, type FormEvent } from 'react'
import { Navigate, useNavigate } from '@tanstack/react-router'
import { useBranding, useLogin, useSetupStatus } from '../api/hooks'
import { BrandMark } from '../components/BrandMark'
import { applyAccent } from '../components/theme'
import { Button, Field, inputClass } from '../components/ui'

export function Login() {
  const setup = useSetupStatus()
  const branding = useBranding()
  const login = useLogin()
  const navigate = useNavigate()
  const [form, setForm] = useState({ login: '', password: '', remember: true })

  useEffect(() => {
    if (branding.data?.accent) applyAccent(branding.data.accent)
  }, [branding.data?.accent])

  if (setup.data && !setup.data.isConfigured) return <Navigate to="/kurulum" />

  async function submit(e: FormEvent) {
    e.preventDefault()
    try {
      await login.mutateAsync(form)
      await navigate({ to: '/' })
    } catch {
      // hata aşağıda gösteriliyor
    }
  }

  return (
    <div className="flex min-h-screen flex-wrap">
      <div className="flex flex-[1_1_420px] items-center justify-center px-6 py-12">
        <div className="flex w-full max-w-[380px] flex-col gap-6">
          <div className="flex items-center gap-3">
            <BrandMark hasLogo={branding.data?.hasLogo} logoStamp={branding.data?.logoStamp} size={40} />
            <span className="flex flex-col leading-tight">
              <span className="text-lg font-bold">KitapCell</span>
              <span className="text-[13px] text-muted">{branding.data?.libraryName ?? setup.data?.libraryName}</span>
            </span>
          </div>
          <div>
            <h1 className="m-0 text-[28px] font-bold">Giriş yap</h1>
            <p className="m-0 mt-1.5 text-[15px] text-muted">Üye numaran veya e-postanla.</p>
          </div>
          <form onSubmit={submit} className="flex flex-col gap-3.5">
            <Field label="Üye no veya e-posta">
              <input autoComplete="username" className={inputClass} value={form.login} onChange={(e) => setForm({ ...form, login: e.target.value })} required />
            </Field>
            <Field label="Şifre">
              <input type="password" autoComplete="current-password" className={inputClass} value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} required />
            </Field>
            <label className="flex items-center gap-2.5 text-sm text-ink-2">
              <input type="checkbox" className="size-[18px]" checked={form.remember} onChange={(e) => setForm({ ...form, remember: e.target.checked })} />
              Bu cihazda oturumum açık kalsın
            </label>
            {login.isError && <p role="alert" className="m-0 text-sm text-warn">{login.error.message}</p>}
            <Button type="submit" variant="primary" className="h-[50px] text-base" disabled={login.isPending}>Giriş yap</Button>
          </form>
        </div>
      </div>
      <aside className="flex flex-[1_1_420px] flex-col justify-end bg-hero px-12 py-14 text-[#E6E9EE]">
        <p className="m-0 max-w-[460px] font-serif text-[26px] font-semibold leading-snug">Kitabı rafta bul, telefondan oku, zamanında getir.</p>
      </aside>
    </div>
  )
}
