import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, qs, upload } from './client'
import type {
  Availability, BorrowerSummary, CategoryDto, CreateBookResult, IsbnLookupResult, Me, NewBook, Paged,
  ReturnedItem, CirculationError, MemberDetail, MemberFilter, MemberRow, MemberUpdate, NewMember,
  ScanResult, SetupRequest, SetupStatus, TodayReport, WorkDetail, WorkListItem,
  FileInfo, ReadingItem, ReadingProgressDto, WorkUpdate, CopyUpdate, LibrarySettings, OverviewReport, OverdueRow, HoldDto, MyCirculation, MyBook, Goal, Review, BorrowerRow, OpenLoan, ReadingStatus,
} from './types'

export const useSetupStatus = () =>
  useQuery({ queryKey: ['setup'], queryFn: () => api.get<SetupStatus>('/setup/status'), staleTime: 60_000 })

export const useMe = () =>
  useQuery({ queryKey: ['me'], queryFn: () => api.get<Me>('/auth/me'), retry: false, staleTime: 60_000 })

export function useLogin() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { login: string; password: string; remember: boolean }) => api.post<void>('/auth/login', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['me'] }),
  })
}

export function useLogout() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: () => api.post<void>('/auth/logout'),
    onSuccess: () => qc.clear(),
  })
}

export function useSetup() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: SetupRequest) => api.post<void>('/setup', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['setup'] }),
  })
}

export type WorkSort = 'new' | 'title' | 'author' | 'year' | 'rating'

const WORKS_PAGE = 48

/** Katalog: sayfa sayfa yüklenir ("daha fazla" / kaydırınca). */
export const useWorks = (q: string | undefined, availability: Availability, categoryId: number | undefined, sort: WorkSort) =>
  useInfiniteQuery({
    queryKey: ['works', q, availability, categoryId, sort],
    initialPageParam: 1,
    queryFn: ({ pageParam }) =>
      api.get<Paged<WorkListItem>>(`/works${qs({ q, availability, categoryId, sort, page: pageParam, pageSize: WORKS_PAGE })}`),
    getNextPageParam: (last) => (last.page * last.pageSize < last.total ? last.page + 1 : undefined),
    placeholderData: (prev) => prev,
  })

export const useWork = (id: number) =>
  useQuery({ queryKey: ['work', id], queryFn: () => api.get<WorkDetail>(`/works/${id}`) })

export const useCategories = () =>
  useQuery({ queryKey: ['categories'], queryFn: () => api.get<CategoryDto[]>('/categories'), staleTime: 300_000 })

export const useToday = () =>
  useQuery({ queryKey: ['today'], queryFn: () => api.get<TodayReport>('/reports/today'), refetchInterval: 30_000 })

export const lookupIsbn = (isbn: string) =>
  api.get<IsbnLookupResult>(`/lookup/isbn/${encodeURIComponent(isbn)}`)

export function useCreateBook() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: NewBook) => api.post<CreateBookResult>('/works', body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['works'] })
      qc.invalidateQueries({ queryKey: ['categories'] })
    },
  })
}

export function useUploadCover(workId: number) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ editionId, file }: { editionId: number; file: File }) => upload(`/editions/${editionId}/cover`, file),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['work', workId] })
      qc.invalidateQueries({ queryKey: ['works'] })
    },
  })
}

export const scan = (code: string) => api.get<ScanResult>(`/desk/scan/${encodeURIComponent(code)}`)

export const getBorrower = (id: number) => api.get<BorrowerSummary>(`/borrowers/${id}`)

export function useLend() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { borrowerId: number; barcodes: string[] }) => api.post<unknown>('/loans', body),
    onSuccess: () => qc.invalidateQueries(),
  })
}

export function useReturn() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { barcodes: string[] }) =>
      api.post<{ returned: ReturnedItem[]; errors: CirculationError[] }>('/loans/return', body),
    onSuccess: () => qc.invalidateQueries(),
  })
}

// ── Üyeler ──────────────────────────────────────────────────────────────────

