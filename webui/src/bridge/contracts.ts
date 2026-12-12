/**
 * Bridge 契约：C# 侧方法名与 DTO 的唯一对照表。
 * 修改这里时同步修改 DevEnv/WebShell/WebShellBridge.cs。
 */

export type ThemeName = 'light' | 'dark'

export interface AppInfo {
  version: string
  theme: ThemeName
  dark: boolean
  runtime: string
  webUi: string
}

export type CatalogAction = 'tool' | 'system' | 'translator' | 'clipboard' | 'placeholder' | 'route'

export interface CatalogItem {
  id: string
  title: string
  category: string
  description: string
  glyph: string
  color: string
  action: CatalogAction
  route?: string
}

export interface CatalogCategory {
  name: string
  items: CatalogItem[]
}

export interface CatalogGroup {
  id: string
  title: string
  categories: CatalogCategory[]
}

export interface Catalog {
  groups: CatalogGroup[]
  toolCount: number
  generatedAt: string
}

export interface AppConfig {
  trayIcon: boolean
  selfStarting: boolean
  baseEnvPath: string
  language: string
  darkMode: boolean
  showWindowHotkey: string
  clipboardHotkey: string
  translatorHotkey: string
}

export interface OperationResult {
  ok: boolean
  message: string
}

export interface VoiceSettings {
  shortcut: string
  holdThresholdSeconds: number
  engine: string
  language: string
  useClipboard: boolean
  typingDelay: number
  sampleRate?: number
  channels?: number
  bitDepth?: number
  autoStartService: boolean
  debugMode: boolean
  saveAudioFiles: boolean
}

export interface CaptureSettings {
  enabled: boolean
  modifier: string
  allowBareBacktick: boolean
}

export interface PreviewSettings {
  openShortcut: string
  closeShortcut: string
}

export interface UiSettings {
  showNotifications: boolean
  minimizeToTray?: boolean
  silentStart?: boolean
}

/** 与 DevEnv.Host.SigXor.AppSettings（settings.json）同结构。 */
export interface SigXorSettings {
  textFontFamily: string
  textFontSize: number
  hexFontSize: number
  bytesPerRow: number
  backupEnabled: boolean
  wordWrap: boolean
  autoStartEnabled: boolean
  checkUpdatesOnStartup: boolean
  trayHintShown: boolean
  voice: VoiceSettings
  capture: CaptureSettings
  preview: PreviewSettings
  ui: UiSettings
  sigXorMigrated: boolean
}

export interface ComponentStatus {
  id: string
  name: string
  installed: boolean
  version: string | null
  approximateBytes: number
}

export interface SigXorServiceStatus {
  available: boolean
  voiceInstalled?: boolean
  voiceRunning?: boolean
  voiceProcessing?: boolean
  voiceStatus?: string
  speechInstalled?: boolean
  speechLegacy?: boolean
  speechSize?: number
  speechStatus?: string
  ocrReady?: boolean
  ocrLegacy?: boolean
  ocrSize?: number
  ocrStatus?: string
  ocrEngineInstalled?: boolean
  components: ComponentStatus[]
  shortcutHint?: string
}

export interface UpdateCheckResult {
  ok: boolean
  message: string
  currentVersion?: string
  pendingVersion?: string | null
  canUpdate?: boolean
}

export interface JsonFormatResult {
  ok: boolean
  text: string
  error: string
}

export interface CodecResult {
  ok: boolean
  text: string
  error: string
}

export interface RegexMatch {
  index: number
  length: number
  value: string
  groups: string[]
}

export interface RegexResult {
  ok: boolean
  error: string
  elapsedMs: number
  truncated: boolean
  matches: RegexMatch[]
}

export interface DiffLine {
  kind: 'Same' | 'Added' | 'Removed'
  oldLine: number
  newLine: number
  text: string
}

export interface TextDiffResult {
  ok: boolean
  error: string
  addedCount: number
  removedCount: number
  lines: DiffLine[]
}

export interface HashResult {
  ok: boolean
  message: string
  hash?: string
  algorithm?: string
  fileSize?: string
  elapsedMs: number
}

