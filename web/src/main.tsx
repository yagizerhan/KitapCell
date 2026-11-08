import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider } from '@tanstack/react-router'
import { ApiError } from './api/client'
import { applyTheme, getTheme } from './components/theme'
import { router } from './router'
// Fontlar pakete gömülü: internetsiz ağda da çalışır, dışarıya (Google) istek gitmez.
import '@fontsource-variable/inter'
import '@fontsource-variable/literata/opsz.css'
import '@fontsource-variable/literata/opsz-italic.css'
import '@fontsource/jetbrains-mono/500.css'
import './index.css'

applyTheme(getTheme())

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // 401/403/404 tekrar denemeye değmez.
      retry: (count, err) => !(err instanceof ApiError && err.status < 500) && count < 2,
      refetchOnWindowFocus: false,
    },
  },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  </StrictMode>,
)
