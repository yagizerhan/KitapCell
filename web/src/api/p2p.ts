import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from './client'
import type { ReadingStatus } from './types'

export type P2pPermissionsValue = string | number

export function hasP2pPerm(perms: P2pPermissionsValue, flag: 'viewCatalog' | 'downloadFiles' | 'postSocial' | 'manageBooks' | 'admin'): boolean {
  const bitMap: Record<typeof flag, number> = {
    viewCatalog: 1,
    downloadFiles: 2,
    postSocial: 4,
    manageBooks: 8,
    admin: 16,
  }
  if (typeof perms === 'number') return (perms & bitMap[flag]) !== 0
  const tokens = perms.toLowerCase().split(',').map((s) => s.trim())
  if (tokens.includes('fulladmin')) return true
  if (tokens.includes('contributor')) return flag !== 'admin'
  if (tokens.includes('socialreader')) return flag === 'viewCatalog' || flag === 'downloadFiles' || flag === 'postSocial'
  if (tokens.includes('socialonly')) return flag === 'viewCatalog' || flag === 'postSocial'
  if (tokens.includes('reader')) return flag === 'viewCatalog' || flag === 'downloadFiles'
  return tokens.includes(flag.toLowerCase())
}

export function p2pPermLabels(perms: P2pPermissionsValue): string[] {
  const out: string[] = []
  if (hasP2pPerm(perms, 'viewCatalog')) out.push('Katalog')
  if (hasP2pPerm(perms, 'downloadFiles')) out.push('Dosya indir')
  if (hasP2pPerm(perms, 'postSocial')) out.push('Sosyal')
  if (hasP2pPerm(perms, 'manageBooks')) out.push('Kitap ekle')
  if (hasP2pPerm(perms, 'admin')) out.push('Yönetici')
  return out
}

export interface P2pProfile {
  publicKey: string
  fingerprint: string
  displayName: string
  bio: string | null
  shareSocialByDefault: boolean
  nodeId: string
}

export interface SharedSpaceSummary {
  id: number
  name: string
  description: string | null
  topicHash: string
  myPermissions: P2pPermissionsValue
  isAdmin: boolean
  keepAllFilesOffline: boolean
  syncMySocial: boolean
  syncCovers: boolean
  bookCount: number
  downloadedBookCount: number
  memberCount: number
  socialCount: number
  peerCount: number
  relayCount: number
  createdAt: string
  lastSyncedAt: string | null
}

export interface SharedSpaceBook {
  id: number
  bookUid: string
  title: string
  subtitle: string | null
  authors: string
  isbn: string | null
  description: string | null
  categoryName: string | null
  seriesName: string | null
  seriesIndex: number | null
  language: string
  publishedYear: number | null
  hasFile: boolean
  fileSha256: string | null
  fileName: string | null
  fileFormat: string | null
  fileSizeBytes: number | null
  coverSha256: string | null
  hasLocalCover: boolean
  localWorkId: number | null
  localDigitalFileId: number | null
  isDownloaded: boolean
  sourcePeerName: string | null
  updatedAt: string
}

export interface SharedSpaceMember {
  id: number
  userPublicKey: string
  fingerprint: string
  displayName: string
  bio: string | null
  permissions: P2pPermissionsValue
  lastSeenAt: string
}

export interface SharedSpaceSocial {
  id: number
  entryUid: string
  userPublicKey: string
  userDisplayName: string
  bookTitle: string
  bookAuthors: string
  bookIsbn: string | null
  sharedBookUid: string | null
  status: ReadingStatus
  rating: number | null
  review: string | null
  hasSpoilers: boolean
  updatedAt: string
}

export interface SpacePeer {
  id: number
  nodeId: string
  displayName: string | null
  endpointUrl: string
  isLan: boolean
  lastSeenAt: string
  lastSyncAt: string | null
  lastError: string | null
  knownBookCount: number
}

export interface SpaceInvite {
  id: number
  label: string
  permissions: P2pPermissionsValue
  code: string
  createdAt: string
  expiresAt: string | null
  revokedAt: string | null
}

export interface SharedSpaceDetail {
  id: number
  name: string
  description: string | null
  spaceKey: string
  topicHash: string
  myPermissions: P2pPermissionsValue
  isAdmin: boolean
  keepAllFilesOffline: boolean
  syncMySocial: boolean
  syncCovers: boolean
  relayUrls: string[]
  connectedRelays: number
  createdAt: string
  lastSyncedAt: string | null
  books: SharedSpaceBook[]
  members: SharedSpaceMember[]
  socialEntries: SharedSpaceSocial[]
  peers: SpacePeer[]
  invites: SpaceInvite[]
}