export interface ColorResult {
  ok: boolean
  error: string
  hex: string
  rgb: string
  hsl: string
  palette: string[]
}

export interface SysInfoItem {
  name: string
  value: string
}

export interface SysInfoGroup {
  title: string
  items: SysInfoItem[]
}

export interface StartupEntry {
  id: string
  name: string
  command: string
  location: string
  locationDetail: string
  kind: string
  executablePath: string
  description: string
  publisher: string
  fileVersion: string
  fileExists: boolean | null
  fileStatusText: string
  enabled: boolean
}

export interface DiskDrive {
  available: boolean
  totalBytes: number
  freeBytes: number
  usedBytes: number
  usedPercent: number
}

export interface DiskTarget {
  id: string
  name: string
  category: string
  description: string
  requiresAdmin: boolean
  defaultSelected: boolean
  sizeBytes: number
  fileCount: number
  exists: boolean
  accessible: boolean
}

export interface DiskScanResult {
  ok: boolean
  message?: string
  elapsedMs?: number
  totalBytes?: number
  totalFiles?: number
  warnings?: string[]
  elevated?: boolean
  drive?: DiskDrive
  targets?: DiskTarget[]
}

export interface DiskCleanOutcome {
  id: string
  name: string
  freedBytes: number
  deletedFiles: number
  skippedFiles: number
  error: string | null
}

export interface DiskCleanResult {
  ok: boolean
  message?: string
  canceled?: boolean
  freedBytes?: number
  deletedFiles?: number
  skippedFiles?: number
  warnings?: string[]
  outcomes?: DiskCleanOutcome[]
}

export interface HostsView {
  path: string
  text: string
  canWrite: boolean
}

export interface BatchRenameOptions {
  prefix: string
  suffix: string
  find: string
  replace: string
  useNumbering: boolean
  startNumber: number
  step: number
  numberWidth: number
  numberSeparator: string
  includeExtension: boolean
  /** 0=保持原样 1=全部大写 2=全部小写 */
  caseMode: number
}

export interface BatchRenameItem {
  sourcePath: string
  originalName: string
  newName: string
  changed: boolean
  error: string | null
  statusText: string
}

export interface BatchRenamePreview {
  ok: boolean
  totalCount: number
  changedCount: number
  errorCount: number
  items: BatchRenameItem[]
}

export interface ImageConvertResult {
  input: string
  output: string | null
  success: boolean
  error: string | null
}

export interface ImageConvertBatch {
  ok: boolean
  successCount: number
  totalCount: number
  results: ImageConvertResult[]
}

export interface LockedProcessInfo {
  processId: number
  name: string
  executablePath: string
  appTypeText: string
  isService: boolean
  isCritical: boolean
  isCurrentProcess: boolean
  canEnd: boolean
  startTimeText: string
  pathText: string
}

export interface FileLockScanResult {
  ok: boolean
  message: string
  elevated: boolean
  processes: LockedProcessInfo[]
  warnings: string[]
  registeredFileCount: number
  truncated: boolean
}

export interface ShredProgress {
  percent: number
  currentPath: string
  fileIndex: number
  fileCount: number
  pass: number
  passes: number
}

export interface ShredResult {
  ok: boolean
  message?: string
  canceled: boolean
  totalFiles: number
  shreddedFiles: number
  failedFiles: number
  removedDirectories: number
  overwrittenBytes: number
  fatalError: string | null
  failures: Array<{ path: string; error: string }>
  warnings: string[]
}

export interface SystemContextMenuEntry {
  id: string
  name: string
  keyName: string
  scope: string
  scopeText: string
  kind: string
  source: string
  registryPath: string
  command: string
  iconPath: string
  clsid: string
  dllPath: string
  enabled: boolean
  canToggle: boolean
  note: string
  statusText: string
}

export interface ContextMenuEntry {
  name: string
  root: string
  path: string
  forFiles: boolean
  forDirectories: boolean
  forDesktop: boolean
  forDirectoryBackground: boolean
}

export interface ContextMenuListItem extends ContextMenuEntry {
  index: number
  scopeText: string
  enabled: boolean
}

export interface ContextMenuStatus {
  isWindows11: boolean
  isClassic: boolean
  win11Status: string
  isAdmin: boolean
  summary: string
  configPath: string
  backupDir: string
}

