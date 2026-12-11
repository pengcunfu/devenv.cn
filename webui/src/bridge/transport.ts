import { handleMockRequest } from './mock'

export interface Transport {
  send(message: unknown): void
  onMessage(handler: (data: unknown) => void): () => void
}

/** WebView2：JS → C# 用 postMessage，C# → JS 用 PostWebMessageAsJson。 */
class WebViewTransport implements Transport {
  private readonly webview = window.chrome!.webview!

  send(message: unknown): void {
    this.webview.postMessage(message)
  }

  onMessage(handler: (data: unknown) => void): () => void {
    const listener = (event: MessageEvent) => handler(event.data)
    this.webview.addEventListener('message', listener)
    return () => this.webview.removeEventListener('message', listener)
  }
}

/** 普通浏览器里开发 UI 用：没有 WebView2 时自动落到假数据。 */
class MockTransport implements Transport {
  private busy = false

  send(message: unknown): void {
    const request = message as { id: number; method: string; params?: unknown }
    this.busy = true
    window.setTimeout(() => {
      this.busy = false
      try {
        const result = handleMockRequest(request)
        window.dispatchEvent(
          new MessageEvent('message', { data: { id: request.id, result } }),
        )
      } catch (error) {
        window.dispatchEvent(
          new MessageEvent('message', {
            data: {
              id: request.id,
              error: { code: 'E_MOCK', message: error instanceof Error ? error.message : String(error) },
            },
          }),
        )
      }
    }, 20)
  }

  onMessage(handler: (data: unknown) => void): () => void {
    const listener = (event: MessageEvent) => handler(event.data)
    window.addEventListener('message', listener)
    return () => window.removeEventListener('message', listener)
  }

  get isBusy() {
    return this.busy
  }
}

export function createTransport(): Transport {
  return window.chrome?.webview ? new WebViewTransport() : new MockTransport()
}
