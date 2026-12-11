/// <reference types="vite/client" />

interface Window {
  chrome?: {
    webview?: {
      postMessage(message: unknown): void
      addEventListener(type: 'message', listener: (event: MessageEvent) => void): void
      removeEventListener(type: 'message', listener: (event: MessageEvent) => void): void
    }
  }
  __devenvReady?: boolean
  __devenvSetRoute?: (route: string) => void
  __devenvSetTheme?: (theme: 'light' | 'dark') => void
  __devenvInvoke?: (method: string, params?: unknown) => Promise<unknown>
  __devenvSubscribe?: (event: string, handler: (payload: unknown) => void) => () => void
  __devenvErrors?: string[]
}