export interface ContextMenuCustomList {
  configPath: string
  backupDir: string
  isAdmin: boolean
  items: ContextMenuListItem[]
}

export interface Api {
  'app.ready': { params: void; result: AppInfo }
  'app.ping': { params: { value?: string }; result: { value: string; at: string } }
  'theme.get': { params: void; result: { dark: boolean; theme: ThemeName } }
  'theme.set': { params: { dark: boolean }; result: { dark: boolean; theme: ThemeName } }
  'catalog.get': { params: void; result: Catalog }
  'settings.get': { params: void; result: AppConfig }
  'settings.saveGeneral': { params: AppConfig; result: OperationResult }
  'settings.saveHotkeys': {
    params: { showWindowHotkey: string; clipboardHotkey: string; translatorHotkey: string }
    result: OperationResult
  }
  'tool.open': { params: { id: string }; result: OperationResult }
  'system.run': { params: { key: string }; result: OperationResult }
  'translator.open': { params: { text?: string }; result: OperationResult }
  'clipboard.open': { params: void; result: OperationResult }
  'window.hide': { params: void; result: OperationResult }
  'hotkeys.beginCapture': { params: void; result: OperationResult }
  'hotkeys.cancelCapture': { params: void; result: OperationResult }
  'sigxor.settings.get': { params: void; result: SigXorSettings }
  'sigxor.settings.save': { params: SigXorSettings; result: OperationResult }
  'sigxor.service.status': { params: void; result: SigXorServiceStatus }
  'sigxor.component.install': { params: { id: string }; result: OperationResult }
  'sigxor.component.remove': { params: { id: string }; result: OperationResult }
  'sigxor.component.openFolder': { params: { id: string }; result: OperationResult }
  'sigxor.voice.start': { params: void; result: OperationResult }
  'sigxor.voice.stop': { params: void; result: OperationResult }
  'sigxor.model.download': { params: { kind: 'speech' | 'ocr' }; result: OperationResult }
  'sigxor.model.delete': { params: { kind: 'speech' | 'ocr' }; result: OperationResult }
  'sigxor.model.openFolder': { params: { kind: 'speech' | 'ocr' }; result: OperationResult }
  'sigxor.models.migrate': { params: void; result: OperationResult }
  'update.check': { params: void; result: UpdateCheckResult }
  'shell.openUrl': { params: { url: string }; result: OperationResult }
  'shell.openLogs': { params: void; result: OperationResult }
  'json.format': { params: { text: string; minify: boolean }; result: JsonFormatResult }
  'codec.convert': {
    params: {
      kind: string
      operation: string
      input: string
      encoding?: string
      password?: string
      algorithm?: string
      useMilliseconds?: boolean
    }
    result: CodecResult
  }
  'regex.test': {
    params: {
      pattern: string
      input: string
      ignoreCase: boolean
      multiline: boolean
      singleline: boolean
    }
    result: RegexResult
  }
  'textdiff.compare': {
    params: { left: string; right: string; ignoreCase: boolean; ignoreWhitespace: boolean }
    result: TextDiffResult
  }
  'hash.calculate': {
    params: { algorithm: string; path?: string; text?: string }
    result: HashResult
  }
  'color.convert': {
    params: { hex?: string; r?: number; g?: number; b?: number; a?: number }
    result: ColorResult
  }
  'sysinfo.get': { params: void; result: SysInfoGroup[] }
  'startup.get': { params: void; result: StartupEntry[] }
  'startup.add': { params: { name: string; command: string }; result: OperationResult }
  'startup.delete': { params: { id: string }; result: OperationResult }
  'disk.scan': { params: void; result: OperationResult }
  'disk.clean': {
    params: { ids: string[]; totalBytes: number; totalFiles: number }
    result: OperationResult
  }
  'hosts.get': { params: void; result: HostsView }
  'hosts.save': { params: { text: string }; result: OperationResult }
  'batchrename.preview': {
    params: { folder: string; options: BatchRenameOptions }
    result: BatchRenamePreview
  }
  'batchrename.apply': {
    params: { folder: string; items: BatchRenameItem[] }
    result: OperationResult
  }
  'image.convert': {
    params: { files: string[]; format: string; outputDirectory?: string; quality: number }
    result: ImageConvertBatch
  }
  'filetools.scan': { params: { path: string }; result: OperationResult }
  'filetools.endProcess': {
    params: { processId: number; entireTree: boolean }
    result: OperationResult
  }
  'filetools.shred': { params: { paths: string[]; passes: number }; result: OperationResult }
  'filetools.shred.cancel': { params: void; result: OperationResult }
  'contextmenu.status': { params: void; result: ContextMenuStatus }
  'contextmenu.system.list': { params: void; result: SystemContextMenuEntry[] }
  'contextmenu.system.toggle': {
    params: { item: SystemContextMenuEntry; enabled: boolean }
    result: OperationResult
  }
  'contextmenu.system.delete': {
    params: { item: SystemContextMenuEntry }
    result: OperationResult
  }
  'contextmenu.custom.list': { params: void; result: ContextMenuCustomList }
  'contextmenu.custom.save': {
    params: { entry: ContextMenuEntry; index: number; apply: boolean }
    result: OperationResult
  }
  'contextmenu.custom.delete': { params: { index: number }; result: OperationResult }
  'contextmenu.win11': { params: { classic: boolean }; result: OperationResult }
  'contextmenu.backups': { params: void; result: OperationResult }
  'process.snapshot': { params: { sort: string }; result: ProcessSnapshot }
  'process.kill': { params: { pid: number; entireTree: boolean }; result: OperationResult }
  'process.openFolder': { params: { pid: number }; result: OperationResult }
  'service.snapshot': { params: void; result: ServiceSnapshot }
  'service.start': { params: { name: string }; result: OperationResult }
  'service.stop': { params: { name: string }; result: OperationResult }
  'service.restart': { params: { name: string }; result: OperationResult }
  'service.pause': { params: { name: string }; result: OperationResult }
  'service.continue': { params: { name: string }; result: OperationResult }
  'service.setStartup': { params: { name: string; mode: number }; result: OperationResult }
  'service.restartElevated': { params: { asAdmin: boolean }; result: OperationResult }
  'network.snapshot': { params: { sortByTraffic: boolean }; result: NetworkSnapshot }
  'network.ports': { params: void; result: PortRow[] }
  'network.killPort': { params: { pid: number }; result: OperationResult }
  'network.portDetail': { params: { row: PortRow }; result: PortProcessDetail }
  'network.speedStatus': { params: void; result: SpeedTestStatus }
  'network.speedStart': { params: void; result: OperationResult }
  'network.speedCancel': { params: void; result: OperationResult }
  'devenv.list': { params: void; result: DevServiceItem[] }
  'devenv.getConfig': { params: { id: string }; result: DevServiceConfig | null }
  'devenv.save': { params: { config: DevServiceConfig }; result: OperationResult }
  'devenv.remove': { params: { id: string }; result: OperationResult }
  'devenv.start': { params: { id: string }; result: OperationResult }
  'devenv.stop': { params: { id: string }; result: OperationResult }
  'devenv.log': { params: { id: string }; result: { text: string } }
  'devenv.clearLog': { params: { id: string }; result: OperationResult }
  'devenv.openLogs': { params: void; result: OperationResult }
  'devenv.openWorkingDir': { params: { id: string }; result: OperationResult }
  'lava.processes': { params: void; result: LavaProcessItem[] }
  'lava.start': { params: { name: string }; result: OperationResult }
  'lava.stop': { params: { name: string }; result: OperationResult }
  'lava.catalog': { params: void; result: CatalogCategory[] }
  'lava.downloads': { params: void; result: DownloadListResult }
  'lava.startDownload': {
    params: { url: string; fileName: string; softwareName: string; version: string }
    result: OperationResult
  }
  'lava.cancelDownload': { params: { id: string }; result: OperationResult }
  'lava.clearDownloads': {
    params: { mode: 'completed' | 'failed' | 'all' }
    result: OperationResult
  }
  'lava.openDownloaded': { params: { id: string }; result: OperationResult }
  'lava.mirrors': { params: { tool: string }; result: MirrorInfo }
  'lava.testMirrors': {
    params: { tool: string }
    result: { ok: boolean; message: string; test: MirrorTestResult | null }
  }
  'lava.configureMirror': { params: { tool: string; key: string }; result: OperationResult }
  'lava.scan': { params: void; result: InstalledEnvironment[] }
  'lava.openApps': { params: void; result: OperationResult }
  'lava.openDataRoot': { params: void; result: OperationResult }
  'lava.openMirrorsConfig': { params: void; result: OperationResult }
  'lava.openCache': { params: void; result: OperationResult }
  'lava.openEnvironmentVariables': { params: void; result: OperationResult }
  'netrepair.diagnose': { params: void; result: OperationResult }
  'netrepair.adapters': { params: void; result: AdapterView[] }
  'netrepair.dns': { params: void; result: DnsServerView[] }
  'netrepair.proxy': { params: void; result: ProxyStateView }
  'netrepair.hosts': { params: void; result: HostsStateView }
  'netrepair.history': { params: void; result: RepairHistoryEntry[] }
  'netrepair.clearHistory': { params: void; result: OperationResult }
  'netrepair.applyFix': {
    params: { fixId: string; adapterName?: string; primaryDns?: string; secondaryDns?: string }
    result: OperationResult
  }
  'netrepair.fullRepair': { params: void; result: OperationResult }
  'netrepair.connectivity': { params: { target: string }; result: ConnectivityResult }
  'arp.status': { params: void; result: ArpGuardSnapshot }
  'arp.start': { params: void; result: OperationResult }
  'arp.stop': { params: void; result: OperationResult }
  'arp.refresh': { params: void; result: OperationResult }
  'arp.bindGateways': { params: void; result: OperationResult }
  'arp.learnBaselines': { params: void; result: OperationResult }
  'arp.repairAll': { params: void; result: OperationResult }
  'arp.scanLan': { params: void; result: OperationResult }
  'arp.clearEvents': { params: void; result: OperationResult }
  'clipboard.list': {
    params: { search?: string; type?: string }
    result: { items: ClipboardEntry[]; stats: ClipboardStats }
  }
  'clipboard.stats': { params: void; result: ClipboardStats }
  'clipboard.paste': { params: { id: number }; result: OperationResult }
  'clipboard.delete': { params: { id: number }; result: OperationResult }
  'clipboard.clear': {
    params: { mode: string; type?: string }
    result: OperationResult
  }
  'clipboard.export': { params: void; result: OperationResult }
  'preview.current': { params: void; result: { paths: string[] } }
  'preview.close': { params: void; result: OperationResult }
  'preview.openLegacy': { params: { path: string }; result: OperationResult }
  'preview.load': { params: { path: string }; result: PreviewData }
  'preview.markdown': {
    params: { path: string }
    result: { ok: boolean; html?: string; encoding?: string | null; truncated?: boolean; notice?: string | null; error?: string }
  }
  'preview.saveText': {
    params: { path: string; text: string }
    result: { ok: boolean; message?: string; size?: number; error?: string }
  }
  'preview.saveHex': {
    params: { path: string; hex: string }
    result: { ok: boolean; message?: string; size?: number; error?: string }
  }
  'preview.toggleSmall': {
    params: void
    result: { ok: boolean; small: boolean }
  }
  'wifi.scan': { params: void; result: WifiScanResult }
  'files.list': { params: { path: string; kind?: string }; result: FileListResult }
  'files.url': { params: { path: string }; result: { ok: boolean; url?: string | null; error?: string } }
  'media.urls': { params: { paths: string[] }; result: { ok: boolean; items: MediaUrlItem[] } }
  'text.encodings': { params: void; result: { encodings: string[] } }
  'text.read': { params: { path: string }; result: NoteTextDocument }
  'text.write': {
    params: { path: string; text: string; encoding: string; lineEnding: string }
    result: OperationResult
  }
  'files.writeText': {
    params: { path: string; text: string; encoding: string; lineEnding: string }
    result: OperationResult
  }
  'window.state': { params: void; result: { state: string; maximized: boolean } }
  'window.minimize': { params: void; result: OperationResult }
  'window.toggleMaximize': { params: void; result: { ok: boolean; maximized: boolean } }
  'window.drag': { params: void; result: OperationResult }
  'window.close': { params: void; result: OperationResult }
  'arp.settings': {
    params: { autoStart: boolean; autoRepair: boolean; notify: boolean; intervalSeconds: number }
    result: OperationResult
  }
  'dialog.pickFiles': { params: { filter?: string }; result: { paths: string[] } }
  'shell.openFolder': { params: { path: string }; result: OperationResult }
  'dialog.pickFolder': { params: void; result: { path: string | null } }
  'dialog.saveFile': {
    params: { suggested?: string; filter?: string }
    result: { path: string | null }
  }
  'clipboard.setText': { params: { text: string }; result: OperationResult }
  'app.restartElevated': { params: void; result: OperationResult }
  'log.error': { params: { message: string; stack?: string; source?: string }; result: { ok: boolean } }
}

