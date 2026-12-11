import { createRouter, createWebHashHistory } from 'vue-router'
import HomePage from '@/pages/HomePage.vue'
import SettingsPage from '@/pages/SettingsPage.vue'
import AboutPage from '@/pages/AboutPage.vue'
import WorkspacePage from '@/pages/WorkspacePage.vue'
import DevEnvWorkspace from '@/workspaces/DevEnvWorkspace.vue'
import LavaWorkspace from '@/workspaces/LavaWorkspace.vue'
import ToolPlaceholderPage from '@/pages/ToolPlaceholderPage.vue'
import ClipboardPage from '@/pages/ClipboardPage.vue'

const PreviewPage = () => import('@/pages/PreviewPage.vue')

const JsonToolPage = () => import('@/tools/JsonToolPage.vue')
const CodecToolPage = () => import('@/tools/CodecToolPage.vue')
const RegexToolPage = () => import('@/tools/RegexToolPage.vue')
const TextDiffToolPage = () => import('@/tools/TextDiffToolPage.vue')
const HashToolPage = () => import('@/tools/HashToolPage.vue')
const ColorToolPage = () => import('@/tools/ColorToolPage.vue')
const SysInfoToolPage = () => import('@/tools/SysInfoToolPage.vue')
const StartupToolPage = () => import('@/tools/StartupToolPage.vue')
const DiskCleanerToolPage = () => import('@/tools/DiskCleanerToolPage.vue')
const HostsToolPage = () => import('@/tools/HostsToolPage.vue')
const BatchRenameToolPage = () => import('@/tools/BatchRenameToolPage.vue')
const ImageToolPage = () => import('@/tools/ImageToolPage.vue')
const FileToolPage = () => import('@/tools/FileToolPage.vue')
const ContextMenuToolPage = () => import('@/tools/ContextMenuToolPage.vue')
const ProcessesToolPage = () => import('@/tools/ProcessesToolPage.vue')
const ServicesToolPage = () => import('@/tools/ServicesToolPage.vue')
const NetworkToolPage = () => import('@/tools/NetworkToolPage.vue')
const NetworkRepairToolPage = () => import('@/tools/NetworkRepairToolPage.vue')
const ArpGuardToolPage = () => import('@/tools/ArpGuardToolPage.vue')
const WifiPasswordToolPage = () => import('@/tools/WifiPasswordToolPage.vue')
const WxImageToolPage = () => import('@/tools/WxImageToolPage.vue')
const WxMusicToolPage = () => import('@/tools/WxMusicToolPage.vue')
const WxVideoToolPage = () => import('@/tools/WxVideoToolPage.vue')
const WxNoteToolPage = () => import('@/tools/WxNoteToolPage.vue')

const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'home', component: HomePage, meta: { title: '首页' } },
    { path: '/settings', name: 'settings', component: SettingsPage, meta: { title: '设置' } },
    { path: '/about', name: 'about', component: AboutPage, meta: { title: '关于与帮助' } },
    { path: '/devenv', name: 'devenv', component: DevEnvWorkspace, meta: { title: '开发环境' } },
    { path: '/lava', name: 'lava', component: LavaWorkspace, meta: { title: '熔岩环境' } },
    { path: '/tools/json', component: JsonToolPage, meta: { title: 'JSON 格式化器' } },
    { path: '/tools/codec', component: CodecToolPage, meta: { title: '编码工具箱' } },
    { path: '/tools/regex', component: RegexToolPage, meta: { title: '正则测试器' } },
    { path: '/tools/text-diff', component: TextDiffToolPage, meta: { title: '文本对比' } },
    { path: '/tools/hash', component: HashToolPage, meta: { title: '文件哈希计算器' } },
    { path: '/tools/color', component: ColorToolPage, meta: { title: '颜色工具' } },
    { path: '/tools/sysinfo', component: SysInfoToolPage, meta: { title: '系统信息' } },
    { path: '/tools/startup', component: StartupToolPage, meta: { title: '启动项管理' } },
    { path: '/tools/disk-cleaner', component: DiskCleanerToolPage, meta: { title: 'C 盘清理' } },
    { path: '/tools/hosts', component: HostsToolPage, meta: { title: 'Hosts 文件编辑器' } },
    { path: '/tools/batch-rename', component: BatchRenameToolPage, meta: { title: '批量重命名' } },
    { path: '/tools/image', component: ImageToolPage, meta: { title: '图像格式转换器' } },
    { path: '/tools/file-tools', component: FileToolPage, meta: { title: '文件解锁与粉碎' } },
    { path: '/tools/context-menu', component: ContextMenuToolPage, meta: { title: '右键菜单管理' } },
    { path: '/tools/processes', component: ProcessesToolPage, meta: { title: '进程监控' } },
    { path: '/tools/services', component: ServicesToolPage, meta: { title: '服务监控' } },
    { path: '/tools/network', component: NetworkToolPage, props: { mode: 'traffic' }, meta: { title: '网络监控' } },
    { path: '/tools/ports', component: NetworkToolPage, props: { mode: 'ports' }, meta: { title: '端口管理' } },
    { path: '/tools/speed', component: NetworkToolPage, props: { mode: 'speed' }, meta: { title: '网络测速' } },
    { path: '/clipboard', component: ClipboardPage, meta: { title: '熔岩剪贴板' } },
    { path: '/preview', component: PreviewPage, meta: { title: '文件预览' } },
    { path: '/tools/net-repair', component: NetworkRepairToolPage, meta: { title: '断网修复' } },
    { path: '/tools/arp-guard', component: ArpGuardToolPage, meta: { title: 'ARP 防护' } },
    { path: '/tools/wifi-password', component: WifiPasswordToolPage, meta: { title: 'WiFi 密码查看器' } },
    { path: '/tools/wx-image', component: WxImageToolPage, meta: { title: 'WxImage 图片查看器' } },
    { path: '/tools/wx-music', component: WxMusicToolPage, meta: { title: 'WxMusic 音乐播放器' } },
    { path: '/tools/wx-video', component: WxVideoToolPage, meta: { title: 'WxVideo 视频播放器' } },
    { path: '/tools/wx-note', component: WxNoteToolPage, meta: { title: 'WxNote 记事本' } },
    { path: '/tools/:id', name: 'tool', component: ToolPlaceholderPage, props: true, meta: { title: '工具' } },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})

router.afterEach((to) => {
  const title = typeof to.meta.title === 'string' ? to.meta.title : ''
  document.title = title ? `${title} - 燧岚开发盒子` : '燧岚开发盒子'
})

export default router
