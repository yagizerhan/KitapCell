// Sunucudaki DTO'ların karşılığı. İleride /openapi/v1.json'dan otomatik üretilecek
// (openapi-typescript henüz TypeScript 7'yi desteklemiyor).

export type LibraryProfile = 'personal' | 'institution'
export type CopyStatus = 'available' | 'onLoan' | 'onHold' | 'lost' | 'damaged' | 'withdrawn'
export type FileFormat = 'epub' | 'pdf' | 'cbz' | 'fb2' | 'fbz' | 'mobi'
export type Availability = 'any' | 'available' | 'onLoan' | 'digital'

export interface SetupStatus {
  isConfigured: boolean
  profile: LibraryProfile | null
  libraryName: string | null
  accent?: string
  hasLogo?: boolean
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
  socialEnabled: boolean
  accent?: string
  hasLogo?: boolean
}

export interface BrandingInfo {
  libraryName: string
  accent: string
  hasLogo: boolean
  logoStamp: string | null
}

export interface ExternalNotificationSettings {
  smtpEnabled: boolean
  smtpHost: string
  smtpPort: number
  smtpUseSsl: boolean
  smtpUser: string | null
  hasSmtpPassword: boolean
  smtpFromEmail: string | null
  smtpFromName: string | null
  webhookEnabled: boolean
  webhookUrl: string | null
  hasWebhookSecret: boolean
  enabledTypes: NotificationType[]
}

export interface ExternalNotificationInput {
  smtpEnabled: boolean
  smtpHost: string
  smtpPort: number
  smtpUseSsl: boolean
  smtpUser: string | null
  smtpPassword?: string | null
  clearSmtpPassword?: boolean
  smtpFromEmail: string | null
  smtpFromName: string | null
  webhookEnabled: boolean
  webhookUrl: string | null
  webhookSecret?: string | null
  clearWebhookSecret?: boolean
  enabledTypes: NotificationType[]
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
  series?: string | null
  seriesIndex?: number | null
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
  me: { hold: HoldDto | null; loanDueAt: string | null; shelf: MyShelf | null } | null
  series: { id: number; name: string; index: number | null } | null
  tags: TagDto[]
  authorRefs: { id: number; name: string; role: 'author' | 'translator' | 'editor' | 'illustrator' }[]
}

export interface MyShelf {
  status: ReadingStatus
  /** 0,5–5 */
  rating: number | null
  review: string | null
  isPrivate: boolean
  hasSpoilers: boolean
  reads: ReadThrough[]
}

export type ReadFormat = 'paper' | 'ebook' | 'audio'

export interface ReadThrough {
  id: number
  startedAt: string | null
  finishedAt: string | null
  abandoned: boolean
  format: ReadFormat
  currentPage: number | null
}

export interface ReadThroughInput {
  startedAt: string | null
  finishedAt: string | null
  abandoned: boolean
  format: ReadFormat
  currentPage: number | null
}

export interface TagDto {
  id: number
  name: string
  workCount: number
}

export interface SeriesDto {
  id: number
  name: string
  workCount: number
}

export interface RelatedWorks {
  series: WorkListItem[]
  sameAuthor: WorkListItem[]
  readersAlsoRead: WorkListItem[]
}

export interface AuthorDetail {
  id: number
  name: string
  bio: string | null
  works: WorkListItem[]
}

export interface BookListSummary {
  id: number
  name: string
  description: string | null
  isPublic: boolean
  count: number
  owner: string
  isMine: boolean
  coverEditionIds: number[]
  updatedAt: string
}

export interface BookListDetail {
  id: number
  name: string
  description: string | null
  isPublic: boolean
  owner: string
  isMine: boolean
  works: WorkListItem[]
}

export interface ListMembership {
  id: number
  name: string
  isPublic: boolean
  count: number
  contains: boolean
}

export type AnnotationKind = 'bookmark' | 'highlight' | 'note'

export type HighlightColor = 'yellow' | 'green' | 'blue' | 'pink' | 'purple'

export interface Annotation {
  id: number
  fileId: number
  kind: AnnotationKind
  locator: string
  text: string | null
  note: string | null
  color: HighlightColor | null
  percent: number
  createdAt: string
  updatedAt: string
}