export type Method = keyof Api
export type Params<M extends Method> = Api[M]['params']
export type Result<M extends Method> = Api[M]['result']

export interface EventMap {
  'theme.changed': { dark: boolean; theme: ThemeName }
  toast: { message: string; level?: 'info' | 'success' | 'warning' | 'error' }
  'hotkeys.captured': { hotkey: string }
  'hotkeys.cancelled': Record<string, never>
  'hotkeys.captureError': { message: string }
  'sigxor.component.progress': { id: string; percent: number; message: string }
  'sigxor.component.done': { id: string; ok: boolean; message: string }
  'sigxor.model.progress': { kind: string; percent: number; message: string }
  'sigxor.model.done': { kind: string; ok: boolean; message: string }
  'disk.scan.done': DiskScanResult
  'disk.progress': {
    percent: number
    target: string
    processedFiles: number
    totalFiles: number
    path: string
  }
  'disk.clean.done': DiskCleanResult
  'filetools.scan.done': FileLockScanResult
  'filetools.shred.progress': ShredProgress
  'filetools.shred.done': ShredResult
  'netrepair.progress': { message: string }
  'netrepair.diagnose.done': DiagnosticReport
  'netrepair.fix.done': RepairOutcome
  'arp.scan.done': { ok: boolean; message: string }
  'preview.open': { paths: string[] }
  'preview.closed': Record<string, never>
  'window.stateChanged': { state: string; maximized: boolean }
}

