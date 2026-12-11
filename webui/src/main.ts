import { createApp } from 'vue'
import { createPinia } from 'pinia'
import ElementPlus from 'element-plus'
import zhCn from 'element-plus/es/locale/lang/zh-cn'
import 'element-plus/dist/index.css'
import 'element-plus/theme-chalk/dark/css-vars.css'
import './styles/tokens.css'
import './styles/theme.css'
import './styles/base.css'
import App from './App.vue'
import router from './router'
import { rpc } from './bridge/rpc'
import { useAppStore } from './stores/app'

const app = createApp(App)
app.use(createPinia())
app.use(router)
app.use(ElementPlus, { locale: zhCn })

window.__devenvErrors = []
const recordError = (message: string, stack?: string, source = 'webui') => {
  window.__devenvErrors?.push(`${source}: ${message}`)
  void rpc.invoke('log.error', { message, stack, source }).catch(() => {})
}

app.config.errorHandler = (error, _instance, info) => {
  const normalized = error instanceof Error ? error : new Error(String(error))
  recordError(normalized.message, normalized.stack, `vue:${info}`)
}

window.addEventListener('error', (event) => {
  recordError(
    event.message,
    event.error instanceof Error ? event.error.stack : undefined,
    'window.error',
  )
})

window.addEventListener('unhandledrejection', (event) => {
  const error = event.reason instanceof Error ? event.reason : new Error(String(event.reason))
  recordError(error.message, error.stack, 'unhandledrejection')
})

const appStore = useAppStore()
window.__devenvSetTheme = (theme) => appStore.applyTheme(theme === 'dark' ? 'dark' : 'light')
window.__devenvSetRoute = (route) => {
  void router.push(route)
}
window.__devenvInvoke = (method, params) => rpc.invokeAny(method, params)
window.__devenvSubscribe = (event, handler) => rpc.on(event as never, handler as never)

app.mount('#app')
