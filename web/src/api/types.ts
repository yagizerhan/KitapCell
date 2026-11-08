// Sunucudaki DTO'ların karşılığı. İleride /openapi/v1.json'dan otomatik üretilecek
// (openapi-typescript henüz TypeScript 7'yi desteklemiyor).

export type LibraryProfile = 'personal' | 'institution'
export type CopyStatus = 'available' | 'onLoan' | 'onHold' | 'lost' | 'damaged' | 'withdrawn'
export type FileFormat = 'epub' | 'pdf'
export type Availability = 'any' | 'available' | 'onLoan' | 'digital'

export interface SetupStatus {
  isConfigured: boolean
  profile: LibraryProfile | null
  libraryName: string | null
}

export interface SetupRequest {
  profile: LibraryProfile
  libraryName: string
  adminName: string
  adminEmail: string
  adminPassword: string
}

export interface Me {
  id: number
  displayName: string
  role: string
  permissions: string[]
  className: string | null
  mustChangePassword: boolean
  profile: LibraryProfile
  libraryName: string
}

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

export interface WorkListItem {
  id: number
  title: string
  authors: string[]
  category: string
  year: number | null
  copiesTotal: number
  copiesAvailable: number
  hasDigital: boolean
  ratingAvg: number
  coverEditionId: number | null
}

export interface CopyDto {
  id: number
  barcode: string
  location: string | null
  status: CopyStatus
  dueAt: string | null
  overdue: boolean
  borrower: string | null
  note: string | null
}

export interface EditionDto {
  id: number
  isbn13: string | null
  publisher: string | null
  publishedYear: number | null
  pageCount: number | null
  hasCover: boolean
  copies: CopyDto[]
  files: { id: number; format: FileFormat; sizeBytes: number }[]
}

export interface WorkDetail {
  id: number
  title: string
  subtitle: string | null
  authors: string[]
  category: string
  description: string | null
  language: string
  year: number | null
  ratingAvg: number
  ratingCount: number
  editions: EditionDto[]
  categoryId: number
  holdsWaiting: number
  me: { hold: HoldDto | null; loanDueAt: string | null; shelf: { status: ReadingStatus; rating: number | null; review: string | null } | null } | null
}

export interface CategoryDto {
  id: number
  name: string
  icon: string
  workCount: number
}

export interface LoanDto {
  id: number
  barcode: string
  title: string
  loanedAt: string
  dueAt: string
  overdue: boolean
}

export interface BorrowerSummary {
  id: number
  displayName: string
  memberNo: string | null
  className: string | null
  reputation: number
  activeLoans: number
  maxActiveLoans: number
  outstandingFines: number
  loans: LoanDto[]
}

export interface ScanResult {
  kind: 'borrower' | 'copy'
  borrower: BorrowerSummary | null
  copy: { id: number; barcode: string; title: string; status: CopyStatus; location: string | null } | null
}

export interface CirculationError {
  problem: string
  message: string
  barcode: string | null
}

export interface ReturnedItem {
  barcode: string
  title: string
  daysLate: number
  fine: number
  reputationDelta: number
  holdFor: string | null
}

// ── Ayırtma ve yenileme ─────────────────────────────────────────────────────

export interface HoldDto {
  id: number
  workId: number
  title: string
  borrowerId: number
  borrower: string
  memberNo: string | null
  createdAt: string
  barcode: string | null
  readyAt: string | null
  expiresAt: string | null
  queuePosition: number
}

export interface MyLoan {
  id: number
  workId: number
  barcode: string
  title: string
  loanedAt: string
  dueAt: string
  overdue: boolean
  renewCount: number
  canRenew: boolean
  renewBlockedReason: string | null
}

export interface MyCirculation {
  borrowerId: number
  reputation: number
  maxActiveLoans: number
  outstandingFines: number
  loans: MyLoan[]
  holds: HoldDto[]
  history: { workId: number; title: string; loanedAt: string; returnedAt: string | null; daysLate: number }[]
}

export interface TodayReport {
  loanedToday: number
  returnedToday: number
  overdue: number
  onLoan: number
  dueToday: number
  copies: number
}

export interface BookMetadata {
  source: 'manual' | 'openLibrary' | 'googleBooks'
  isbn13: string
  title: string
  subtitle: string | null
  authors: string[]
  publisher: string | null
  publishedYear: number | null
  pageCount: number | null
  description: string | null
  language: string | null
  coverUrl: string | null
}

export interface IsbnLookupResult {
  isbn13: string
  existingWorkId: number | null
  existingTitle: string | null
  metadata: BookMetadata | null
}

export interface NewBook {
  title: string
  subtitle: string | null
  authors: string[]
  categoryId: number
  description: string | null
  language: string
  firstPublishedYear: number | null
  isbn: string | null
  publisher: string | null
  publishedYear: number | null
  pageCount: number | null
  copies: number
  location: string | null
  source: BookMetadata['source']
  coverUrl: string | null
}