export interface ProcessRow {
  name: string
  displayName: string
  processId: number
  cpuPercent: number
  cpuText: string
  workingSetBytes: number
  memoryText: string
  privateMemoryText: string
  virtualMemoryText: string
  threadCount: number
  handleCount: number
  path: string | null
  pathText: string
  startTimeText: string
  respondingText: string
}

export interface ProcessSnapshot {
  processCount: number
  totalMemoryText: string
  timestamp: string
  statusHint: string | null
  processes: ProcessRow[]
}

export interface ServiceRow {
  serviceName: string
  displayName: string
  description: string
  status: number | null
  startType: number | null
  isDelayedAutoStart: boolean
  serviceType: number
  canStop: boolean
  canPauseAndContinue: boolean
  logOnAs: string
  imagePath: string
  executablePath: string
  dependenciesText: string
  dependentsText: string
  isRunning: boolean
  isStopped: boolean
  isPaused: boolean
  isRunningOrPaused: boolean
  statusText: string
  startTypeText: string
  serviceTypeText: string
  logOnAsText: string
  imagePathText: string
  dependenciesDisplayText: string
  dependentsDisplayText: string
  statusRank: number
}

export interface ServiceSnapshot {
  services: ServiceRow[]
  timestamp: string
  totalCount: number
  runningCount: number
  stoppedCount: number
  isElevated: boolean
  statusHint: string | null
}

