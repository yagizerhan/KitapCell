import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, qs, upload } from './client'
import { clearOfflineBooks } from '../lib/offlineBooks'
import type {
  Availability, BorrowerSummary, BrandingInfo, CategoryDto, CreateBookResult, ExternalNotificationInput, ExternalNotificationSettings,
  IsbnLookupResult, Me, NewBook, Paged,
  ReturnedItem, CirculationError, MemberDetail, MemberFilter, MemberRow, MemberUpdate, NewMember,
  ScanResult, SetupRequest, SetupStatus, TodayReport, WorkDetail, WorkListItem,
  FileInfo, ReadingItem, ReadingProgressDto, WorkUpdate, CopyUpdate, LibrarySettings, OverviewReport, OverdueRow, HoldDto, MyCirculation, MyBook, Goal, Review, BorrowerRow, OpenLoan, ReadingStatus,
  TagDto, SeriesDto, RelatedWorks, AuthorDetail, BookListSummary, BookListDetail, ListMembership, Annotation, AnnotationGroup,
  AnnotationKind, HighlightColor, ReadingStats, ImportRow, ImportResult, ReadThroughInput,
  NotificationPage, SocialSettings, ActivityDto, PersonRow, Profile,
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
    onSuccess: () => {
      qc.clear()
      void clearOfflineBooks()
    },
  })
}

export function useSetup() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: SetupRequest) => api.post<void>('/setup', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['setup'] }),
  })
}

export type WorkSort = 'new' | 'title' | 'author' | 'year' | 'rating' | 'series'

export interface WorkFilters { tagId?: number; seriesId?: number; authorId?: number }

const WORKS_PAGE = 48

/** Katalog: sayfa sayfa yüklenir ("daha fazla" / kaydırınca). */
export const useWorks = (q: string | undefined, availability: Availability, categoryId: number | undefined, sort: WorkSort, filters: WorkFilters = {}) =>
  useInfiniteQuery({
    queryKey: ['works', q, availability, categoryId, sort, filters.tagId, filters.seriesId, filters.authorId],
    initialPageParam: 1,
    queryFn: ({ pageParam }) =>
      api.get<Paged<WorkListItem>>(`/works${qs({ q, availability, categoryId, sort, ...filters, page: pageParam, pageSize: WORKS_PAGE })}`),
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
      qc.invalidateQueries({ queryKey: ['branding'] })
    },
  })
}

export const useBranding = () =>
  useQuery({ queryKey: ['branding'], queryFn: () => api.get<BrandingInfo>('/branding'), staleTime: 60_000 })

export function useUploadLogo() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (file: File) => upload('/settings/logo', file),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['branding'] })
      qc.invalidateQueries({ queryKey: ['me'] })
      qc.invalidateQueries({ queryKey: ['setup'] })
    },
  })
}

export function useDeleteLogo() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: () => api.del<void>('/settings/logo'),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['branding'] })
      qc.invalidateQueries({ queryKey: ['me'] })
      qc.invalidateQueries({ queryKey: ['setup'] })
    },
  })
}

export const useExternalNotifications = () =>
  useQuery({ queryKey: ['settings', 'notifications'], queryFn: () => api.get<ExternalNotificationSettings>('/settings/notifications') })

export function useSaveExternalNotifications() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: ExternalNotificationInput) => api.put<void>('/settings/notifications', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['settings', 'notifications'] }),
  })
}

export const useTestExternalNotification = () =>
  useMutation({
    mutationFn: (body: { channel: 'smtp' | 'webhook'; toEmail?: string }) => api.post<void>('/settings/notifications/test', body),
  })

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
      // Yenileme iade tarihini, kayıp işaretleme ödüncü değiştirir: ödünç listeleri ve raporlar da tazelensin.
      qc.invalidateQueries({ queryKey: ['loans'] })
      qc.invalidateQueries({ queryKey: ['reports'] })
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
export const useMarkLost = () => useCirculationMutation<number>((id) => api.post(`/loans/${id}/lost`))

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

export interface ShelfBody { workId: number; status: ReadingStatus; rating: number | null; review: string | null; isPrivate: boolean; hasSpoilers: boolean }

export const useSetShelf = () =>
  useShelfMutation<ShelfBody>(({ workId, ...body }) => api.put(`/me/books/${workId}`, body))

export const useReread = () => useShelfMutation<number>((workId) => api.post(`/me/books/${workId}/reread`))

export const useAddRead = () =>
  useShelfMutation<{ workId: number; body: ReadThroughInput }>(({ workId, body }) => api.post(`/me/books/${workId}/reads`, body))

export const useUpdateRead = () =>
  useShelfMutation<{ id: number; body: ReadThroughInput }>(({ id, body }) => api.put(`/me/reads/${id}`, body))

export const useDeleteRead = () => useShelfMutation<number>((id) => api.del(`/me/reads/${id}`))

