import { useState } from 'react'
import { BellRing, Check, Mail, Send } from 'lucide-react'
import { ApiError } from '../../api/client'
import { useExternalNotifications, useMe, useSaveExternalNotifications, useTestExternalNotification } from '../../api/hooks'
import type { ExternalNotificationSettings, NotificationType } from '../../api/types'
import { Button, Card, Field, inputClass } from '../../components/ui'

const typeOptions: { type: NotificationType; label: string }[] = [
  { type: 'dueSoon', label: 'İade tarihi yaklaştı' },
  { type: 'overdue', label: 'İade tarihi geçti' },
  { type: 'holdReady', label: 'Ayırtılan kitap hazır' },
  { type: 'fineAdded', label: 'Gecikme cezası yazıldı' },
]

/** Ayarlar → Harici bildirim kanalları (opsiyonel SMTP e-posta ve Webhook). */
export function ExternalNotificationsSection() {
  const me = useMe()
  const allowed = !!me.data?.permissions.includes('settings.write')
  const q = useExternalNotifications()

  if (!allowed) return null
  if (q.isPending) return null
  if (q.isError || !q.data) return null
  return <ExternalNotificationsForm initial={q.data} />
}

function ExternalNotificationsForm({ initial }: { initial: ExternalNotificationSettings }) {
  const save = useSaveExternalNotifications()
  const test = useTestExternalNotification()
  const [form, setForm] = useState(initial)
  const [smtpPassword, setSmtpPassword] = useState('')
  const [clearSmtpPassword, setClearSmtpPassword] = useState(false)
  const [webhookSecret, setWebhookSecret] = useState('')
  const [clearWebhookSecret, setClearWebhookSecret] = useState(false)
  const [testEmail, setTestEmail] = useState('')
  const [saved, setSaved] = useState(false)
  const [testOk, setTestOk] = useState<string | null>(null)

  const toggleType = (t: NotificationType) => {
    setForm((f) => ({
      ...f,
      enabledTypes: f.enabledTypes.includes(t)
        ? f.enabledTypes.filter((x) => x !== t)
        : [...f.enabledTypes, t],
    }))
  }

  const errors = save.error instanceof ApiError && save.error.problem?.errors && !Array.isArray(save.error.problem.errors)
    ? Object.values(save.error.problem.errors).flat() : []

  const submit = (e: React.FormEvent) => {
    e.preventDefault()
    setSaved(false)
    save.mutate({
      smtpEnabled: form.smtpEnabled,
      smtpHost: form.smtpHost,
      smtpPort: form.smtpPort,
      smtpUseSsl: form.smtpUseSsl,
      smtpUser: form.smtpUser,
      smtpPassword: smtpPassword || null,
      clearSmtpPassword,
      smtpFromEmail: form.smtpFromEmail,
      smtpFromName: form.smtpFromName,
      webhookEnabled: form.webhookEnabled,
      webhookUrl: form.webhookUrl,
      webhookSecret: webhookSecret || null,
      clearWebhookSecret,
      enabledTypes: form.enabledTypes,
    }, {
      onSuccess: () => {
        setSaved(true)
        setSmtpPassword('')
        setClearSmtpPassword(false)
        setWebhookSecret('')
        setClearWebhookSecret(false)
      },
    })
  }

  const runTest = (channel: 'smtp' | 'webhook') => {
    setTestOk(null)
    test.mutate(
      { channel, toEmail: channel === 'smtp' ? testEmail : undefined },
      { onSuccess: () => setTestOk(channel === 'smtp' ? 'Deneme e-postası gönderildi.' : 'Deneme webhook bildirimi gönderildi.') },
    )
  }

  return (
    <Card className="flex flex-col gap-4 p-5">
      <div className="flex items-center gap-2">
        <BellRing size={18} aria-hidden className="text-accent-ink" />
        <h2 className="m-0 text-base font-semibold">Harici bildirim kanalları</h2>
      </div>
      <p className="m-0 text-sm text-muted">
        İsteğe bağlı: geciken kitaplar ve hazır ayırtmalar uygulama ziline ek olarak e-posta veya webhook (Discord, Telegram vb.) üzerinden iletilir. Parolalar sunucuda şifreli saklanır.
      </p>

      <form onSubmit={submit} className="flex flex-col gap-5">
        <div className="flex flex-col gap-2">
          <span className="text-[13px] font-medium text-ink-2">Hangi olaylar gönderilsin?</span>
          <div className="flex flex-wrap gap-3">
            {typeOptions.map((o) => (
              <label key={o.type} className="flex items-center gap-2 text-sm">
                <input type="checkbox" checked={form.enabledTypes.includes(o.type)} onChange={() => toggleType(o.type)} />
                {o.label}
              </label>
            ))}
          </div>
        </div>

        <div className="flex flex-col gap-3 rounded-xl border border-line p-4">
          <label className="flex items-center gap-2.5 text-sm font-semibold">
            <input type="checkbox" checked={form.smtpEnabled} onChange={(e) => setForm({ ...form, smtpEnabled: e.target.checked })} />
            <Mail size={16} aria-hidden />E-posta (SMTP)
          </label>
          <div className="grid grid-cols-[repeat(auto-fill,minmax(220px,1fr))] gap-3">
            <Field label="SMTP sunucusu">
              <input className={inputClass} placeholder="smtp.okul.edu.tr" value={form.smtpHost}
                onChange={(e) => setForm({ ...form, smtpHost: e.target.value })} />
            </Field>
            <Field label="Port">
              <input type="number" min={1} max={65535} className={inputClass} value={form.smtpPort}
                onChange={(e) => setForm({ ...form, smtpPort: Number(e.target.value) })} />
            </Field>
            <Field label="Gönderen e-posta">
              <input type="email" className={inputClass} placeholder="kutuphane@okul.edu.tr" value={form.smtpFromEmail ?? ''}
                onChange={(e) => setForm({ ...form, smtpFromEmail: e.target.value || null })} />
            </Field>
            <Field label="Gönderen adı">
              <input className={inputClass} placeholder="Okul Kütüphanesi" value={form.smtpFromName ?? ''}
                onChange={(e) => setForm({ ...form, smtpFromName: e.target.value || null })} />
            </Field>
            <Field label="Kullanıcı adı">
              <input className={inputClass} autoComplete="off" value={form.smtpUser ?? ''}
                onChange={(e) => setForm({ ...form, smtpUser: e.target.value || null })} />
            </Field>
            <Field label="SMTP parolası">
              <input type="password" className={inputClass} autoComplete="new-password"
                placeholder={initial.hasSmtpPassword && !clearSmtpPassword ? 'Kayıtlı (değiştirmek için yazın)' : ''}
                value={smtpPassword}
                onChange={(e) => { setSmtpPassword(e.target.value); if (e.target.value) setClearSmtpPassword(false) }} />
            </Field>
          </div>
          <div className="flex flex-wrap items-center gap-4">
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={form.smtpUseSsl} onChange={(e) => setForm({ ...form, smtpUseSsl: e.target.checked })} />
              SSL / STARTTLS kullan
            </label>
            {initial.hasSmtpPassword && (
              <label className="flex items-center gap-2 text-xs text-muted">
                <input type="checkbox" checked={clearSmtpPassword} onChange={(e) => { setClearSmtpPassword(e.target.checked); if (e.target.checked) setSmtpPassword('') }} />
                Kayıtlı parolayı sil
              </label>
            )}
          </div>
          <div className="flex flex-wrap items-center gap-2 border-t border-line pt-3">
            <input type="email" aria-label="Test alıcı e-posta" placeholder="Test alıcı e-postası (önce kaydedin)"
              value={testEmail} onChange={(e) => setTestEmail(e.target.value)} className={`${inputClass} h-9 flex-1 text-sm`} />
            <Button className="h-9 px-3 text-xs" disabled={test.isPending || !testEmail.includes('@')} onClick={() => runTest('smtp')}>
              <Send size={14} aria-hidden />Test e-postası gönder
            </Button>
          </div>
        </div>

        <div className="flex flex-col gap-3 rounded-xl border border-line p-4">
          <label className="flex items-center gap-2.5 text-sm font-semibold">
            <input type="checkbox" checked={form.webhookEnabled} onChange={(e) => setForm({ ...form, webhookEnabled: e.target.checked })} />
            Webhook (HTTPS)
          </label>
          <div className="grid grid-cols-[repeat(auto-fill,minmax(260px,1fr))] gap-3">
            <Field label="Webhook adresi">
              <input type="url" className={inputClass} placeholder="https://discord.com/api/webhooks/..." value={form.webhookUrl ?? ''}
                onChange={(e) => setForm({ ...form, webhookUrl: e.target.value || null })} />
            </Field>
            <Field label="İmza gizli anahtarı (isteğe bağlı)">
              <input type="password" className={inputClass} autoComplete="new-password"
                placeholder={initial.hasWebhookSecret && !clearWebhookSecret ? 'Kayıtlı (değiştirmek için yazın)' : 'X-KitapCell-Signature için'}
                value={webhookSecret}
                onChange={(e) => { setWebhookSecret(e.target.value); if (e.target.value) setClearWebhookSecret(false) }} />
            </Field>
          </div>
          <div className="flex flex-wrap items-center gap-3">
            {initial.hasWebhookSecret && (
              <label className="flex items-center gap-2 text-xs text-muted">
                <input type="checkbox" checked={clearWebhookSecret} onChange={(e) => { setClearWebhookSecret(e.target.checked); if (e.target.checked) setWebhookSecret('') }} />
                Kayıtlı gizli anahtarı sil
              </label>
            )}
            <Button className="ml-auto h-9 px-3 text-xs" disabled={test.isPending || !form.webhookUrl} onClick={() => runTest('webhook')}>
              <Send size={14} aria-hidden />Test webhook gönder
            </Button>
          </div>
        </div>

        {save.isError && (
          <div role="alert" className="text-sm text-warn">{save.error.message}{errors.map((m) => <div key={m}>{m}</div>)}</div>
        )}
        {test.isError && <p role="alert" className="m-0 text-sm text-warn">{test.error.message}</p>}
        {testOk && <p role="status" className="m-0 text-sm text-ok">{testOk}</p>}
        <div className="flex items-center gap-3">
          <Button type="submit" variant="primary" disabled={save.isPending}>Bildirim ayarlarını kaydet</Button>
          {saved && <span role="status" className="inline-flex items-center gap-1.5 text-sm text-ok"><Check size={16} aria-hidden />Kaydedildi</span>}
        </div>
      </form>
    </Card>
  )
}