export interface NetworkConnection {
  protocol: string
  localEndpoint: string
  remoteEndpoint: string
  state: string
  downloadRateText: string
  uploadRateText: string
}

export interface NetworkProcess {
  processId: number
  displayName: string
  processName: string
  executablePath: string | null
  connectionCount: number
  downloadRateText: string
  uploadRateText: string
  connections: NetworkConnection[]
}

export interface NetworkSnapshot {
  timestamp: string
  totalConnections: number
  totalDownloadText: string
  totalUploadText: string
  isElevated: boolean
  statusHint: string | null
  processes: NetworkProcess[]
}

export interface PortRow {
  protocol: string
  localAddress: string
  localPort: number
  remoteAddress: string
  remotePort: number
  state: string
  processId: number
  processName: string
  localEndpoint: string
  remoteEndpoint: string
}

export interface PortProcessDetail {
  pid: string
  name: string
  exePath: string
  startTime: string
  responding: string
  cpuUsage: string
  userTime: string
  privilegedTime: string
  processorAffinity: string
  workingSet: string
  virtualMemory: string
  peakWorkingSet: string
  memoryPercent: string
  pageFaults: string
  protocol: string
  localEndpoint: string
  remoteEndpoint: string
  commandLine: string
  workingDirectory: string
  threadCount: string
  handleCount: string
  errorMessage: string
}

