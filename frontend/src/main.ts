import { createPinia } from 'pinia'
import { createApp } from 'vue'
import './style.css'
import App from './App.vue'
import { initPwaListeners, registerServiceWorker } from './platform/pwa'
import router from './router'
import { setAccessTokenGetter, setRefreshHandler } from './services/api'
import { useAppStore } from './stores/app'
import { useAuthStore } from './stores/auth'

const app = createApp(App)
const pinia = createPinia()

app.use(pinia)

const authStore = useAuthStore(pinia)
setAccessTokenGetter(() => authStore.accessToken)
setRefreshHandler(() => authStore.tryRefreshToken())

const appStore = useAppStore(pinia)
appStore.initNetworkListeners()

app.use(router)
app.mount('#app')

initPwaListeners()

if (import.meta.env.PROD) {
  void registerServiceWorker()
}
