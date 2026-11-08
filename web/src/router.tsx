import { createRootRoute, createRoute, createRouter, Outlet } from '@tanstack/react-router'
import { AppShell } from './components/AppShell'
import { AddBook } from './pages/AddBook'
import { BookDetail } from './pages/BookDetail'
import { Catalog } from './pages/Catalog'
import { ChangePassword } from './pages/ChangePassword'
import { Desk } from './pages/Desk'
import { Members } from './pages/Members'
import { Login } from './pages/Login'
import { Setup } from './pages/Setup'
import { Today } from './pages/Today'
import { Reader } from './pages/Reader'

function Soon({ title }: { title: string }) {
  return (
    <div className="flex flex-col gap-2">
      <h1 className="m-0 text-[28px] font-bold">{title}</h1>
      <p className="m-0 text-muted">Bu ekran henüz yapılmadı; tasarımı tuvalde hazır.</p>
    </div>
  )
}

const rootRoute = createRootRoute({ component: Outlet })

const appRoute = createRoute({ getParentRoute: () => rootRoute, id: 'app', component: AppShell })

const routeTree = rootRoute.addChildren([
  appRoute.addChildren([
    createRoute({ getParentRoute: () => appRoute, path: '/', component: Today }),
    createRoute({ getParentRoute: () => appRoute, path: '/katalog', component: Catalog }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitap/$id', component: BookDetail }),
    createRoute({ getParentRoute: () => appRoute, path: '/kitap-ekle', component: AddBook }),
    createRoute({ getParentRoute: () => appRoute, path: '/odunc', component: Desk }),
    createRoute({ getParentRoute: () => appRoute, path: '/uyeler', component: Members }),
    createRoute({ getParentRoute: () => appRoute, path: '/sifre', component: () => <ChangePassword /> }),
    createRoute({ getParentRoute: () => appRoute, path: '/raporlar', component: () => <Soon title="Raporlar" /> }),
    createRoute({ getParentRoute: () => appRoute, path: '/ayarlar', component: () => <Soon title="Ayarlar" /> }),
  ]),
  createRoute({ getParentRoute: () => rootRoute, path: '/oku/$fileId', component: Reader }),
  createRoute({ getParentRoute: () => rootRoute, path: '/giris', component: Login }),
  createRoute({ getParentRoute: () => rootRoute, path: '/kurulum', component: Setup }),
])

export const router = createRouter({ routeTree })

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}
