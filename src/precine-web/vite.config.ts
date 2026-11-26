import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const apiTarget = process.env.PRECINE_API_URL ?? 'http://127.0.0.1:5187'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: { host: '127.0.0.1', port: 5173, strictPort: true, proxy: { '/api': apiTarget, '/health': apiTarget, '/media': apiTarget, '/hubs': { target: apiTarget, ws: true } } },
  preview: { host: '127.0.0.1', port: 5173, strictPort: true, proxy: { '/api': apiTarget, '/health': apiTarget, '/media': apiTarget, '/hubs': { target: apiTarget, ws: true } } },
})
