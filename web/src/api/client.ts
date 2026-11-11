import type { Problem } from './types'

export class ApiError extends Error {
  readonly status: number
  readonly problem: Problem | null

  constructor(status: number, problem: Problem | null) {
    super(problem?.title ?? `İstek başarısız (${status})`)
    this.status = status
    this.problem = problem
  }
}

/**
 * Değiştiren her API isteğinde gönderilir. Başka bir site bu özel başlığı CORS ön kontrolü olmadan
 * ekleyemez; sunucu başlıksız POST/PUT/PATCH/DELETE isteğini reddeder (CSRF koruması).
 */
export const csrfHeader = { 'X-KitapCell': '1' } as const

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
  const res = await fetch(`/api/v1${path}`, {
    method,
    credentials: 'same-origin',
    headers: body === undefined ? csrfHeader : { ...csrfHeader, 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  })

  if (!res.ok) {
    let problem: Problem | null = null
    try {
      problem = (await res.json()) as Problem
    } catch {
      // gövdesiz hata
    }
    throw new ApiError(res.status, problem)
  }

  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}

export async function upload(path: string, file: File): Promise<void> {
  const body = new FormData()
  body.append('file', file)
  const res = await fetch(`/api/v1${path}`, { method: 'POST', credentials: 'same-origin', headers: csrfHeader, body })
  if (!res.ok) {
    let problem: Problem | null = null
    try { problem = (await res.json()) as Problem } catch { /* gövdesiz */ }
    throw new ApiError(res.status, problem)
  }
}

/** Kapak adresi; listelerde küçük resim (genişlik 160 / 320 / 640'a yuvarlanır). */
export const coverUrl = (editionId: number, width: 160 | 320 | 640 = 320) => `/api/v1/editions/${editionId}/cover?w=${width}`

export const api = {
  get: <T>(path: string) => request<T>('GET', path),
  post: <T>(path: string, body?: unknown) => request<T>('POST', path, body ?? {}),
  put: <T>(path: string, body: unknown) => request<T>('PUT', path, body),
  patch: <T>(path: string, body: unknown) => request<T>('PATCH', path, body),
  del: <T>(path: string) => request<T>('DELETE', path),
}

export function qs(params: Record<string, string | number | undefined | null>): string {
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== null && v !== '') p.set(k, String(v))
  const s = p.toString()
  return s ? `?${s}` : ''
}