export const useMembers = (q: string | undefined, filter: MemberFilter) =>
  useQuery({
    queryKey: ['members', q, filter],
    queryFn: () => api.get<Paged<MemberRow>>(`/members${qs({ q, filter, pageSize: 200 })}`),
    placeholderData: (prev) => prev,
  })

export const useMember = (id: number | null) =>
  useQuery({
    queryKey: ['member', id],
    queryFn: () => api.get<MemberDetail>(`/members/${id}`),
    enabled: id !== null,
  })

export function useCreateMember() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: NewMember) => api.post<{ id: number; borrowerId: number; temporaryPassword: string }>('/members', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['members'] }),
  })
}

export function useUpdateMember(id: number) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: MemberUpdate) => api.patch<void>(`/members/${id}`, body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['members'] })
      qc.invalidateQueries({ queryKey: ['member', id] })
    },
  })
}

export const resetMemberPassword = (id: number) =>
  api.post<{ temporaryPassword: string }>(`/members/${id}/reset-password`)

export function useChangePassword() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { currentPassword: string; newPassword: string }) => api.put<void>('/me/password', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['me'] }),
  })
}

// ── Okuma ───────────────────────────────────────────────────────────────────

export const useFileInfo = (id: number) =>
  useQuery({ queryKey: ['file', id], queryFn: () => api.get<FileInfo>(`/files/${id}`) })

export const getProgress = (id: number) => api.get<ReadingProgressDto | undefined>(`/files/${id}/progress`)

export const useMyReading = (enabled = true) =>
  useQuery({ queryKey: ['me', 'reading'], queryFn: () => api.get<ReadingItem[]>('/me/reading'), enabled })

export function useUploadFile(workId: number) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ editionId, file }: { editionId: number; file: File }) => upload(`/editions/${editionId}/files`, file),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['work', workId] })
      qc.invalidateQueries({ queryKey: ['works'] })
    },
  })
}

export function useDeleteFile(workId: number) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (fileId: number) => api.del<void>(`/files/${fileId}`),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['work', workId] })
      qc.invalidateQueries({ queryKey: ['works'] })
    },
  })
}

// ── Katalog düzenleme ───────────────────────────────────────────────────────

function useCatalogMutation<TVars>(workId: number | null, fn: (v: TVars) => Promise<unknown>) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: fn,
    onSuccess: () => {
      if (workId !== null) qc.invalidateQueries({ queryKey: ['work', workId] })
      qc.invalidateQueries({ queryKey: ['works'] })
      qc.invalidateQueries({ queryKey: ['categories'] })
    },
  })
}

export const useUpdateWork = (workId: number) =>
  useCatalogMutation<WorkUpdate>(workId, (body) => api.put<void>(`/works/${workId}`, body))

export const useDeleteWork = (workId: number) =>
  useCatalogMutation<void>(workId, () => api.del<void>(`/works/${workId}`))

export const useAddCopies = (workId: number) =>
  useCatalogMutation<{ editionId: number; count: number; location: string | null }>(workId,
    ({ editionId, ...body }) => api.post<{ barcodes: string[] }>(`/editions/${editionId}/copies`, body))

export const useUpdateCopy = (workId: number) =>
  useCatalogMutation<{ id: number } & CopyUpdate>(workId, ({ id, ...body }) => api.patch<void>(`/copies/${id}`, body))

export const useDeleteCopy = (workId: number) =>
  useCatalogMutation<number>(workId, (id) => api.del<{ deleted: boolean }>(`/copies/${id}`))

export const useCreateCategory = () =>
  useCatalogMutation<{ name: string; icon?: string }>(null, (body) => api.post<CategoryDto>('/categories', body))

export const useUpdateCategory = () =>
  useCatalogMutation<{ id: number; name: string; icon?: string; sortOrder?: number }>(null,
    ({ id, ...body }) => api.patch<void>(`/categories/${id}`, body))

export const useDeleteCategory = () =>
  useCatalogMutation<number>(null, (id) => api.del<void>(`/categories/${id}`))