export const p2pCoverUrl = (spaceId: number, sha256: string) => `/api/v1/p2p/spaces/${spaceId}/covers/${sha256}`

export interface SyncSummary {
  peersContacted: number
  peersSucceeded: number
  booksTotal: number
  socialTotal: number
  lastError: string | null
}

export interface DownloadFileResult {
  bookId: number
  workId: number
  digitalFileId: number
  fileName: string
  sizeBytes: number
}

export interface DownloadAllResult {
  downloaded: number
  alreadyLocal: number
  failed: number
}

export const useP2pProfile = () =>
  useQuery({ queryKey: ['p2p', 'profile'], queryFn: () => api.get<P2pProfile>('/p2p/profile') })

export function useUpdateP2pProfile() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { displayName: string; bio: string | null; shareSocialByDefault: boolean }) =>
      api.put<P2pProfile>('/p2p/profile', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export const useP2pSpaces = () =>
  useQuery({ queryKey: ['p2p', 'spaces'], queryFn: () => api.get<SharedSpaceSummary[]>('/p2p/spaces') })

export const useP2pSpace = (id: number | null) =>
  useQuery({
    queryKey: ['p2p', 'space', id],
    queryFn: () => api.get<SharedSpaceDetail>(`/p2p/spaces/${id}`),
    enabled: id !== null,
  })

export function useCreateP2pSpace() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { name: string; description?: string | null; syncMySocial?: boolean; keepAllFilesOffline?: boolean; syncCovers?: boolean; relayUrls?: string[] | null }) =>
      api.post<SharedSpaceSummary>('/p2p/spaces', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useJoinP2pSpace() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (body: { inviteCode: string; peerUrl?: string | null; downloadCovers?: boolean }) =>
      api.post<SharedSpaceDetail>('/p2p/spaces/join', body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useUpdateP2pSpace() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ id, ...body }: { id: number; name?: string; description?: string | null; keepAllFilesOffline?: boolean; syncMySocial?: boolean; syncCovers?: boolean; relayUrls?: string[] }) =>
      api.patch<void>(`/p2p/spaces/${id}`, body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useDeleteP2pSpace() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => api.del<void>(`/p2p/spaces/${id}`),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useCreateP2pInvite() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ spaceId, ...body }: {
      spaceId: number
      label: string
      viewCatalog: boolean
      downloadFiles: boolean
      postSocial: boolean
      manageBooks: boolean
      admin: boolean
      expiresInDays?: number | null
      publicEndpointUrl?: string | null
      relayUrls?: string[] | null
    }) => api.post<SpaceInvite>(`/p2p/spaces/${spaceId}/invites`, body),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useRevokeP2pInvite() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ spaceId, inviteId }: { spaceId: number; inviteId: number }) =>
      api.del<void>(`/p2p/spaces/${spaceId}/invites/${inviteId}`),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useAddP2pPeer() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ spaceId, endpointUrl, displayName }: { spaceId: number; endpointUrl: string; displayName?: string | null }) =>
      api.post<SpacePeer>(`/p2p/spaces/${spaceId}/peers`, { endpointUrl, displayName }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useSyncP2pSpace() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (spaceId: number) => api.post<SyncSummary>(`/p2p/spaces/${spaceId}/sync`),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function usePublishWorkToSpace() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ spaceId, workId, includeFile }: { spaceId: number; workId: number; includeFile: boolean }) =>
      api.post<SharedSpaceBook>(`/p2p/spaces/${spaceId}/publish-work`, { workId, includeFile }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['p2p'] }),
  })
}

export function useDownloadSpaceBook() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ spaceId, bookId }: { spaceId: number; bookId: number }) =>
      api.post<DownloadFileResult>(`/p2p/spaces/${spaceId}/books/${bookId}/download`),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['p2p'] })
      void qc.invalidateQueries({ queryKey: ['works'] })
    },
  })
}

export function useDownloadAllSpaceBooks() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (spaceId: number) => api.post<DownloadAllResult>(`/p2p/spaces/${spaceId}/download-all`),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['p2p'] })
      void qc.invalidateQueries({ queryKey: ['works'] })
    },
  })
}
