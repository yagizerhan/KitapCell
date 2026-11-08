import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, qs, upload } from './client'
import type {
  Availability, BorrowerSummary, CategoryDto, CreateBookResult, IsbnLookupResult, Me, NewBook, Paged,
  ReturnedItem, CirculationError, MemberDetail, MemberFilter, MemberRow, MemberUpdate, NewMember,
  ScanResult, SetupRequest, SetupStatus, TodayReport, WorkDetail, WorkListItem,
  FileInfo, ReadingItem, ReadingProgressDto,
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

export const useWorks = (q: string | undefined, availability: Availability, categoryId: number | undefined) =>
  useQuery({
    queryKey: ['works', q, availability, categoryId],
    queryFn: () => api.get<Paged<WorkListItem>>(`/works${qs({ q, availability, categoryId, pageSize: 96 })}`),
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