export const useRemoveReview = (workId: number) => useShelfMutation<number>((userId) => api.del(`/works/${workId}/reviews/${userId}`))

// ── Seri, etiket, yazar, öneriler ───────────────────────────────────────────

export const useTags = () => useQuery({ queryKey: ['tags'], queryFn: () => api.get<TagDto[]>('/tags'), staleTime: 60_000 })

export const useSeries = () => useQuery({ queryKey: ['series'], queryFn: () => api.get<SeriesDto[]>('/series'), staleTime: 60_000 })

export const useRelated = (workId: number) =>
  useQuery({ queryKey: ['work', workId, 'related'], queryFn: () => api.get<RelatedWorks>(`/works/${workId}/related`) })

export const useAuthor = (id: number) => useQuery({ queryKey: ['author', id], queryFn: () => api.get<AuthorDetail>(`/authors/${id}`) })

export function useBulkUpdate() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { workIds: number[]; categoryId?: number | null; addTags?: string[]; removeTags?: string[]; series?: string | null; language?: string | null }) =>
      api.post<{ updated: number }>('/works/bulk', body),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['works'] })
      qc.invalidateQueries({ queryKey: ['work'] })
      qc.invalidateQueries({ queryKey: ['tags'] })
      qc.invalidateQueries({ queryKey: ['series'] })
    },
  })
}

// ── Listeler ────────────────────────────────────────────────────────────────

function useListMutation<TVars, TResult = unknown>(fn: (v: TVars) => Promise<TResult>) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: fn,
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['lists'] })
      qc.invalidateQueries({ queryKey: ['me', 'lists'] })
    },
  })
}

export const useMyLists = () => useQuery({ queryKey: ['me', 'lists'], queryFn: () => api.get<BookListSummary[]>('/me/lists') })

export const useListsContaining = (workId: number, enabled: boolean) =>
  useQuery({ queryKey: ['me', 'lists', 'containing', workId], queryFn: () => api.get<ListMembership[]>(`/me/lists${qs({ containing: workId })}`), enabled })

export const usePublicLists = () => useQuery({ queryKey: ['lists'], queryFn: () => api.get<BookListSummary[]>('/lists') })

export const useList = (id: number) => useQuery({ queryKey: ['lists', id], queryFn: () => api.get<BookListDetail>(`/lists/${id}`) })

export interface ListBody { name: string; description: string | null; isPublic: boolean }

export const useCreateList = () => useListMutation<ListBody, { id: number }>((body) => api.post<{ id: number }>('/me/lists', body))

export const useUpdateList = () => useListMutation<{ id: number; body: ListBody }>(({ id, body }) => api.put(`/me/lists/${id}`, body))

export const useDeleteList = () => useListMutation<number>((id) => api.del(`/me/lists/${id}`))

export const useAddToList = () => useListMutation<{ listId: number; workId: number }>(({ listId, workId }) => api.post(`/me/lists/${listId}/items`, { workId }))

export const useRemoveFromList = () =>
  useListMutation<{ listId: number; workId: number }>(({ listId, workId }) => api.del(`/me/lists/${listId}/items/${workId}`))

export const useReorderList = () =>
  useListMutation<{ listId: number; workIds: number[] }>(({ listId, workIds }) => api.put(`/me/lists/${listId}/order`, { workIds }))

// ── İstatistik, içe/dışa aktarma ────────────────────────────────────────────

export const useStats = (year: number | null) =>
  useQuery({ queryKey: ['me', 'stats', year], queryFn: () => api.get<ReadingStats>(`/me/stats${qs({ year: year ?? undefined })}`) })

export function useImportLibrary() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { rows: ImportRow[]; createMissing: boolean }) => api.post<ImportResult>('/me/import', body),
    onSuccess: () => qc.invalidateQueries(),
  })
}

// ── Okuyucu notları ─────────────────────────────────────────────────────────

export const useAnnotations = (fileId: number) =>
  useQuery({ queryKey: ['annotations', fileId], queryFn: () => api.get<Annotation[]>(`/files/${fileId}/annotations`) })

export const useMyAnnotations = (workId?: number) =>
  useQuery({ queryKey: ['annotations', 'mine', workId], queryFn: () => api.get<AnnotationGroup[]>(`/me/annotations${qs({ workId })}`) })

function useAnnotationMutation<TVars>(fn: (v: TVars) => Promise<unknown>) {
  const qc = useQueryClient()
  return useMutation({ mutationFn: fn, onSuccess: () => qc.invalidateQueries({ queryKey: ['annotations'] }) })
}

export interface AnnotationBody { kind: AnnotationKind; locator: string; text: string | null; note: string | null; color: HighlightColor | null; percent: number }

export const useAddAnnotation = (fileId: number) =>
  useAnnotationMutation<AnnotationBody>((body) => api.post<Annotation>(`/files/${fileId}/annotations`, body))

