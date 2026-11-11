import { useRef, useState, type FormEvent } from 'react'
import { AlertCircle, ScanBarcode, X } from 'lucide-react'
import { ApiError } from '../api/client'
import { getBorrower, scan, useDeskRenew, useLend, useMarkLost, useReturn } from '../api/hooks'
import { HoldShelf } from '../components/HoldShelf'
import { FineList } from '../components/FineList'
import type { BorrowerSummary, CirculationError, ReturnedItem, ScanResult } from '../api/types'
import { Button, Card, PageTitle, Pill } from '../components/ui'

type Mode = 'lend' | 'return'
type ScannedCopy = NonNullable<ScanResult['copy']>

const dateFmt = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long' })

/**
 * Ödünç masası: tek büyük alan. Okutulan kod üye kartıysa üyeyi seçer, kitap barkoduysa sepete ekler.
 * Barkod okuyucular klavye gibi yazıp Enter'a bastığı için form gönderimiyle çalışır.
 */
export function Desk() {
  const [mode, setMode] = useState<Mode>('lend')
  const [code, setCode] = useState('')
  const [borrower, setBorrower] = useState<BorrowerSummary | null>(null)
  const [basket, setBasket] = useState<ScannedCopy[]>([])
  const [message, setMessage] = useState<string | null>(null)
  const [errors, setErrors] = useState<CirculationError[]>([])
  const [returned, setReturned] = useState<ReturnedItem[]>([])
  const input = useRef<HTMLInputElement>(null)
  const lend = useLend()
  const giveBack = useReturn()
  const renew = useDeskRenew()
  const lost = useMarkLost()

  const reset = () => {
    setBorrower(null)
    setBasket([])
    setErrors([])
    setMessage(null)
  }

  async function onScan(e: FormEvent) {
    e.preventDefault()
    const value = code.trim()
    if (!value) return
    setCode('')
    setMessage(null)
    try {
      const result = await scan(value)
      if (result.kind === 'borrower' && result.borrower) {
        setBorrower(result.borrower)
      } else if (result.copy) {
        const copy = result.copy
        if (!basket.some((b) => b.barcode === copy.barcode)) setBasket((b) => [...b, copy])
      }
    } catch (err) {
      setMessage(err instanceof ApiError ? err.message : 'Okutma başarısız.')
    } finally {
      input.current?.focus()
    }
  }

  async function complete() {
    setErrors([])
    const barcodes = basket.map((b) => b.barcode)
    try {
      if (mode === 'lend') {
        if (!borrower) return setMessage('Önce üye kartını okutun.')
        await lend.mutateAsync({ borrowerId: borrower.id, barcodes })
        setBorrower(await getBorrower(borrower.id))
        setBasket([])
        setMessage(`${barcodes.length} kitap ödünç verildi.`)
      } else {
        const res = await giveBack.mutateAsync({ barcodes })
        setReturned(res.returned)
        setErrors(res.errors)
        setBasket([])
        setMessage(`${res.returned.length} kitap iade alındı.`)
      }
    } catch (err) {
      if (err instanceof ApiError && Array.isArray(err.problem?.errors)) setErrors(err.problem.errors)
      else setMessage(err instanceof Error ? err.message : 'İşlem başarısız.')
    }
    input.current?.focus()
  }

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <PageTitle>Ödünç masası</PageTitle>
        <div role="tablist" aria-label="İşlem" className="flex rounded-xl bg-subtle p-1">
          {(['lend', 'return'] as const).map((m) => (
            <button
              key={m}
              type="button"
              role="tab"
              aria-selected={mode === m}
              onClick={() => { setMode(m); reset(); setReturned([]) }}
              className={`h-10 rounded-[9px] px-5 text-sm ${mode === m ? 'bg-surface font-semibold text-ink shadow-sm' : 'font-medium text-ink-2'}`}
            >
              {m === 'lend' ? 'Ödünç ver' : 'İade al'}
            </button>
          ))}
        </div>
      </div>

      <form onSubmit={onScan}>
        <label className="flex min-h-[72px] items-center gap-4 rounded-[14px] border-2 border-accent bg-surface px-5 shadow-[0_0_0_4px_var(--accent-soft)]">
          <ScanBarcode size={28} aria-hidden className="text-accent-ink" />
          <span className="sr-only">Barkod</span>
          <input
            ref={input}
            autoFocus
            value={code}
            onChange={(e) => setCode(e.target.value)}
            placeholder={mode === 'lend' ? 'Üye kartını veya kitap barkodunu okutun' : 'İade edilen kitabın barkodunu okutun'}
            className="min-w-0 flex-1 border-0 bg-transparent text-xl text-ink outline-none"
          />
        </label>
      </form>

      {message && <p role="status" className="m-0 text-sm text-ink-2">{message}</p>}

      <div className="flex flex-wrap items-start gap-5">
        {mode === 'lend' && (
          <Card className="flex flex-[1_1_300px] flex-col gap-4 p-5">
            <h2 className="m-0 text-xs font-semibold uppercase tracking-[.04em] text-muted">Üye</h2>
            {borrower ? (
              <>
                <div className="flex flex-col gap-0.5">
                  <span className="text-lg font-semibold">{borrower.displayName}</span>
                  <span className="text-sm text-muted">{[borrower.className, borrower.memberNo && `No ${borrower.memberNo}`].filter(Boolean).join(' · ')}</span>
                </div>
                <div className="flex gap-3">
                  <Stat label="itibar puanı" value={borrower.reputation} />
                  <Stat label="aktif ödünç" value={`${borrower.activeLoans} / ${borrower.maxActiveLoans}`} />
                  <Stat label="borç" value={`${borrower.outstandingFines} ₺`} />
                </div>
                {borrower.outstandingFines > 0 && (
                  <FineList borrowerId={borrower.id} onChange={async () => setBorrower(await getBorrower(borrower.id))} />
                )}
                {borrower.loans.length > 0 && (
                  <ul className="m-0 flex list-none flex-col gap-2 p-0 text-sm">
                    {borrower.loans.map((l) => (
                      <li key={l.id} className="flex items-center justify-between gap-3">
                        <span className="min-w-0 flex-1">{l.title}</span>
                        <span className={l.overdue ? 'font-semibold text-warn' : 'text-muted'}>
                          {l.overdue ? 'Gecikmiş' : `İade: ${dateFmt.format(new Date(l.dueAt))}`}
                        </span>
                        {!l.overdue && (
                          <button type="button" disabled={renew.isPending}
                            onClick={async () => {
                              try {
                                await renew.mutateAsync(l.id)
                                setBorrower(await getBorrower(borrower.id))
                                setMessage(`"${l.title}" yenilendi.`)
                              } catch (err) { setMessage(err instanceof Error ? err.message : 'Yenilenemedi.') }
                            }}
                            className="h-8 rounded-lg border border-line-strong px-2.5 text-xs font-medium text-ink hover:bg-subtle">Yenile</button>
                        )}
                        <button type="button" disabled={lost.isPending}
                          onClick={async () => {
                            if (!confirm(`"${l.title}" kayıp olarak işaretlensin mi? Ödünç kapanır; ayarlıysa kayıp ücreti yazılır.`)) return
                            try {
                              await lost.mutateAsync(l.id)
                              setBorrower(await getBorrower(borrower.id))
                              setMessage(`"${l.title}" kayıp olarak işaretlendi.`)
                            } catch (err) { setMessage(err instanceof Error ? err.message : 'İşaretlenemedi.') }
                          }}
                          className="h-8 rounded-lg border border-line-strong px-2.5 text-xs font-medium text-muted hover:bg-subtle">Kayıp</button>
                      </li>
                    ))}
                  </ul>
                )}
              </>
            ) : (
              <p className="m-0 text-sm text-muted">Üye kartını okutun ya da okul numarasını yazıp Enter'a basın.</p>
            )}
          </Card>
        )}

        <Card className="flex min-w-0 flex-[2_1_380px] flex-col">
          <div className="flex items-baseline justify-between px-5 pt-5 pb-3">
            <h2 className="m-0 text-lg font-semibold">Bu işlem</h2>
            <span className="text-[13px] text-muted">Okutulan her kitap buraya eklenir</span>
          </div>
          <ul className="m-0 list-none px-5 py-0">
            {basket.map((b) => (
              <li key={b.barcode} className="flex items-center gap-4 border-t border-line py-3.5">
                <span className="flex min-w-0 flex-1 flex-col">
                  <span className="font-serif text-[17px] font-semibold">{b.title}</span>
                  <span className="text-[13px] text-muted">{b.barcode}{b.location ? ` · Raf ${b.location}` : ''}</span>
                </span>
                {b.status === 'onHold' && mode === 'lend' && <Pill tone="accent">Ayırtılmış</Pill>}
                {b.status !== 'available' && b.status !== 'onHold' && mode === 'lend' && <Pill tone="warn">Rafta değil</Pill>}
                <button
                  type="button"
                  aria-label={`${b.title} listeden çıkar`}
                  onClick={() => setBasket((x) => x.filter((y) => y.barcode !== b.barcode))}
                  className="flex size-9 items-center justify-center rounded-lg text-muted hover:bg-subtle"
                >
                  <X size={18} aria-hidden />
                </button>
              </li>
            ))}
            {basket.length === 0 && <li className="border-t border-line py-6 text-sm text-muted">Henüz kitap okutulmadı.</li>}
          </ul>
          {errors.length > 0 && (
            <div className="mx-5 mb-4 flex items-start gap-3 rounded-[10px] bg-warn-soft px-4 py-3 text-sm text-warn-strong">
              <AlertCircle size={20} aria-hidden className="mt-px shrink-0" />
              <ul className="m-0 list-none p-0">
                {errors.map((er, i) => <li key={i}>{er.barcode ? `${er.barcode}: ` : ''}{er.message}</li>)}
              </ul>
            </div>
          )}
          {returned.length > 0 && (
            <ul className="mx-5 mb-4 list-none p-0 text-sm">
              {returned.map((r) => (
                <li key={r.barcode} className="flex flex-wrap justify-between gap-3 py-1">
                  <span>{r.title}{r.holdFor && <span className="ml-2"><Pill tone="accent">Ayırtma rafına: {r.holdFor}</Pill></span>}</span>
                  <span className={r.daysLate > 0 ? 'text-warn' : 'text-ok'}>
                    {r.daysLate > 0 ? `${r.daysLate} gün gecikme · ${r.fine} ₺ · ${r.reputationDelta} puan` : `Zamanında · +${r.reputationDelta} puan`}
                  </span>
                </li>
              ))}
            </ul>
          )}
          <div className="mt-auto flex flex-wrap justify-end gap-2.5 rounded-b-[14px] border-t border-line bg-bg px-5 py-4">
            <Button onClick={() => { reset(); setReturned([]) }}>Vazgeç</Button>
            <Button variant="primary" disabled={basket.length === 0 || lend.isPending || giveBack.isPending} onClick={complete}>
              {mode === 'lend' ? `Ödüncü tamamla · ${basket.length} kitap` : `İadeyi tamamla · ${basket.length} kitap`}
            </Button>
          </div>
        </Card>
      </div>

      <HoldShelf />
    </div>
  )
}

function Stat({ label, value }: { label: string; value: string | number }) {
  return (
    <div className="flex-1 rounded-[10px] bg-bg p-3">
      <div className="text-xl font-bold tabular-nums">{value}</div>
      <div className="text-xs text-muted">{label}</div>
    </div>
  )
}
