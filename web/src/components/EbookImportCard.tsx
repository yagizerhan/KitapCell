import { useState } from 'react'
import { Link } from '@tanstack/react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { FileUp } from 'lucide-react'
import { ApiError, api, csrfHeader } from '../api/client'
import { useMe } from '../api/hooks'
import type { Problem } from '../api/types'
import { Card, Pill } from './ui'

interface Result {
  fileName: string
  status: 'created' | 'attached' | 'duplicate' | 'failed'
  workId: number | null
  title: string | null
  message: string | null
}

const statusText: Record<Result['status'], { label: string; tone: 'ok' | 'accent' | 'neutral' | 'warn' }> = {
  created: { label: 'Yeni kitap', tone: 'ok' },
  attached: { label: 'Var olana eklendi', tone: 'accent' },
  duplicate: { label: 'Zaten var', tone: 'neutral' },
  failed: { label: 'Eklenemedi', tone: 'warn' },
}

const BATCH = 10

/**
 * E-kitap dosyalarından kitap: ad, yazar, seri, konu ve kapak dosyanın içinden okunur.
 * Dosyalar 10'arlı gönderilir (tek istekte çok büyük gövde olmasın, ilerleme görünsün).
 */
export function EbookImportCard() {
  const me = useMe()
  const qc = useQueryClient()
  const folder = useQuery({
    queryKey: ['import-folder'], enabled: !!me.data?.permissions.includes('settings.write'),
    queryFn: () => api.get<{ folder: string }>('/files/import/folder'),
  })
  const [results, setResults] = useState<Result[]>([])
  const [progress, setProgress] = useState<{ done: number; total: number } | null>(null)
  const [error, setError] = useState<string | null>(null)

  const run = async (files: File[]) => {
    setResults([])
    setError(null)
    setProgress({ done: 0, total: files.length })
    try {
      for (let i = 0; i < files.length; i += BATCH) {
        const body = new FormData()
        for (const f of files.slice(i, i + BATCH)) body.append('files', f)
        const res = await fetch('/api/v1/files/import', { method: 'POST', credentials: 'same-origin', headers: csrfHeader, body })
        if (!res.ok) {
          let problem: Problem | null = null
          try { problem = (await res.json()) as Problem } catch { /* gövdesiz */ }
          throw new ApiError(res.status, problem)
        }
        const batch = (await res.json()) as Result[]
        setResults((r) => [...r, ...batch])
        setProgress({ done: Math.min(files.length, i + BATCH), total: files.length })
      }
      void qc.invalidateQueries({ queryKey: ['works'] })
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Yüklenemedi.')
    } finally {
      setProgress(null)
    }
  }

  return (
    <Card className="flex flex-col gap-3 px-6 py-5">
      <h2 className="m-0 text-base font-semibold">E-kitap dosyalarından ekle</h2>
      <p className="m-0 text-[13px] text-muted">
        EPUB, PDF, MOBI/AZW3, FB2 ya da CBZ seç; ad, yazar, seri, konu ve kapak dosyanın içinden okunur.
        Katalogda aynı kitap varsa dosya ona eklenir. PDF'lerde ad dosya adından alınır (“Yazar - Kitap Adı.pdf”).
      </p>
      <label className="inline-flex h-11 w-fit cursor-pointer items-center gap-2 rounded-[10px] border border-line-strong bg-surface px-4 text-sm font-medium text-ink hover:bg-subtle">
        <FileUp size={18} aria-hidden />{progress ? `Yükleniyor… ${progress.done} / ${progress.total}` : 'Dosyaları seç'}
        <input type="file" multiple className="sr-only" disabled={!!progress}
          accept=".epub,.pdf,.mobi,.azw3,.azw,.fb2,.fbz,.zip,.cbz"
          onChange={(e) => { const f = [...(e.target.files ?? [])]; e.target.value = ''; if (f.length) void run(f) }} />
      </label>
      {folder.data && (
        <p className="m-0 text-[13px] text-muted">
          Ya da dosyaları sunucudaki şu klasöre kopyala; dakikada bir kendiliğinden eklenir: <code className="select-all">{folder.data.folder}</code>
        </p>
      )}
      {error && <p role="alert" className="m-0 text-sm text-warn">{error}</p>}
      {results.length > 0 && (
        <ul className="m-0 flex list-none flex-col gap-1.5 p-0 text-sm">
          {results.map((r, i) => (
            <li key={i} className="flex flex-wrap items-center gap-2">
              <Pill tone={statusText[r.status].tone}>{statusText[r.status].label}</Pill>
              {r.workId ? <Link to="/kitap/$id" params={{ id: String(r.workId) }}>{r.title}</Link> : <span>{r.title ?? r.fileName}</span>}
              {r.message && <span className="text-xs text-muted">{r.message}</span>}
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}
