/** 左侧文件树节点（与 bridge 的 preview.load 返回的 entries 对应）。 */
export interface PreviewTreeNode {
  name: string
  fullPath: string
  isDirectory: boolean
  kind: string
  kindText: string
  sizeText: string
  expanded: boolean
  loading: boolean
  children: PreviewTreeNode[] | null
  truncated?: boolean
}

/** 单个目录最多渲染的条目数，避免 node_modules 这类目录把界面拖垮。 */
export const TreeEntryLimit = 500