export interface CreateBookResult {
  workId: number
  editionId: number
  barcodes: string[]
  addedToExisting: boolean
}

export type UserStatus = 'active' | 'pending' | 'disabled'
export type MemberFilter = 'all' | 'overdue' | 'pending' | 'disabled'

export interface MemberRow {
  id: number
  borrowerId: number
  displayName: string
  memberNo: string | null
  email: string | null
  className: string | null
  role: string
  status: UserStatus
  activeLoans: number
  overdueLoans: number
  reputation: number
}

export interface MemberDetail {
  id: number
  borrowerId: number
  displayName: string
  memberNo: string | null
  email: string | null
  className: string | null
  role: string
  status: UserStatus
  mustChangePassword: boolean
  extraPermissions: string[]
  permissions: string[]
  maxActiveLoansOverride: number | null
  createdAt: string
  lastLoginAt: string | null
  circulation: BorrowerSummary
}

export interface NewMember {
  displayName: string
  memberNo: string | null
  email: string | null
  className: string | null
  role: string
}

export interface MemberUpdate {
  displayName?: string
  className?: string
  role?: string
  status?: UserStatus
  extraPermissions?: string[]
  maxActiveLoans?: number
  clearMaxActiveLoans?: boolean
}

export interface Problem {
  title: string
  status: number
  detail?: string
  errors?: Record<string, string[]> | CirculationError[]
}

// ── Okuma ───────────────────────────────────────────────────────────────────

export interface FileInfo {
  id: number
  format: FileFormat
  sizeBytes: number
  workId: number
  title: string
  authors: string[]
}

export interface ReadingProgressDto {
  locator: string
  percent: number
  updatedAt: string
  deviceLabel: string | null
}

export interface ReadingItem {
  fileId: number
  format: FileFormat
  workId: number
  title: string
  authors: string[]
  editionId: number
  hasCover: boolean
  percent: number
  updatedAt: string
}

// ── Katalog düzenleme ───────────────────────────────────────────────────────

export interface WorkUpdate {
  title: string
  subtitle: string | null
  authors: string[]
  categoryId: number
  description: string | null
  language: string
  firstPublishedYear: number | null
  editionId: number
  isbn: string | null
  publisher: string | null
  publishedYear: number | null
  pageCount: number | null
}

export interface CopyUpdate {
  location: string | null
  status: CopyStatus
  note: string | null
}

// ── Ayarlar ─────────────────────────────────────────────────────────────────

export type GuestAccess = 'none' | 'catalog' | 'read'

export interface LoanPolicy {
  loanDays: number
  maxActiveLoans: number
  blockWhenOverdue: boolean
  finePerDay: number
  graceDays: number
  onTimeReputation: number
  lateReputation: number
  baseReputation: number
  minReputation: number
  maxReputation: number
  maxRenewals: number
  holdDays: number
}

export interface LibrarySettings {
  libraryName: string
  profile: LibraryProfile
  guestAccess: GuestAccess
  loanPolicy: LoanPolicy
}

// ── Raporlar ────────────────────────────────────────────────────────────────

export interface OverviewReport {
  days: number
  totals: { works: number; copies: number; members: number; digitalFiles: number; onLoan: number; overdue: number; outstandingFines: number }
  byDay: { date: string; loans: number; returns: number }[]
  topWorks: { workId: number; title: string; count: number }[]
  topBorrowers: { borrowerId: number; name: string; className: string | null; count: number }[]
  byCategory: { name: string; works: number; loans: number }[]
}

export interface OverdueRow {
  loanId: number
  barcode: string
  workId: number
  title: string
  borrowerId: number
  borrower: string
  memberNo: string | null
  className: string | null
  email: string | null
  loanedAt: string
  dueAt: string
  daysLate: number
}

// ── Kitaplığım ──────────────────────────────────────────────────────────────

export type ReadingStatus = 'wantToRead' | 'reading' | 'read' | 'abandoned'

export interface MyBook {
  workId: number
  title: string
  authors: string[]
  coverEditionId: number | null
  status: ReadingStatus
  rating: number | null
  review: string | null
  startedAt: string | null
  finishedAt: string | null
  updatedAt: string
}

export interface Goal {
  year: number
  target: number | null
  read: number
}

export interface Review {
  userName: string
  rating: number | null
  review: string | null
  updatedAt: string
}

export interface BorrowerRow {
  id: number
  displayName: string
  phone: string | null
  memberNo: string | null
  isMember: boolean
  activeLoans: number
}

export interface OpenLoan {
  loanId: number
  barcode: string
  workId: number
  title: string
  borrowerId: number
  borrower: string
  phone: string | null
  loanedAt: string
  dueAt: string
  overdue: boolean
}
