import { createRootRoute, createRoute, createRouter, lazyRouteComponent, Outlet } from '@tanstack/react-router'
import { AppShell } from './components/AppShell'
import { BookDetail } from './pages/BookDetail'
import { Catalog, validateCatalogSearch } from './pages/Catalog'
import { ChangePassword } from './pages/ChangePassword'
import { Login } from './pages/Login'
import { Today } from './pages/Today'

// Sık açılan ilk ekranlar (katalog, kitap, ana sayfa, giriş) ana pakette; diğerleri gerektiğinde yüklenir.
const lazy = (load: () => Promise<Record<string, unknown>>, name: string) => lazyRouteComponent(load as never, name as never)
const Desk = lazy(() => import('./pages/Desk'), 'Desk')
const Members = lazy(() => import('./pages/Members'), 'Members')
const Setup = lazy(() => import('./pages/Setup'), 'Setup')
const Account = lazy(() => import('./pages/Account'), 'Account')
const MyLibrary = lazy(() => import('./pages/MyLibrary'), 'MyLibrary')
const Lists = lazy(() => import('./pages/Lists'), 'Lists')
const ListDetail = lazy(() => import('./pages/Lists'), 'ListDetail')
const MyNotes = lazy(() => import('./pages/MyNotes'), 'MyNotes')
const AuthorPage = lazy(() => import('./pages/Author'), 'AuthorPage')
const Notifications = lazy(() => import('./pages/Notifications'), 'Notifications')
const Feed = lazy(() => import('./pages/Feed'), 'Feed')
const ProfilePage = lazy(() => import('./pages/Feed'), 'ProfilePage')

// Az kullanılan ve ağır sayfalar ayrı parça olarak, gerektiğinde yüklenir (PDF.js, QR, yazdırma).
const Reader = lazyRouteComponent(() => import('./pages/Reader'), 'Reader')
const validateReaderSearch = (s: Record<string, unknown>): { at?: string } =>
  ({ at: typeof s.at === 'string' && s.at.length < 2000 ? s.at : undefined })
const Settings = lazyRouteComponent(() => import('./pages/Settings'), 'Settings')
const Reports = lazyRouteComponent(() => import('./pages/Reports'), 'Reports')
const Labels = lazyRouteComponent(() => import('./pages/Labels'), 'Labels')
const MemberCards = lazyRouteComponent(() => import('./pages/MemberCards'), 'MemberCards')
const MemberImport = lazyRouteComponent(() => import('./pages/MemberImport'), 'MemberImport')
const EditBook = lazyRouteComponent(() => import('./pages/EditBook'), 'EditBook')
const AddBook = lazyRouteComponent(() => import('./pages/AddBook'), 'AddBook')
const Inventory = lazyRouteComponent(() => import('./pages/Inventory'), 'Inventory')
const BulkAdd = lazyRouteComponent(() => import('./pages/BulkAdd'), 'BulkAdd')
const Stats = lazyRouteComponent(() => import('./pages/Stats'), 'Stats')
const LibraryImport = lazyRouteComponent(() => import('./pages/LibraryImport'), 'LibraryImport')
const SharedLibraries = lazyRouteComponent(() => import('./pages/SharedLibraries'), 'SharedLibraries')
const Preferences = lazyRouteComponent(() => import('./pages/Preferences'), 'Preferences')

const rootRoute = createRootRoute({ component: Outlet })

const appRoute = createRoute({ getParentRoute: () => rootRoute, id: 'app', component: AppShell })

const routeTree = rootRoute.addChildren([
  appRoute.addChildren([
    createRoute({ getParentRoute: () => appRoute, path: '/', component: Today }),
    createRoute({ getParentRoute: () => appRoute, path: '/katalog', component: Catalog, validateSearch: validateCatalogSearch }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitap/$id', component: BookDetail }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitap/$id/duzenle', component: EditBook }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitap-ekle', component: AddBook }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitap-ekle/toplu', component: BulkAdd }),
    createRoute({ getParentRoute: () => appRoute, path: '/odunc', component: Desk }),
    createRoute({ getParentRoute: () => appRoute, path: '/sayim', component: Inventory }),
    createRoute({ getParentRoute: () => appRoute, path: '/uyeler', component: Members }),
    createRoute({ getParentRoute: () => appRoute, path: '/uyeler/ice-aktar', component: MemberImport }),
    createRoute({ getParentRoute: () => appRoute, path: '/hesabim', component: Account }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitapligim', component: MyLibrary }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitapligim/ice-aktar', component: LibraryImport }),
    createRoute({ getParentRoute: () => appRoute, path: '/istatistik', component: Stats }),
    createRoute({ getParentRoute: () => appRoute, path: '/listeler', component: Lists }),
    createRoute({ getParentRoute: () => appRoute, path: '/liste/$id', component: ListDetail }),
    createRoute({ getParentRoute: () => appRoute, path: '/notlarim', component: MyNotes }),
    createRoute({ getParentRoute: () => appRoute, path: '/tercihler', component: Preferences }),
    createRoute({ getParentRoute: () => appRoute, path: '/yazar/$id', component: AuthorPage }),
    createRoute({ getParentRoute: () => appRoute, path: '/bildirimler', component: Notifications }),
    createRoute({ getParentRoute: () => appRoute, path: '/akis', component: Feed }),
    createRoute({ getParentRoute: () => appRoute, path: '/aglar', component: SharedLibraries }),
    createRoute({ getParentRoute: () => appRoute, path: '/okur/$id', component: ProfilePage }),
    createRoute({ getParentRoute: () => appRoute, path: '/sifre', component: () => <ChangePassword /> }),
    createRoute({ getParentRoute: () => appRoute, path: '/raporlar', component: Reports }),
    createRoute({ getParentRoute: () => appRoute, path: '/ayarlar', component: Settings }),
  ]),
  createRoute({ getParentRoute: () => rootRoute, path: '/oku/$fileId', component: Reader, validateSearch: validateReaderSearch }),
  createRoute({ getParentRoute: () => rootRoute, path: '/etiket', component: Labels }),
  createRoute({ getParentRoute: () => rootRoute, path: '/kart', component: MemberCards }),
  createRoute({ getParentRoute: () => rootRoute, path: '/giris', component: Login }),
  createRoute({ getParentRoute: () => rootRoute, path: '/kurulum', component: Setup }),
])

export const router = createRouter({ routeTree })

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}
