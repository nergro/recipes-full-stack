import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    // In dev, forward API and photo requests to the .NET API so the frontend
    // uses the same relative URLs as in production (one origin, no CORS).
    proxy: {
      '/api': 'http://localhost:5001',
      '/photos': 'http://localhost:5001',
    },
  },
})
