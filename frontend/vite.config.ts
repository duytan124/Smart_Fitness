import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'
import { VitePWA } from 'vite-plugin-pwa'

export default defineConfig({
  devtools: {
    apply: 'serve',
  },
  plugins: [
    vue(),
    tailwindcss(),
    VitePWA({
      registerType: 'autoUpdate',
      injectRegister: false,
      manifest: false,
      devOptions: {
        enabled: false,
      },
      workbox: {
        importScripts: ['/sw-push.js'],
        // Chỉ precache khung App Shell và icon PWA; KHÔNG tải sẵn toàn bộ hình 3D / video bài tập
        globPatterns: ['**/*.{js,css,html,ico,woff2,webmanifest}', 'icons/*.png', 'favicon.svg'],
        globIgnores: ['**/anatomy/**', '**/videos/**', '**/meal-photos/**', '**/images/foods/**'],
        navigateFallback: '/index.html',
        navigateFallbackDenylist: [/^\/api\//, /^\/hubs\//],
        cleanupOutdatedCaches: true,
        clientsClaim: true,
        skipWaiting: true,
        runtimeCaching: [
          {
            // Lưu đệm giáo án tuần & danh mục bài tập đang dùng để mở nhanh khi phòng gym yếu sóng
            urlPattern: ({ url, request }) =>
              request.method === 'GET' &&
              (url.pathname === '/api/v1/member/workout-plans' ||
                url.pathname === '/api/v1/ai/roadmap/latest' ||
                url.pathname.startsWith('/api/v1/exercises')),
            handler: 'NetworkFirst',
            options: {
              cacheName: 'smart-fitness-weekly-workouts-v1',
              networkTimeoutSeconds: 3,
              expiration: {
                maxEntries: 30,
                maxAgeSeconds: 60 * 60 * 24 * 7,
              },
            },
          },
          {
            // Hình minh họa 3D / nhóm cơ và media bài tập: chỉ tải khi cần (on-demand) và lưu giới hạn
            urlPattern: ({ url, request }) =>
              request.method === 'GET' &&
              (url.pathname.startsWith('/anatomy/') ||
                request.destination === 'image' ||
                request.destination === 'video'),
            handler: 'CacheFirst',
            options: {
              cacheName: 'smart-fitness-ondemand-media-v1',
              expiration: {
                maxEntries: 90,
                maxAgeSeconds: 60 * 60 * 24 * 30,
              },
            },
          },
          {
            urlPattern: ({ url, request, sameOrigin }) =>
              sameOrigin &&
              request.method === 'GET' &&
              !url.pathname.startsWith('/api/') &&
              !url.pathname.startsWith('/hubs/') &&
              ['script', 'style', 'font'].includes(request.destination),
            handler: 'StaleWhileRevalidate',
            options: {
              cacheName: 'smart-fitness-static-v1',
              expiration: {
                maxEntries: 80,
                maxAgeSeconds: 60 * 60 * 24 * 30,
              },
            },
          },
        ],
      },
    }),
  ],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
})