export interface SpeedTestProgress {
  phase: string
  percent: number
  overallPercent: number
  currentSpeedText: string
  message: string | null
}

export interface SpeedTestResult {
  downloadText: string
  uploadText: string
  pingText: string
  jitterText: string
  serverName: string
  durationText: string
  uploadMessage: string | null
}

export interface SpeedTestStatus {
  running: boolean
  progress: SpeedTestProgress | null
  result: SpeedTestResult | null
  error: string | null
}

export interface DevServiceItem {
  id: string
  name: string
  workingDirectory: string
  startCommand: string
  stopCommand: string
  processName: string
  running: boolean
  statusText: string
  canStart: boolean
  canStop: boolean
}

export interface DevServiceConfig {
  id: string
  name: string
  workingDirectory: string
  startCommand: string
  stopCommand: string
  processName: string
}

export interface LavaProcessItem {
  name: string
  displayName: string
  description: string
  status: string
  statusText: string
  statusColor: string
  processId: number | null
  canStart: boolean
  canStop: boolean
  needsInstall: boolean
}

export interface DownloadItem {
  id: string
  softwareName: string
  version: string
  fileName: string
  filePath: string
  url: string
  status: string
  statusText: string
  progress: number
  speedText: string
  sizeText: string
  startTime: string
  endTime: string
  errorMessage: string
  canOpen: boolean
  isActive: boolean
}

export interface DownloadStats {
  total: number
  completed: number
  failed: number
  downloading: number
  totalBytes: number
  totalBytesText: string
}

export interface DownloadListResult {
  items: DownloadItem[]
  stats: DownloadStats
}

export interface CatalogVersion {
  version: string
  url: string
  fileName: string
}

export interface CatalogItem {
  name: string
  description: string
  icon: string
  versions: CatalogVersion[]
}

export interface CatalogCategory {
  category: string
  items: CatalogItem[]
}

export interface MirrorToolOption {
  key: string
  label: string
}

export interface MirrorItem {
  key: string
  name: string
  url: string
  responseTimeMs: number | null
}

export interface MirrorInfo {
  tool: string
  tools: MirrorToolOption[]
  current: string | null
  mirrors: MirrorItem[]
}

export interface MirrorTestResult {
  mirrors: MirrorItem[]
  recommended: MirrorItem | null
}

export interface InstalledEnvironment {
  type: string
  name: string
  version: string
  path: string
  isInPath: boolean
}

export interface DiagnosticCheck {
  key: string
  title: string
  status: number
  summary: string
  detail: string
  fixId: string
  fixText: string
}

export interface DiagnosticReport {
  timestamp: string
  checks: DiagnosticCheck[]
  requiresAdministrator: boolean
  problemCount: number
  errorCount: number
  warningCount: number
  healthScore: number
  overviewStatus: number
  overviewText: string
  error?: string
}

export interface RepairAction {
  title: string
  detail: string
  succeeded: boolean
}

export interface RepairOutcome {
  title: string
  succeeded: boolean
  summary: string
  actions: RepairAction[]
  requiresRestart: boolean
}

export interface RepairHistoryEntry {
  id: string
  timestamp: string
  title: string
  succeeded: boolean
  summary: string
  backupPath: string
  timeText: string
}

