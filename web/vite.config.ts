import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

const server = 'http://127.0.0.1:5000'

// Geliştirmede API istekleri .NET sunucusuna gider; derleme çıktısı sunucunun wwwroot'una yazılır
// ve tek exe içinden sunulur (Node kullanıcının makinesinde gerekmez).
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    proxy: {
      '/api': server,
      '/health': server,
      '/openapi': server,
    },
  },
  build: {
    outDir: '../server/src/KitapCell.Server/wwwroot',
    emptyOutDir: true,
  },
})