export const useUpdateAnnotation = () =>
  useAnnotationMutation<{ id: number; note: string | null; color: HighlightColor | null }>(({ id, ...body }) => api.patch(`/annotations/${id}`, body))

export const useDeleteAnnotation = () => useAnnotationMutation<number>((id) => api.del(`/annotations/${id}`))

export const useRemoveShelf = () => useShelfMutation<number>((workId) => api.del(`/me/books/${workId}`))

export const useGoal = () => useQuery({ queryKey: ['me', 'goal'], queryFn: () => api.get<Goal>('/me/goal') })

export const useSetGoal = () => useShelfMutation<{ year: number; target: number }>((body) => api.put('/me/goal', body))

export const useReviews = (workId: number) =>
  useQuery({ queryKey: ['reviews', workId], queryFn: () => api.get<Review[]>(`/works/${workId}/reviews`) })

export const searchBorrowers = (q: string) => api.get<BorrowerRow[]>(`/borrowers${qs({ q })}`)

export const createBorrower = (body: { displayName: string; phone: string | null }) => api.post<BorrowerRow>('/borrowers', body)

export const useDueLoans = () =>
  useQuery({
    queryKey: ['loans', 'due'],
    queryFn: () => api.get<{ overdueCount: number; overdue: OpenLoan[]; soonCount: number; soon: OpenLoan[] }>('/loans/due'),
  })

export const useOpenLoans = (enabled = true) =>
  useQuery({ queryKey: ['loans', 'open'], queryFn: () => api.get<OpenLoan[]>('/loans/open'), enabled })

// ── Bildirimler ve sosyal ───────────────────────────────────────────────────

export const useUnreadCount = (enabled = true) =>
  useQuery({
    queryKey: ['notifications', 'unread'], enabled, refetchInterval: 60_000, refetchOnWindowFocus: true,
    queryFn: () => api.get<{ count: number }>('/me/notifications/unread'),
  })

export const useNotifications = (enabled = true) =>
  useInfiniteQuery({
    queryKey: ['notifications', 'list'], enabled, initialPageParam: undefined as number | undefined,
    queryFn: ({ pageParam }) => api.get<NotificationPage>(`/me/notifications${qs({ before: pageParam, take: 30 })}`),
    getNextPageParam: (last) => (last.items.length === 30 ? last.items.at(-1)!.id : undefined),
  })

function useNotificationMutation<TVars>(fn: (v: TVars) => Promise<unknown>) {
  const qc = useQueryClient()
  return useMutation({ mutationFn: fn, onSuccess: () => qc.invalidateQueries({ queryKey: ['notifications'] }) })
}

export const useMarkRead = () => useNotificationMutation<number[] | null>((ids) => api.post('/me/notifications/read', { ids }))

export const useDeleteNotification = () => useNotificationMutation<number>((id) => api.del(`/me/notifications/${id}`))

export const useSocialSettings = () => useQuery({ queryKey: ['me', 'social'], queryFn: () => api.get<SocialSettings>('/me/social') })

export const useSaveSocialSettings = () => {
  const qc = useQueryClient()
  return useMutation({ mutationFn: (b: SocialSettings) => api.put('/me/social', b), onSuccess: () => qc.invalidateQueries({ queryKey: ['me', 'social'] }) })
}

export const useFeed = (scope: 'following' | 'all') =>
  useInfiniteQuery({
    queryKey: ['feed', scope], initialPageParam: undefined as number | undefined,
    queryFn: ({ pageParam }) => api.get<ActivityDto[]>(`/feed${qs({ scope, before: pageParam })}`),
    getNextPageParam: (last) => (last.length === 30 ? last.at(-1)!.id : undefined),
  })

function useSocialMutation<TVars>(fn: (v: TVars) => Promise<unknown>) {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: fn,
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['feed'] })
      qc.invalidateQueries({ queryKey: ['people'] })
    },
  })
}

export const useToggleLike = () => useSocialMutation<number>((id) => api.post(`/activities/${id}/like`))

export const useAddComment = () => useSocialMutation<{ id: number; text: string }>(({ id, text }) => api.post(`/activities/${id}/comments`, { text }))

export const useDeleteComment = () => useSocialMutation<number>((id) => api.del(`/comments/${id}`))

export const usePeople = (q: string) => useQuery({ queryKey: ['people', 'search', q], queryFn: () => api.get<PersonRow[]>(`/people${qs({ q: q || undefined })}`) })

export const useProfile = (id: number) => useQuery({ queryKey: ['people', id], queryFn: () => api.get<Profile>(`/people/${id}`) })

export const useFollow = () =>
  useSocialMutation<{ id: number; follow: boolean }>(({ id, follow }) => (follow ? api.post(`/people/${id}/follow`) : api.del(`/people/${id}/follow`)))