export interface AdapterView {
  id: string
  name: string
  description: string
  enabled: boolean
  macAddress: string
  statusText: string
  ipv4Text: string
  gatewayText: string
  dnsText: string
  hasDefaultGateway: boolean
  enabledText: string
}

export interface DnsServerView {
  adapterName: string
  servers: string[]
  isPublic: boolean
  serversText: string
}

export interface ProxyStateView {
  enabled: boolean
  server: string
  bypass: string
  autoConfigUrl: string
  autoDetect: boolean
  hasResidue: boolean
}

export interface HostsStateView {
  path: string
  entryCount: number
  suspiciousCount: number
  summary: string
  lastBackupPath: string
}

export interface ConnectivityResult {
  target: string
  reachable: boolean
  elapsedMs: number
  summary: string
}

export interface ArpAdapter {
  index: number
  name: string
  description: string
  macAddress: string
  ipv4Addresses: string[]
  gatewayIp: string | null
  gatewayMac: string | null
  display: string
  gatewayDisplay: string
}

export interface ArpDevice {
  interfaceIndex: number
  interfaceName: string
  ipAddress: string
  macAddress: string
  isStatic: boolean
  isGateway: boolean
  isTrusted: boolean
  isPresent: boolean
  statusKind: string
  statusText: string
  note: string
  lastSeen: string
}

export interface ArpBinding {
  interfaceIndex: number
  interfaceName: string
  ipAddress: string
  macAddress: string
  isGateway: boolean
  boundAt: string
}

export interface ArpEvent {
  time: string
  level: number
  kind: string
  interfaceName: string
  ipAddress: string
  oldMac: string
  newMac: string
  message: string
  resolution: string
  timeText: string
  levelText: string
  levelKind: string
  macChangeText: string
}

export interface ArpGuardSnapshot {
  timestamp: string
  monitoring: boolean
  autoStart: boolean
  autoRepair: boolean
  notify: boolean
  intervalSeconds: number
  isElevated: boolean
  scanning: boolean
  scanDone: number
  scanTotal: number
  protectionKind: string
  protectionText: string
  summary: string
  gatewaySummary: string
  dangerCount: number
  warningCount: number
  trustedCount: number
  presentCount: number
  dataDirectory: string
  adapters: ArpAdapter[]
  devices: ArpDevice[]
  bindings: ArpBinding[]
  events: ArpEvent[]
}

export interface ClipboardEntry {
  id: number
  timestamp: string
  type: string
  text: string | null
  imagePath: string | null
  imageFullPath: string | null
  displayText: string
  isImage: boolean
  imageUrl: string | null
}

export interface ClipboardStats {
  total: number
  text: number
  image: number
  retentionDays: number
}

export interface PreviewEntry {
  name: string
  fullPath: string
  isDirectory: boolean
  size: number
  sizeText: string
  kind: string
  kindText: string
  modified: string
}

export interface WifiProfileInfo {
  index: number
  name: string
  password: string
  isCurrent: boolean
  needsAdmin: boolean
  isOpen: boolean
}

export interface WifiScanResult {
  ok: boolean
  error: string
  elevated: boolean
  profiles: WifiProfileInfo[]
}

export interface FileListEntry {
  name: string
  fullPath: string
  size: number
  sizeText: string
  modified: string
  kind: string
  kindText: string
}

export interface FileListResult {
  ok: boolean
  path?: string
  directory?: string
  skipped?: number
  error?: string
  entries: FileListEntry[]
}

export interface MediaUrlItem {
  path: string
  name: string
  size: number
  sizeText: string
  url: string
}

export interface NoteTextDocument {
  ok: boolean
  error?: string | null
  text: string
  encoding: string
  lineEnding: string
  size: number
  name: string
  directory: string
}
export interface PreviewData {
  ok: boolean
  error?: string
  path: string
  name: string
  directory: string
  size: number
  sizeText: string
  kind: string
  fileUrl: string | null
  text: string | null
  encoding: string | null
  hexText: string | null
  hex: string | null
  truncated: boolean
  notice: string | null
  entries: PreviewEntry[] | null
}
