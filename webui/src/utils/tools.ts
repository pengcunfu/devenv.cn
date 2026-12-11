import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'

export async function copyText(text: string) {
  if (!text) {
    ElMessage.info('没有可复制的内容')
    return
  }

  try {
    const result = await rpc.invoke('clipboard.setText', { text })
    if (result.ok)
      ElMessage.success('已复制')
    else
      ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

export function formatBytes(bytes?: number) {
  if (!bytes || bytes <= 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let size = bytes
  let unit = 0
  while (size >= 1024 && unit < units.length - 1) {
    size /= 1024
    unit++
  }
  return `${size.toFixed(unit === 0 ? 0 : 1)} ${units[unit]}`
}

export async function confirmAction(message: string, title = '燧岚开发盒子') {
  const { ElMessageBox } = await import('element-plus')
  try {
    await ElMessageBox.confirm(message, title, {
      type: 'warning',
      confirmButtonText: '确定',
      cancelButtonText: '取消',
    })
    return true
  } catch {
    return false
  }
}