// ── Ayarlar ─────────────────────────────────────────────────────────────────

export const useSettings = () =>
  useQuery({ queryKey: ['settings'], queryFn: () => api.get<LibrarySettings>('/settings') })

export function useSaveSettings() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: LibrarySettings) => api.put<void>('/settings', body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['settings'] })
      qc.invalidateQueries({ queryKey: ['me'] })
      qc.invalidateQueries({ queryKey: ['setup'] })
    },
  })
}

// ── Raporlar ────────────────────────────────────────────────────────────────

export const useOverview = (days: number) =>
  useQuery({ queryKey: ['reports', 'overview', days], queryFn: () => api.get<OverviewReport>(`/reports/overview${qs({ days })}`), placeholderData: (p) => p })

export const useOverdue = () =>
  useQuery({ queryKey: ['reports', 'overdue'], queryFn: () => api.get<OverdueRow[]>('/reports/overdue') })

// ── Ayırtma ve yenileme ─────────────────────────────────────────────────────

function useCirculationMutation<TVars>(fn: (v: TVars) => Promise<unknown>) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: fn,
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['me', 'circulation'] })
      qc.invalidateQueries({ queryKey: ['holds'] })
      qc.invalidateQueries({ queryKey: ['work'] })
      qc.invalidateQueries({ queryKey: ['works'] })
    },
  })
}

export const useMyCirculation = (enabled = true) =>
  useQuery({ queryKey: ['me', 'circulation'], queryFn: () => api.get<MyCirculation>('/me/circulation'), enabled, retry: false })

export const useRenewMine = () => useCirculationMutation<number>((id) => api.post(`/me/loans/${id}/renew`))
export const usePlaceMyHold = () => useCirculationMutation<number>((workId) => api.post('/me/holds', { workId }))
export const useCancelMyHold = () => useCirculationMutation<number>((id) => api.del(`/me/holds/${id}`))

export const useHolds = () => useQuery({ queryKey: ['holds'], queryFn: () => api.get<HoldDto[]>('/holds'), refetchInterval: 60_000 })
export const useCancelHold = () => useCirculationMutation<number>((id) => api.del(`/holds/${id}`))
export const useDeskRenew = () => useCirculationMutation<number>((id) => api.post(`/loans/${id}/renew`))

// ── Kitaplığım ──────────────────────────────────────────────────────────────

function useShelfMutation<TVars>(fn: (v: TVars) => Promise<unknown>) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: fn,
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['me', 'books'] })
      qc.invalidateQueries({ queryKey: ['me', 'goal'] })
      qc.invalidateQueries({ queryKey: ['work'] })
      qc.invalidateQueries({ queryKey: ['reviews'] })
    },
  })
}

export const useMyBooks = () => useQuery({ queryKey: ['me', 'books'], queryFn: () => api.get<MyBook[]>('/me/books') })

export const useSetShelf = () =>
  useShelfMutation<{ workId: number; status: ReadingStatus; rating: number | null; review: string | null }>(
    ({ workId, ...body }) => api.put(`/me/books/${workId}`, body))

export const useRemoveShelf = () => useShelfMutation<number>((workId) => api.del(`/me/books/${workId}`))

export const useGoal = () => useQuery({ queryKey: ['me', 'goal'], queryFn: () => api.get<Goal>('/me/goal') })

export const useSetGoal = () => useShelfMutation<{ year: number; target: number }>((body) => api.put('/me/goal', body))

export const useReviews = (workId: number) =>
  useQuery({ queryKey: ['reviews', workId], queryFn: () => api.get<Review[]>(`/works/${workId}/reviews`) })

export const searchBorrowers = (q: string) => api.get<BorrowerRow[]>(`/borrowers${qs({ q })}`)

export const createBorrower = (body: { displayName: string; phone: string | null }) => api.post<BorrowerRow>('/borrowers', body)

export const useOpenLoans = (enabled = true) =>
  useQuery({ queryKey: ['loans', 'open'], queryFn: () => api.get<OpenLoan[]>('/loans/open'), enabled })