export interface AnnotationGroup {
  workId: number
  title: string
  authors: string[]
  coverEditionId: number | null
  items: Annotation[]
}

export interface CountItem {
  name: string
  count: number
  id: number | null
}

export interface ReadingStats {
  year: number | null
  years: number[]
  books: number
  pages: number
  avgRating: number | null
  rereads: number
  abandoned: number
  avgDaysToFinish: number | null
  months: { month: number; books: number; pages: number }[]
  categories: CountItem[]
  authors: CountItem[]
  ratings: CountItem[]
  formats: CountItem[]
  languages: CountItem[]
  longest: { workId: number; title: string; pages: number | null; coverEditionId: number | null } | null
  shortest: { workId: number; title: string; pages: number | null; coverEditionId: number | null } | null
  annotations: number
  readingMinutes: number
  streakDays: number
  longestStreak: number
  days: { date: string; minutes: number }[]
}

export interface ImportRow {
  title: string
  authors: string[]
  isbn: string | null
  status: ReadingStatus
  rating: number | null
  review: string | null
  startedAt: string | null
  finishedAt: string | null
  readCount: number
  lists: string[]
  publisher: string | null
  year: number | null
  pages: number | null
}

export interface ImportResult {
  matched: number
  created: number
  skipped: number
  skippedTitles: string[]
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
  series?: string | null
  seriesIndex?: number | null
  tags?: string[]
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
  series: string | null
  seriesIndex: number | null
  tags: string[]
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
  maxActiveHolds: number
  fineBlockThreshold: number
  lostFee: number
  minHoursForReputation: number
  timeZone: string
  /** 0 = pazar … 6 = cumartesi */
  closedWeekdays: number[]
  /** yyyy-MM-dd */
  holidays: string[]
}

export interface LibrarySettings {
  libraryName: string
  profile: LibraryProfile
  guestAccess: GuestAccess
  loanPolicy: LoanPolicy
  socialEnabled: boolean
  accent?: string
}

export type NotificationType =
  | 'dueSoon' | 'overdue' | 'holdReady' | 'fineAdded'
  | 'newFollower' | 'friendStarted' | 'friendFinished' | 'friendRated' | 'friendReviewed' | 'friendList' | 'activityLiked' | 'activityComment'
  | 'newInSeries' | 'newByAuthor' | 'wantedAvailable'

export interface NotificationDto {
  id: number
  type: NotificationType
  text: string
  link: string | null
  actorUserId: number | null
  workId: number | null
  coverEditionId: number | null
  createdAt: string
  read: boolean
}

export interface NotificationPage {
  items: NotificationDto[]
  unread: number
}

export interface SocialSettings {
  shareActivity: boolean
  muted: NotificationType[]
}

export type ActivityKind = 'started' | 'finished' | 'rated' | 'reviewed' | 'abandoned' | 'wantToRead' | 'listShared' | 'followed'

export interface ActivityComment {
  id: number
  userId: number
  userName: string
  text: string
  createdAt: string
  canDelete: boolean
}

export interface ActivityDto {
  id: number
  userId: number
  userName: string
  kind: ActivityKind
  workId: number | null
  title: string | null
  authors: string[]
  coverEditionId: number | null
  listId: number | null
  listName: string | null
  targetUserId: number | null
  targetName: string | null
  rating: number | null
  excerpt: string | null
  createdAt: string
  likes: number
  likedByMe: boolean
  comments: ActivityComment[]
}

export interface PersonRow {
  id: number
  name: string
  read: number
  followers: number
  following: boolean
  isMe: boolean
}

export interface Profile {
  id: number
  name: string
  isMe: boolean
  following: boolean
  followsYou: boolean
  followers: number
  followingCount: number
  readTotal: number
  readThisYear: number
  reading: WorkListItem[]
  lists: BookListSummary[]
  activity: ActivityDto[]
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
  pageCount: number | null
  currentPage: number | null
}

export interface Goal {
  year: number
  target: number | null
  read: number
}

export interface Review {
  userId: number
  userName: string
  rating: number | null
  review: string | null
  updatedAt: string
  hasSpoilers: boolean
  isMine: boolean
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
