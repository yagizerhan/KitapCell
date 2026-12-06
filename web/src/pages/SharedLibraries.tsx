import { useMemo, useState } from 'react'
import { Link } from '@tanstack/react-router'
import {
  BookOpen, Check, Copy, Download, Globe, KeyRound, MessageSquare, Plus, RefreshCw,
  Share2, Shield, Trash2, Upload, UserCircle2, Users, Wifi,
} from 'lucide-react'
import {
  hasP2pPerm, p2pCoverUrl, p2pPermLabels, useAddP2pPeer, useCreateP2pInvite, useCreateP2pSpace,
  useDeleteP2pSpace, useDownloadAllSpaceBooks, useDownloadSpaceBook, useJoinP2pSpace,
  useP2pProfile, useP2pSpace, useP2pSpaces, usePublishWorkToSpace, useRevokeP2pInvite,
  useSyncP2pSpace, useUpdateP2pProfile, useUpdateP2pSpace,
} from '../api/p2p'
import { useWorks } from '../api/hooks'
import { BookCover, Button, Card, Field, inputClass, PageTitle, Pill } from '../components/ui'

function formatBytes(bytes: number | null): string {
  if (!bytes) return ''
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

const statusTr: Record<string, string> = {
  wantToRead: 'Okuyacağım',
  reading: 'Okuyorum',
  read: 'Okudum',
  abandoned: 'Bıraktım',
}

export function SharedLibraries() {
  const profile = useP2pProfile()
  const updateProfile = useUpdateP2pProfile()
  const spaces = useP2pSpaces()
  const createSpace = useCreateP2pSpace()
  const joinSpace = useJoinP2pSpace()
  const [selectedId, setSelectedId] = useState<number | null>(null)

  const activeId = selectedId ?? spaces.data?.[0]?.id ?? null
  const detail = useP2pSpace(activeId)

  // Profil düzenleme
  const [editProfile, setEditProfile] = useState(false)
  const [profName, setProfName] = useState('')
  const [profBio, setProfBio] = useState('')
  const [profAutoSocial, setProfAutoSocial] = useState(true)

  // Ağ oluştur / katıl
  const [mode, setMode] = useState<'none' | 'create' | 'join'>('none')
  const [newName, setNewName] = useState('')
  const [newDesc, setNewDesc] = useState('')
  const [newRelay, setNewRelay] = useState('')
  const [joinCode, setJoinCode] = useState('')
  const [joinPeer, setJoinPeer] = useState('')
  const [joinDownloadCovers, setJoinDownloadCovers] = useState(true)
  const [banner, setBanner] = useState<string | null>(null)

  const openProfileEdit = () => {
    if (!profile.data) return
    setProfName(profile.data.displayName)
    setProfBio(profile.data.bio ?? '')
    setProfAutoSocial(profile.data.shareSocialByDefault)
    setEditProfile(true)
  }

  return (
    <div className="mx-auto flex max-w-6xl flex-col gap-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <PageTitle sub="Merkezi sunucu olmadan ortak anahtarla kütüphane paylaşın; kitap listesi ve sosyal yorumlar anında eşitlenir, e-kitaplar isteğe bağlı indirilir.">
          Ortak Kütüphaneler (P2P)
        </PageTitle>
        <div className="flex flex-wrap gap-2">
          <Button variant="secondary" onClick={() => setMode(mode === 'join' ? 'none' : 'join')}>
            <KeyRound size={16} /> Kodla katıl
          </Button>
          <Button variant="primary" onClick={() => setMode(mode === 'create' ? 'none' : 'create')}>
            <Plus size={16} /> Yeni ağ oluştur
          </Button>
        </div>
      </div>

      {banner && (
        <div className="rounded-xl border border-line bg-accent-soft px-4 py-3 text-sm text-accent-ink">
          {banner}
        </div>
      )}

      {/* Taşınabilir Sosyal Profil Kartı */}
      {profile.data && (
        <Card className="p-4">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex items-center gap-3">
              <span className="flex size-10 items-center justify-center rounded-full bg-accent-soft text-accent-ink">
                <UserCircle2 size={22} />
              </span>
              <div>
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-semibold">{profile.data.displayName}</span>
                  <span className="rounded bg-subtle px-2 py-0.5 font-mono text-xs text-muted">{profile.data.fingerprint}</span>
                  <Pill tone={profile.data.shareSocialByDefault ? 'ok' : 'neutral'}>
                    {profile.data.shareSocialByDefault ? 'Sosyal kayıtlar otomatik eşitlenir' : 'Sosyal paylaşım kapalı'}
                  </Pill>
                </div>
                <p className="mt-0.5 text-xs text-muted">
                  {profile.data.bio || 'Taşınabilir okur kimliğiniz cihazınızda saklanır; katıldığınız ortak kütüphanelerde dosya paylaşmadan da puan ve yorumlarınızla görünürsünüz.'}
                </p>
              </div>
            </div>
            <Button variant="ghost" onClick={openProfileEdit}>Profili düzenle</Button>
          </div>

          {editProfile && (
            <form
              className="mt-4 grid gap-3 border-t border-line pt-4 md:grid-cols-2"
              onSubmit={(e) => {
                e.preventDefault()
                updateProfile.mutate(
                  { displayName: profName, bio: profBio || null, shareSocialByDefault: profAutoSocial },
                  { onSuccess: () => { setEditProfile(false); setBanner('Taşınabilir profil güncellendi.') } },
                )
              }}
            >
              <Field label="Görünen ad">
                <input className={inputClass} value={profName} onChange={(e) => setProfName(e.target.value)} required />
              </Field>
              <Field label="Kısa biyografi">
                <input className={inputClass} value={profBio} onChange={(e) => setProfBio(e.target.value)} placeholder="Örn. Bilim kurgu ve tarih okuru" />
              </Field>
              <label className="flex items-center gap-2 text-sm text-ink-2 md:col-span-2">
                <input type="checkbox" checked={profAutoSocial} onChange={(e) => setProfAutoSocial(e.target.checked)} />
                Katıldığım ortak kütüphanelerde okuma durumumu, puan ve yorumlarımı otomatik paylaş (dosya paylaşımı gerektirmez)
              </label>
              <div className="flex gap-2 md:col-span-2">
                <Button type="submit" variant="primary" disabled={updateProfile.isPending}>Kaydet</Button>
                <Button variant="ghost" onClick={() => setEditProfile(false)}>Vazgeç</Button>
              </div>
            </form>
          )}
        </Card>
      )}

      {/* Yeni Ağ Oluşturma Formu */}
      {mode === 'create' && (
        <Card className="p-5">
          <h2 className="m-0 text-base font-semibold">Yeni P2P Ortak Kütüphane Ağı Oluştur</h2>
          <p className="mt-1 text-sm text-muted">
            Yönetici anahtarı yalnızca bu cihazda saklanır. Oluşturduktan sonra okuyucu, sosyal üye veya yönetici izinli davet kodları üretebilirsiniz.
          </p>
          <form
            className="mt-4 grid gap-3 md:grid-cols-2"
            onSubmit={(e) => {
              e.preventDefault()
              const relays = newRelay.trim() ? [newRelay.trim()] : null
              createSpace.mutate(
                { name: newName, description: newDesc || null, relayUrls: relays },
                {
                  onSuccess: (created) => {
                    setSelectedId(created.id)
                    setNewName('')
                    setNewDesc('')
                    setNewRelay('')
                    setMode('none')
                    setBanner(`"${created.name}" ortak kütüphanesi oluşturuldu. Artık davet kodu üretebilirsiniz.`)
                  },
                },
              )
            }}
          >
            <Field label="Ağ adı">
              <input className={inputClass} value={newName} onChange={(e) => setNewName(e.target.value)} placeholder="Örn. 11-B Okuma Kulübü veya Ev Kütüphanemiz" required />
            </Field>
            <Field label="Açıklama (isteğe bağlı)">
              <input className={inputClass} value={newDesc} onChange={(e) => setNewDesc(e.target.value)} placeholder="Ortak katalog ve okuma notları" />
            </Field>
            <Field label="CGNAT Relay adresi (isteğe bağlı — farklı ev ağları için)">
              <input className={inputClass} value={newRelay} onChange={(e) => setNewRelay(e.target.value)} placeholder="https://relay.ornek.workers.dev veya başka bir KitapCell sunucusu" />
            </Field>
            <div className="flex gap-2 md:col-span-2">
              <Button type="submit" variant="primary" disabled={createSpace.isPending}>Oluştur</Button>
              <Button variant="ghost" onClick={() => setMode('none')}>İptal</Button>
            </div>
          </form>
        </Card>
      )}

      {/* Kodla Katıl Formu */}
      {mode === 'join' && (
        <Card className="p-5">
          <h2 className="m-0 text-base font-semibold">Davet Koduyla Ortak Kütüphaneye Katıl</h2>
          <p className="mt-1 text-sm text-muted">
            Yöneticiden aldığınız <code className="font-mono text-xs">KCP2P-1-…</code> kodunu yapıştırın. Aynı Wi-Fi'deyseniz eşler otomatik bulunur; farklı ağdaysanız eş adresini de ekleyebilirsiniz.
          </p>
          <form
            className="mt-4 grid gap-3"
            onSubmit={(e) => {
              e.preventDefault()
              joinSpace.mutate(
                { inviteCode: joinCode, peerUrl: joinPeer || null, downloadCovers: joinDownloadCovers },
                {
                  onSuccess: (joined) => {
                    setSelectedId(joined.id)
                    setJoinCode('')
                    setJoinPeer('')
                    setMode('none')
                    setBanner(`"${joined.name}" kütüphanesine katıldınız (${joined.books.length} kitap eşitlendi).`)
                  },
                  onError: (err) => setBanner(err.message),
                },
              )
            }}
          >
            <Field label="Davet kodu">
              <textarea
                rows={3}
                className="rounded-[10px] border border-line-strong bg-surface p-3 font-mono text-xs text-ink outline-none focus:border-accent"
                value={joinCode}
                onChange={(e) => setJoinCode(e.target.value)}
                placeholder="KCP2P-1-..."
                required
              />
            </Field>
            <label className="flex items-center gap-2 text-sm text-ink-2">
              <input type="checkbox" checked={joinDownloadCovers} onChange={(e) => setJoinDownloadCovers(e.target.checked)} />
              Kapak küçük resimlerini de indir (kütüphane çok büyükse veri tasarrufu için kapatabilirsiniz)
            </label>
            <Field label="İlk eş adresi (isteğe bağlı — davet kodunda zaten varsa boş bırakabilirsiniz)">
              <input className={inputClass} value={joinPeer} onChange={(e) => setJoinPeer(e.target.value)} placeholder="http://192.168.1.25:5000" />
            </Field>
            <div className="flex gap-2">
              <Button type="submit" variant="primary" disabled={joinSpace.isPending}>Katıl ve eşitle</Button>
              <Button variant="ghost" onClick={() => setMode('none')}>İptal</Button>
            </div>
          </form>
        </Card>
      )}

      {/* Ana İçerik: Sol Ağ Listesi + Sağ Seçili Ağ Detayı */}
      <div className="grid gap-6 lg:grid-cols-[280px_1fr]">
        <div className="flex flex-col gap-2">
          <h2 className="m-0 px-1 text-xs font-semibold uppercase tracking-wider text-muted">Bağlı Ağlarım</h2>
          {spaces.data?.length === 0 && (
            <Card className="p-4 text-sm text-muted">
              Henüz bir ortak kütüphane ağı yok. Yukarıdan yeni bir ağ oluşturun ya da davet koduyla katılın.
            </Card>
          )}
          {spaces.data?.map((s) => {
            const active = s.id === activeId
            return (
              <button
                key={s.id}
                type="button"
                onClick={() => setSelectedId(s.id)}
                className={`flex flex-col gap-1 rounded-[14px] border p-3.5 text-left transition ${
                  active ? 'border-accent bg-accent-soft/60' : 'border-line bg-surface hover:bg-subtle'
                }`}
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="truncate font-semibold text-ink">{s.name}</span>
                  {s.isAdmin && <Pill tone="accent" dot={false}>Yönetici</Pill>}
                </div>
                <div className="flex flex-wrap gap-x-3 gap-y-1 text-xs text-muted">
                  <span>{s.bookCount} kitap</span>
                  <span>{s.memberCount} üye</span>
                  <span>{s.socialCount} yorum</span>
                  <span>{s.peerCount} eş</span>
                </div>
              </button>
            )
          })}
        </div>

        <div>
          {detail.data ? (
            <SpaceDetailPanel
              space={detail.data}
              onBanner={setBanner}
              onDeleted={() => setSelectedId(null)}
            />
          ) : (
            <Card className="flex min-h-[260px] flex-col items-center justify-center gap-2 p-8 text-center text-muted">
              <Globe size={32} className="opacity-50" />
              <p className="m-0 text-sm">Soldan bir ortak kütüphane seçin veya yeni bir ağ oluşturun.</p>
            </Card>
          )}
        </div>
      </div>
    </div>
  )
}

function SpaceDetailPanel({
  space,
  onBanner,
  onDeleted,
}: {
  space: NonNullable<ReturnType<typeof useP2pSpace>['data']>
  onBanner: (msg: string) => void
  onDeleted: () => void
}) {
  const [tab, setTab] = useState<'catalog' | 'social' | 'invites' | 'peers'>('catalog')
  const [query, setQuery] = useState('')
  const [showPublish, setShowPublish] = useState(false)
  const [includeFile, setIncludeFile] = useState(true)
  const [copiedId, setCopiedId] = useState<number | null>(null)

  const sync = useSyncP2pSpace()
  const updateSpace = useUpdateP2pSpace()
  const deleteSpace = useDeleteP2pSpace()
  const publishWork = usePublishWorkToSpace()
  const downloadBook = useDownloadSpaceBook()
  const downloadAll = useDownloadAllSpaceBooks()
  const createInvite = useCreateP2pInvite()
  const revokeInvite = useRevokeP2pInvite()
  const addPeer = useAddP2pPeer()
  const localWorks = useWorks(undefined, 'any', undefined, 'new')

  // Davet formu
  const [invLabel, setInvLabel] = useState('Okuyucu Daveti')
  const [invView, setInvView] = useState(true)
  const [invDownload, setInvDownload] = useState(true)
  const [invSocial, setInvSocial] = useState(true)
  const [invManage, setInvManage] = useState(false)
  const [invAdmin, setInvAdmin] = useState(false)
  const [invDays, setInvDays] = useState('')
  const [invEndpoint, setInvEndpoint] = useState('')

  // Eş ekleme & CGNAT relay
  const [peerUrl, setPeerUrl] = useState('')
  const [peerName, setPeerName] = useState('')
  const [relayInput, setRelayInput] = useState('')

  const canDownload = hasP2pPerm(space.myPermissions, 'downloadFiles')
  const canManage = hasP2pPerm(space.myPermissions, 'manageBooks')

  const filteredBooks = useMemo(() => {
    const q = query.trim().toLowerCase()
    if (!q) return space.books
    return space.books.filter((b) =>
      b.title.toLowerCase().includes(q)
      || b.authors.toLowerCase().includes(q)
      || (b.seriesName ?? '').toLowerCase().includes(q)
      || (b.isbn ?? '').toLowerCase().includes(q))
  }, [space.books, query])

  const localWorkItems = localWorks.data?.pages.flatMap((p) => p.items) ?? []

  return (
    <div className="flex flex-col gap-4">
      <Card className="p-5">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="m-0 text-xl font-bold">{space.name}</h2>
              {space.connectedRelays > 0 && <Pill tone="ok">CGNAT tüneli bağlı</Pill>}
              {p2pPermLabels(space.myPermissions).map((lbl) => (
                <Pill key={lbl} tone="neutral" dot={false}>{lbl}</Pill>
              ))}
            </div>
            {space.description && <p className="mt-1 text-sm text-muted">{space.description}</p>}
            <p className="mt-1 text-xs text-muted">
              Son eşitleme: {space.lastSyncedAt ? new Date(space.lastSyncedAt).toLocaleString('tr-TR') : 'Henüz yapılmadı'}
            </p>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              variant="secondary"
              disabled={sync.isPending}
              onClick={() => sync.mutate(space.id, {
                onSuccess: (res) => onBanner(`Eşitleme tamamlandı: ${res.peersSucceeded}/${res.peersContacted} eş, ${res.booksTotal} kitap, ${res.socialTotal} sosyal kayıt.`),
              })}
            >
              <RefreshCw size={15} className={sync.isPending ? 'animate-spin' : ''} /> Şimdi eşitle
            </Button>
            {canDownload && (
              <Button
                variant="secondary"
                disabled={downloadAll.isPending}
                onClick={() => downloadAll.mutate(space.id, {
                  onSuccess: (r) => onBanner(`Toplu indirme: ${r.downloaded} indirildi, ${r.alreadyLocal} zaten yerel, ${r.failed} indirilemedi.`),
                })}
              >
                <Download size={15} /> Hepsini indir
              </Button>
            )}
          </div>
        </div>

        {/* Hızlı Ağ Ayarları */}
        <div className="mt-4 flex flex-wrap gap-4 border-t border-line pt-3 text-sm text-ink-2">
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={space.syncCovers}
              onChange={(e) => updateSpace.mutate({ id: space.id, syncCovers: e.target.checked })}
            />
            Kapak küçük resimlerini indir
          </label>
          {canDownload && (
            <label className="flex items-center gap-2">
              <input
                type="checkbox"
                checked={space.keepAllFilesOffline}
                onChange={(e) => updateSpace.mutate({ id: space.id, keepAllFilesOffline: e.target.checked })}
              />
              Tüm e-kitapları otomatik çevrimdışı tut (ağ yedeği / seed)
            </label>
          )}
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              checked={space.syncMySocial}
              onChange={(e) => updateSpace.mutate({ id: space.id, syncMySocial: e.target.checked })}
            />
            Okuma durumumu, puan ve yorumlarımı bu ağla eşitle
          </label>
        </div>

        {/* Sekmeler */}
        <div className="mt-4 flex flex-wrap gap-1 border-t border-line pt-3">
          {([
            ['catalog', `Katalog (${space.books.length})`, BookOpen],
            ['social', `Sosyal & Üyeler (${space.socialEntries.length})`, MessageSquare],
            ...(space.isAdmin ? [['invites', `Davet Kodları (${space.invites.length})`, Shield] as const] : []),
            ['peers', `Eşler (${space.peers.length})`, Wifi],
          ] as const).map(([key, label, Icon]) => (
            <button
              key={key}
              type="button"
              onClick={() => setTab(key)}
              className={`inline-flex items-center gap-1.5 rounded-lg px-3 py-2 text-sm font-medium transition ${
                tab === key ? 'bg-accent-soft text-accent-ink' : 'text-ink-2 hover:bg-subtle'
              }`}
            >
              <Icon size={15} /> {label}
            </button>
          ))}
        </div>
      </Card>

      {/* SEKME 1: KATALOG */}
      {tab === 'catalog' && (
        <Card className="p-5">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <input
              className={`${inputClass} h-10 flex-1 min-w-[200px]`}
              placeholder="Ortak katalogda ara (başlık, yazar, seri, ISBN)…"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
            />
            {canManage && (
              <Button variant="primary" onClick={() => setShowPublish((v) => !v)}>
                <Upload size={15} /> Kütüphanemden kitap paylaş
              </Button>
            )}
          </div>

          {showPublish && canManage && (
            <div className="mt-4 rounded-xl border border-line bg-subtle/50 p-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="text-sm font-semibold">Yerel kataloğunuzdan paylaşılacak kitabı seçin</span>
                <label className="flex items-center gap-2 text-xs text-ink-2">
                  <input type="checkbox" checked={includeFile} onChange={(e) => setIncludeFile(e.target.checked)} />
                  Varsa e-kitap dosyasını da eşlerle paylaş (işaretsizse yalnızca kitap bilgisi paylaşılır)
                </label>
              </div>
              <div className="mt-3 grid max-h-60 gap-2 overflow-y-auto sm:grid-cols-2">
                {localWorkItems.map((w) => (
                  <div key={w.id} className="flex items-center justify-between gap-2 rounded-lg border border-line bg-surface px-3 py-2">
                    <div className="min-w-0">
                      <div className="truncate text-sm font-medium">{w.title}</div>
                      <div className="truncate text-xs text-muted">{w.authors.join(', ')}</div>
                    </div>
                    <Button
                      variant="secondary"
                      className="h-8 px-3 text-xs"
                      disabled={publishWork.isPending}
                      onClick={() => publishWork.mutate(
                        { spaceId: space.id, workId: w.id, includeFile },
                        { onSuccess: () => onBanner(`"${w.title}" ortak kütüphaneye eklendi.`) },
                      )}
                    >
                      <Share2 size={13} /> Paylaş
                    </Button>
                  </div>
                ))}
                {localWorkItems.length === 0 && (
                  <p className="text-xs text-muted">Yerel kataloğunuzda henüz kitap yok.</p>
                )}
              </div>
            </div>
          )}

          <div className="mt-4 flex flex-col divide-y divide-line">
            {filteredBooks.length === 0 && (
              <p className="py-6 text-center text-sm text-muted">Bu ortak kütüphanede henüz kitap görünmüyor.</p>
            )}
            {filteredBooks.map((b) => (
              <div key={b.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
                <div className="flex min-w-0 flex-1 items-center gap-3">
                  <div className="w-11 shrink-0">
                    <BookCover
                      size="sm"
                      title={b.title}
                      author={b.authors}
                      src={b.hasLocalCover && b.coverSha256 ? p2pCoverUrl(space.id, b.coverSha256) : null}
                    />
                  </div>
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="font-semibold text-ink">{b.title}</span>
                      {b.isDownloaded ? (
                        <Pill tone="ok">Yerel · Okumaya hazır</Pill>
                      ) : b.hasFile ? (
                        <Pill tone="accent">Ağda · {b.fileFormat?.toUpperCase()} {formatBytes(b.fileSizeBytes)}</Pill>
                      ) : (
                        <Pill tone="neutral" dot={false}>Sadece katalog bilgisi</Pill>
                      )}
                    </div>
                    <div className="mt-0.5 text-xs text-muted">
                      {[b.authors, b.seriesName ? `${b.seriesName}${b.seriesIndex ? ` #${b.seriesIndex}` : ''}` : null, b.publishedYear, b.sourcePeerName ? `Paylaşan: ${b.sourcePeerName}` : null]
                        .filter(Boolean).join(' · ')}
                    </div>
                  </div>
                </div>
                <div className="flex items-center gap-2">
                  {b.localDigitalFileId ? (
                    <Link
                      to="/oku/$fileId"
                      params={{ fileId: String(b.localDigitalFileId) }}
                      className="inline-flex h-9 items-center gap-1.5 rounded-lg bg-accent px-3 text-xs font-semibold text-white no-underline hover:brightness-110"
                    >
                      <BookOpen size={14} /> Oku
                    </Link>
                  ) : b.hasFile && canDownload ? (
                    <Button
                      variant="secondary"
                      className="h-9 px-3 text-xs"
                      disabled={downloadBook.isPending}
                      onClick={() => downloadBook.mutate(
                        { spaceId: space.id, bookId: b.id },
                        {
                          onSuccess: (r) => onBanner(`"${r.fileName}" indirildi ve yerel okuyucuda açılmaya hazır.`),
                          onError: (err) => onBanner(err.message),
                        },
                      )}
                    >
                      <Download size={14} /> İndir
                    </Button>
                  ) : null}
                </div>
              </div>
            ))}
          </div>
        </Card>
      )}

      {/* SEKME 2: SOSYAL & ÜYELER */}
      {tab === 'social' && (
        <div className="grid gap-4 md:grid-cols-[240px_1fr]">
          <Card className="p-4">
            <h3 className="m-0 flex items-center gap-1.5 text-sm font-semibold">
              <Users size={15} /> Ağ Üyeleri ({space.members.length})
            </h3>
            <div className="mt-3 flex flex-col gap-2.5">
              {space.members.map((m) => (
                <div key={m.id} className="rounded-lg border border-line p-2.5">
                  <div className="text-sm font-medium">{m.displayName}</div>
                  <div className="font-mono text-[11px] text-muted">{m.fingerprint}</div>
                  {m.bio && <p className="mt-1 text-xs text-muted">{m.bio}</p>}
                </div>
              ))}
            </div>
          </Card>
          <Card className="p-4">
            <h3 className="m-0 text-sm font-semibold">Okuma Kayıtları, Puanlar ve Yorumlar</h3>
            <p className="mt-1 text-xs text-muted">
              Üyelerin taşınabilir profillerinden eşitlenen kitap ilişkileri (dosya paylaşımı gerektirmez).
            </p>
            <div className="mt-3 flex flex-col divide-y divide-line">
              {space.socialEntries.length === 0 && (
                <p className="py-6 text-center text-sm text-muted">Henüz paylaşılan okuma kaydı veya yorum yok.</p>
              )}
              {space.socialEntries.map((e) => (
                <div key={e.id} className="py-3">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="text-sm">
                      <span className="font-semibold">{e.userDisplayName}</span>{' '}
                      <span className="text-muted">·</span>{' '}
                      <span className="font-medium">{e.bookTitle}</span>
                      {e.bookAuthors && <span className="text-xs text-muted"> ({e.bookAuthors})</span>}
                    </div>
                    <div className="flex items-center gap-2">
                      <Pill tone="neutral" dot={false}>{statusTr[e.status] ?? e.status}</Pill>
                      {e.rating && <Pill tone="accent" dot={false}>★ {(e.rating / 2).toFixed(1)}</Pill>}
                    </div>
                  </div>
                  {e.review && (
                    <p className="mt-1.5 text-sm text-ink-2">
                      {e.hasSpoilers ? '⚠️ [Sürpriz uyarılı yorum] ' : ''}{e.review}
                    </p>
                  )}
                </div>
              ))}
            </div>
          </Card>
        </div>
      )}

      {/* SEKME 3: DAVET KODLARI (YÖNETİCİ) */}
      {tab === 'invites' && space.isAdmin && (
        <Card className="p-5">
          <h3 className="m-0 text-base font-semibold">İzinli Davet Kodu Üret</h3>
          <p className="mt-1 text-xs text-muted">
            Her davet kodu yönetici anahtarınızla kriptografik olarak imzalanır; alıcı seçtiğiniz izinleri değiştiremez.
          </p>
          <form
            className="mt-4 grid gap-3 md:grid-cols-2"
            onSubmit={(e) => {
              e.preventDefault()
              createInvite.mutate(
                {
                  spaceId: space.id,
                  label: invLabel,
                  viewCatalog: invView,
                  downloadFiles: invDownload,
                  postSocial: invSocial,
                  manageBooks: invManage,
                  admin: invAdmin,
                  expiresInDays: invDays ? Number(invDays) : null,
                  publicEndpointUrl: invEndpoint || null,
                },
                { onSuccess: () => onBanner('Yeni davet kodu oluşturuldu.') },
              )
            }}
          >
            <Field label="Davet etiketi">
              <input className={inputClass} value={invLabel} onChange={(e) => setInvLabel(e.target.value)} required />
            </Field>
            <Field label="Geçerlilik süresi (gün, boşsa süresiz)">
              <input type="number" min={1} max={3650} className={inputClass} value={invDays} onChange={(e) => setInvDays(e.target.value)} placeholder="Süresiz" />
            </Field>
            <Field label="Özel erişim adresi (isteğe bağlı — LAN adresiniz otomatik eklenir)">
              <input className={inputClass} value={invEndpoint} onChange={(e) => setInvEndpoint(e.target.value)} placeholder="https://kutuphanem.ornek.com" />
            </Field>
            <div className="flex flex-col justify-center gap-1.5 text-sm">
              <span className="text-[13px] font-medium text-ink-2">Verilecek izinler</span>
              <div className="flex flex-wrap gap-3">
                <label className="flex items-center gap-1.5"><input type="checkbox" checked={invView} onChange={(e) => setInvView(e.target.checked)} /> Katalog</label>
                <label className="flex items-center gap-1.5"><input type="checkbox" checked={invDownload} onChange={(e) => setInvDownload(e.target.checked)} /> Dosya indir</label>
                <label className="flex items-center gap-1.5"><input type="checkbox" checked={invSocial} onChange={(e) => setInvSocial(e.target.checked)} /> Sosyal yorum/puan</label>
                <label className="flex items-center gap-1.5"><input type="checkbox" checked={invManage} onChange={(e) => setInvManage(e.target.checked)} /> Kitap ekle</label>
                <label className="flex items-center gap-1.5"><input type="checkbox" checked={invAdmin} onChange={(e) => setInvAdmin(e.target.checked)} /> Yönetici</label>
              </div>
            </div>
            <div className="md:col-span-2">
              <Button type="submit" variant="primary" disabled={createInvite.isPending}>Davet kodu üret</Button>
            </div>
          </form>

          <div className="mt-5 flex flex-col gap-3 border-t border-line pt-4">
            {space.invites.map((inv) => (
              <div key={inv.id} className="rounded-xl border border-line p-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="font-semibold text-sm">{inv.label}</span>
                    {p2pPermLabels(inv.permissions).map((lbl) => (
                      <Pill key={lbl} tone="neutral" dot={false}>{lbl}</Pill>
                    ))}
                  </div>
                  <div className="flex gap-1.5">
                    <Button
                      variant="secondary"
                      className="h-8 px-2.5 text-xs"
                      onClick={() => {
                        void navigator.clipboard.writeText(inv.code)
                        setCopiedId(inv.id)
                        setTimeout(() => setCopiedId(null), 2000)
                      }}
                    >
                      {copiedId === inv.id ? <><Check size={13} /> Kopyalandı</> : <><Copy size={13} /> Kodu kopyala</>}
                    </Button>
                    <Button
                      variant="ghost"
                      className="h-8 px-2.5 text-xs text-warn"
                      onClick={() => revokeInvite.mutate({ spaceId: space.id, inviteId: inv.id })}
                    >
                      <Trash2 size={13} />
                    </Button>
                  </div>
                </div>
                <div className="mt-2 truncate rounded bg-subtle px-2.5 py-1.5 font-mono text-[11px] text-muted">
                  {inv.code}
                </div>
              </div>
            ))}
          </div>
        </Card>
      )}

      {/* SEKME 4: EŞLER (PEERS) */}
      {tab === 'peers' && (
        <Card className="p-5">
          <h3 className="m-0 text-base font-semibold">Bağlı Eşler (Peers)</h3>
          <p className="mt-1 text-xs text-muted">
            Aynı Wi-Fi/okul ağındaki KitapCell düğümleri otomatik keşfedilir. Farklı ağdaki bir eşi elle de ekleyebilirsiniz.
          </p>
          <form
            className="mt-3 flex flex-wrap gap-2"
            onSubmit={(e) => {
              e.preventDefault()
              addPeer.mutate(
                { spaceId: space.id, endpointUrl: peerUrl, displayName: peerName || null },
                { onSuccess: () => { setPeerUrl(''); setPeerName(''); onBanner('Yeni eş eklendi.') } },
              )
            }}
          >
            <input className={`${inputClass} h-10 flex-1 min-w-[220px]`} value={peerUrl} onChange={(e) => setPeerUrl(e.target.value)} placeholder="http://192.168.1.40:5000" required />
            <input className={`${inputClass} h-10 w-44`} value={peerName} onChange={(e) => setPeerName(e.target.value)} placeholder="Ad (isteğe bağlı)" />
            <Button type="submit" variant="secondary" className="h-10">Eş ekle</Button>
          </form>

          <div className="mt-4 flex flex-col divide-y divide-line">
            {space.peers.length === 0 && (
              <p className="py-4 text-sm text-muted">Henüz kayıtlı eş yok. Aynı ağda başka bir KitapCell açıldığında otomatik görünür.</p>
            )}
            {space.peers.map((p) => (
              <div key={p.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5 text-sm">
                <div>
                  <div className="font-medium">{p.displayName || p.endpointUrl}</div>
                  <div className="font-mono text-xs text-muted">{p.endpointUrl}</div>
                  {p.lastError && <div className="text-xs text-warn">Son hata: {p.lastError}</div>}
                </div>
                <div className="flex items-center gap-2">
                  <Pill tone={p.isLan ? 'ok' : 'neutral'}>{p.isLan ? 'Yerel Ağ' : 'Uzak Eş'}</Pill>
                  {p.lastSyncAt && <span className="text-xs text-muted">{p.knownBookCount} kitap</span>}
                </div>
              </div>
            ))}
          </div>

          <div className="mt-5 border-t border-line pt-4">
            <h4 className="m-0 text-sm font-semibold">CGNAT Relay Tünelleri ({space.connectedRelays}/{space.relayUrls.length} bağlı)</h4>
            <p className="mt-1 text-xs text-muted">
              İki kullanıcı da farklı ev internetinde (CGNAT arkasında) ise port açmadan buluşmak için kör E2EE WebSocket relay kullanılır. Relay sunucusu şifreli veriyi okuyamaz.
            </p>
            <form
              className="mt-2.5 flex flex-wrap gap-2"
              onSubmit={(e) => {
                e.preventDefault()
                const next = [...space.relayUrls, relayInput.trim()].filter(Boolean)
                updateSpace.mutate(
                  { id: space.id, relayUrls: next },
                  { onSuccess: () => { setRelayInput(''); onBanner('CGNAT relay adresi eklendi ve bağlanılıyor.') } },
                )
              }}
            >
              <input className={`${inputClass} h-10 flex-1 min-w-[220px]`} value={relayInput} onChange={(e) => setRelayInput(e.target.value)} placeholder="https://relay.ornek.workers.dev" required />
              <Button type="submit" variant="secondary" className="h-10">Relay ekle</Button>
            </form>
            {space.relayUrls.length > 0 && (
              <div className="mt-2.5 flex flex-col gap-1.5">
                {space.relayUrls.map((url) => (
                  <div key={url} className="flex items-center justify-between rounded-lg border border-line px-3 py-1.5 text-xs">
                    <span className="font-mono text-ink-2">{url}</span>
                    <Button
                      variant="ghost"
                      className="h-7 px-2 text-xs text-warn"
                      onClick={() => updateSpace.mutate({ id: space.id, relayUrls: space.relayUrls.filter((u) => u !== url) })}
                    >
                      <Trash2 size={12} />
                    </Button>
                  </div>
                ))}
              </div>
            )}
          </div>

          <div className="mt-6 flex justify-end border-t border-line pt-4">
            <Button
              variant="ghost"
              className="text-warn"
              onClick={() => {
                if (confirm(`"${space.name}" ortak kütüphanesinden ayrılmak istiyor musunuz?`)) {
                  deleteSpace.mutate(space.id, { onSuccess: onDeleted })
                }
              }}
            >
              <Trash2 size={15} /> Bu ortak kütüphaneden ayrıl
            </Button>
          </div>
        </Card>
      )}
    </div>
  )
}
