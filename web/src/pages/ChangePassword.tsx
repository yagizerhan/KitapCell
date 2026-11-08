import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import { useChangePassword } from '../api/hooks'
import { Button, Card, Field, inputClass } from '../components/ui'

/** Geçici şifreyle girenlere zorunlu: kendi şifresini belirlemeden uygulamaya geçemez. */
export function ChangePassword({ forced = false }: { forced?: boolean }) {
  const change = useChangePassword()
  const [form, setForm] = useState({ currentPassword: '', newPassword: '', repeat: '' })
  const mismatch = form.repeat.length > 0 && form.repeat !== form.newPassword

  async function submit(e: FormEvent) {
    e.preventDefault()
    if (mismatch) return
    await change.mutateAsync({ currentPassword: form.currentPassword, newPassword: form.newPassword })
  }

  const errors = change.error instanceof ApiError && change.error.problem?.errors && !Array.isArray(change.error.problem.errors)
    ? Object.values(change.error.problem.errors).flat()
    : change.error ? [change.error.message] : []

  return (
    <div className="flex min-h-[70vh] items-center justify-center">
      <Card className="w-full max-w-[420px] p-6">
        <form onSubmit={submit} className="flex flex-col gap-4">
          <div>
            <h1 className="m-0 text-2xl font-bold">Şifreni belirle</h1>
            {forced && <p className="m-0 mt-1.5 text-sm text-muted">Geçici şifreyle giriş yaptın. Devam etmek için kendi şifreni belirle.</p>}
          </div>
          <Field label="Mevcut (geçici) şifre">
            <input type="password" required autoComplete="current-password" className={inputClass} value={form.currentPassword} onChange={(e) => setForm({ ...form, currentPassword: e.target.value })} />
          </Field>
          <Field label="Yeni şifre (en az 8 karakter)">
            <input type="password" required minLength={8} autoComplete="new-password" className={inputClass} value={form.newPassword} onChange={(e) => setForm({ ...form, newPassword: e.target.value })} />
          </Field>
          <Field label="Yeni şifre (tekrar)">
            <input type="password" required autoComplete="new-password" className={inputClass} value={form.repeat} onChange={(e) => setForm({ ...form, repeat: e.target.value })} />
          </Field>
          {mismatch && <p className="m-0 text-sm text-warn">Şifreler aynı değil.</p>}
          {errors.map((m) => <p key={m} role="alert" className="m-0 text-sm text-warn">{m}</p>)}
          <Button type="submit" variant="primary" disabled={change.isPending || mismatch}>Kaydet</Button>
        </form>
      </Card>
    </div>
  )
}
