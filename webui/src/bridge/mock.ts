import type { Api } from './contracts'

/** 浏览器里直接开发 UI 时的假数据，方法名与 C# 侧保持一致。 */
export function handleMockRequest(request: { id: number; method: string; params?: unknown }): unknown {
  const params = (request.params ?? {}) as Record<string, unknown>
  switch (request.method) {
    case 'app.ready':
      return {
        version: '0.0.0-dev',
        theme: 'light',
        dark: false,
        runtime: 'browser-mock',
        webUi: 'P0',
      } satisfies Api['app.ready']['result']

    case 'app.ping':
      return { value: String(params.value ?? ''), at: new Date().toISOString() }

    case 'theme.get':
      return { dark: false, theme: 'light' }

    case 'theme.set':
      return { dark: Boolean(params.dark), theme: params.dark ? 'dark' : 'light' }

    case 'catalog.get':
      return mockCatalog()

    case 'settings.get':
      return mockConfig()

    case 'settings.saveGeneral':
      return { ok: true, message: '已保存（浏览器模拟）' }

    case 'settings.saveHotkeys':
      return { ok: true, message: '快捷键已保存（浏览器模拟）' }

    case 'hotkeys.beginCapture':
      emitMockEvent('hotkeys.captured', { hotkey: 'Ctrl+Alt+D' })
      return { ok: true, message: '请按下组合键（浏览器模拟）' }

    case 'hotkeys.cancelCapture':
      emitMockEvent('hotkeys.cancelled', {})
      return { ok: true, message: '已取消（浏览器模拟）' }

    case 'sigxor.settings.get':
      return mockSigXorSettings()

    case 'sigxor.settings.save':
      return { ok: true, message: 'SigXor 设置已保存（浏览器模拟）' }

    case 'sigxor.service.status':
      return mockSigXorStatus()

    case 'sigxor.component.install':
      return { ok: true, message: '开始安装（浏览器模拟）' }

    case 'sigxor.component.remove':
      return { ok: true, message: '组件已删除（浏览器模拟）' }

    case 'sigxor.component.openFolder':
    case 'sigxor.model.openFolder':
      return { ok: true, message: '已打开目录（浏览器模拟）' }

    case 'sigxor.voice.start':
    case 'sigxor.voice.stop':
      return { ok: true, message: '语音服务操作已发送（浏览器模拟）' }

    case 'sigxor.model.download':
    case 'sigxor.model.delete':
    case 'sigxor.models.migrate':
      return { ok: true, message: '操作已开始（浏览器模拟）' }

    case 'update.check':
      return {
        ok: true,
        message: '已是最新版本（浏览器模拟）',
        currentVersion: '0.0.0-dev',
        pendingVersion: null,
        canUpdate: false,
      }

    case 'shell.openUrl':
    case 'shell.openLogs':
      return { ok: true, message: '已打开（浏览器模拟）' }

    case 'json.format':
      return { ok: true, text: String(params.text ?? ''), error: '' }

    case 'codec.convert':
      return { ok: true, text: String(params.input ?? ''), error: '' }

    case 'regex.test':
      return { ok: true, error: '', elapsedMs: 1, truncated: false, matches: [] }

    case 'textdiff.compare':
      return { ok: true, error: '', addedCount: 0, removedCount: 0, lines: [] }

    case 'hash.calculate':
      return {
        ok: true,
        message: '模拟哈希（浏览器）',
        hash: '0123456789abcdef0123456789abcdef',
        algorithm: String(params.algorithm ?? 'SHA256'),
        fileSize: '',
        elapsedMs: 1,
      }

    case 'color.convert':
      return {
        ok: true,
        error: '',
        hex: String(params.hex ?? '#3B82F6'),
        rgb: 'rgb(59, 130, 246)',
        hsl: 'hsl(217, 91%, 60%)',
        palette: ['#1D4ED8', '#2563EB', '#3B82F6', '#60A5FA', '#93C5FD'],
      }

    case 'sysinfo.get':
      return [
        { title: '操作系统', items: [{ name: '系统名称', value: 'Windows 11（浏览器模拟）' }] },
        { title: '计算机', items: [{ name: '计算机名', value: 'MOCK-PC' }] },
      ]

    case 'startup.get':
      return [
        {
          id: 'mock-entry',
          name: '示例启动项',
          command: 'C:\\Tools\\Demo.exe',
          location: '注册表',
          locationDetail: 'HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Run',
          kind: '注册表值',
          executablePath: 'C:\\Tools\\Demo.exe',
          description: '浏览器模拟',
          publisher: 'Demo',
          fileVersion: '1.0.0',
          fileExists: true,
          fileStatusText: '文件存在',
          enabled: true,
        },
      ]

    case 'startup.add':
      return { ok: true, message: '已添加（浏览器模拟）' }

    case 'startup.delete':
      return { ok: true, message: '已删除（浏览器模拟）' }

    case 'disk.scan':
      emitMockEvent('disk.scan.done', {
        ok: true,
        elapsedMs: 12,
        totalBytes: 3_500_000_000,
        totalFiles: 12000,
        warnings: [],
        drive: { available: true, totalBytes: 512_000_000_000, freeBytes: 120_000_000_000, usedBytes: 392_000_000_000, usedPercent: 76.5 },
        targets: [
          { id: 'user-temp', name: '用户临时文件', category: '临时文件', description: '浏览器模拟', requiresAdmin: false, defaultSelected: true, sizeBytes: 1_800_000_000, fileCount: 8000, exists: true, accessible: true },
          { id: 'thumbnail-cache', name: '缩略图缓存', category: '系统缓存', description: '浏览器模拟', requiresAdmin: false, defaultSelected: true, sizeBytes: 1_700_000_000, fileCount: 4000, exists: true, accessible: true },
        ],
      })
      return { ok: true, message: '开始扫描（浏览器模拟）' }

    case 'disk.clean':
      emitMockEvent('disk.clean.done', {
        ok: true,
        canceled: false,
        freedBytes: 3_500_000_000,
        deletedFiles: 12000,
        skippedFiles: 0,
        warnings: [],
        outcomes: [],
      })
      return { ok: true, message: '开始清理（浏览器模拟）' }

    case 'hosts.get':
      return {
        path: 'C:\\Windows\\System32\\drivers\\etc\\hosts',
        text: '# 浏览器模拟 hosts\\n127.0.0.1 localhost\\n',
        canWrite: true,
      }

    case 'hosts.save':
      return { ok: true, message: 'hosts 已保存（浏览器模拟）' }

    case 'batchrename.preview':
      return {
        ok: true,
        totalCount: 2,
        changedCount: 2,
        errorCount: 0,
        items: [
          { sourcePath: 'C:\\demo\\a.txt', originalName: 'a.txt', newName: 'new_a.txt', changed: true, error: null, statusText: '将重命名' },
          { sourcePath: 'C:\\demo\\b.txt', originalName: 'b.txt', newName: 'new_b.txt', changed: true, error: null, statusText: '将重命名' },
        ],
      }

    case 'batchrename.apply':
      return { ok: true, message: '已重命名 2 个文件（浏览器模拟）' }

    case 'image.convert':
      return {
        ok: true,
        successCount: 1,
        totalCount: 1,
        results: [{ input: 'C:\\demo\\a.png', output: 'C:\\demo\\a.jpg', success: true, error: null }],
      }

    case 'filetools.scan':
      emitMockEvent('filetools.scan.done', {
        ok: true,
        message: '发现 1 个进程正在占用（浏览器模拟）',
        elevated: false,
        processes: [
          {
            processId: 1234,
            name: 'Demo.exe',
            executablePath: 'C:\\Tools\\Demo.exe',
            appTypeText: '窗口程序',
            isService: false,
            isCritical: false,
            isCurrentProcess: false,
            canEnd: true,
            startTimeText: '',
            pathText: 'C:\\Tools\\Demo.exe',
          },
        ],
        warnings: [],
        registeredFileCount: 2,
        truncated: false,
      })
      return { ok: true, message: '开始检测（浏览器模拟）' }

    case 'filetools.endProcess':
      return { ok: true, message: '已结束进程（浏览器模拟）' }

    case 'filetools.shred':
      emitMockEvent('filetools.shred.progress', {
        percent: 50,
        currentPath: 'C:\\demo\\a.txt',
        fileIndex: 1,
        fileCount: 2,
        pass: 1,
        passes: 3,
      })
      emitMockEvent('filetools.shred.done', {
        ok: true,
        canceled: false,
        totalFiles: 2,
        shreddedFiles: 2,
        failedFiles: 0,
        removedDirectories: 0,
        overwrittenBytes: 1024,
        fatalError: null,
        failures: [],
        warnings: [],
      })
      return { ok: true, message: '开始粉碎（浏览器模拟）' }

    case 'filetools.shred.cancel':
      return { ok: true, message: '已请求取消（浏览器模拟）' }

    case 'contextmenu.status':
      return {
        isWindows11: true,
        isClassic: false,
        win11Status: '当前：Win11 默认一级菜单（浏览器模拟）',
        isAdmin: false,
        summary: '浏览器模拟状态',
        configPath: 'C:\\Users\\demo\\Documents\\FNSoftware\\DevEnv\\ContextMenu\\menu_configs.json',
        backupDir: 'C:\\Users\\demo\\Documents\\FNSoftware\\DevEnv\\ContextMenu\\backups',
      }

    case 'contextmenu.system.list':
      return [
        {
          id: 'verb|*|demo',
          name: '用 Demo 打开',
          keyName: 'demo',
          scope: '*',
          scopeText: '文件',
          kind: '命令',
          source: 'HKCU',
          registryPath: 'HKEY_CLASSES_ROOT\\*\\shell\\demo',
          command: '"C:\\Tools\\Demo.exe" "%1"',
          iconPath: 'C:\\Tools\\Demo.exe',
          clsid: '',
          dllPath: '',
          enabled: true,
          canToggle: true,
          note: '',
          statusText: '已启用',
        },
      ]

    case 'contextmenu.custom.list':
      return {
        configPath: 'C:\\Users\\demo\\Documents\\FNSoftware\\DevEnv\\ContextMenu\\menu_configs.json',
        backupDir: 'C:\\Users\\demo\\Documents\\FNSoftware\\DevEnv\\ContextMenu\\backups',
        isAdmin: false,
        items: [
          {
            index: 0,
            name: '用 Demo 打开',
            root: 'demo',
            path: 'C:\\Tools\\Demo.exe',
            forFiles: true,
            forDirectories: true,
            forDesktop: true,
            forDirectoryBackground: false,
            scopeText: '文件 + 文件夹 + 桌面',
            enabled: true,
          },
        ],
      }

    case 'process.snapshot':
      return {
        processCount: 1,
        totalMemoryText: '128 MB',
        timestamp: new Date().toISOString(),
        statusHint: '浏览器模拟',
        processes: [
          { name: 'demo', displayName: 'demo', processId: 1234, cpuPercent: 1.2, cpuText: '1.2 %', workingSetBytes: 134217728, memoryText: '128 MB', privateMemoryText: '100 MB', virtualMemoryText: '300 MB', threadCount: 8, handleCount: 120, path: 'C:\\Tools\\demo.exe', pathText: 'C:\\Tools\\demo.exe', startTimeText: '2026-12-11 10:00:00', respondingText: '响应' },
        ],
      }

    case 'process.kill':
    case 'process.openFolder':
      return { ok: true, message: '操作成功（浏览器模拟）' }

    case 'service.snapshot':
      return {
        timestamp: new Date().toISOString(),
        totalCount: 1,
        runningCount: 1,
        stoppedCount: 0,
        isElevated: false,
        statusHint: '浏览器模拟',
        services: [
          { serviceName: 'DemoSvc', displayName: 'Demo 服务', description: '浏览器模拟', status: 4, startType: 2, isDelayedAutoStart: false, serviceType: 16, canStop: true, canPauseAndContinue: false, logOnAs: 'LocalSystem', imagePath: '"C:\\Tools\\demo.exe"', executablePath: 'C:\\Tools\\demo.exe', dependenciesText: '', dependentsText: '', isRunning: true, isStopped: false, isPaused: false, isRunningOrPaused: true, statusText: '运行中', startTypeText: '自动', serviceTypeText: 'Win32 独立进程', logOnAsText: 'LocalSystem', imagePathText: '"C:\\Tools\\demo.exe"', dependenciesDisplayText: '无', dependentsDisplayText: '无', statusRank: 0 },
        ],
      }

    case 'service.start':
    case 'service.stop':
    case 'service.restart':
    case 'service.pause':
    case 'service.continue':
    case 'service.setStartup':
    case 'service.restartElevated':
      return { ok: true, message: '服务操作成功（浏览器模拟）' }

    case 'network.snapshot':
      return {
        timestamp: new Date().toISOString(),
        totalConnections: 1,
        totalDownloadText: '1.2 MB/s',
        totalUploadText: '200 KB/s',
        isElevated: false,
        statusHint: '浏览器模拟',
        processes: [
          { processId: 1234, displayName: 'demo', processName: 'demo', executablePath: 'C:\\Tools\\demo.exe', connectionCount: 1, downloadRateText: '1.2 MB/s', uploadRateText: '200 KB/s', connections: [{ protocol: 'TCP', localEndpoint: '127.0.0.1:50000', remoteEndpoint: '1.1.1.1:443', state: 'Established', downloadRateText: '1.2 MB/s', uploadRateText: '200 KB/s' }] },
        ],
      }

    case 'network.ports':
      return [
        { protocol: 'TCP', localAddress: '0.0.0.0', localPort: 8080, remoteAddress: '', remotePort: 0, state: 'Listen', processId: 1234, processName: 'demo', localEndpoint: '0.0.0.0:8080', remoteEndpoint: '' },
      ]

    case 'network.killPort':
      return { ok: true, message: '已结束进程（浏览器模拟）' }

    case 'network.portDetail':
      return { pid: '1234', name: 'demo', exePath: 'C:\\Tools\\demo.exe', startTime: '', responding: '响应', cpuUsage: '1%', userTime: '', privilegedTime: '', processorAffinity: '', workingSet: '128 MB', virtualMemory: '300 MB', peakWorkingSet: '', memoryPercent: '1%', pageFaults: '', protocol: 'TCP', localEndpoint: '0.0.0.0:8080', remoteEndpoint: '', commandLine: '', workingDirectory: '', threadCount: '8', handleCount: '120', errorMessage: '' }

    case 'network.speedStatus':
      return { running: false, progress: null, result: null, error: null }

    case 'network.speedStart':
    case 'network.speedCancel':
      return { ok: true, message: '测速操作已发送（浏览器模拟）' }

    case 'devenv.list':
      return [
        { id: 'demo', name: 'Demo 服务', workingDirectory: 'C:\\Tools', startCommand: 'demo.exe', stopCommand: '', processName: 'demo', running: false, statusText: '已停止', canStart: true, canStop: false },
      ]

    case 'devenv.getConfig':
      return { id: 'demo', name: 'Demo 服务', workingDirectory: 'C:\\Tools', startCommand: 'demo.exe', stopCommand: '', processName: 'demo' }

    case 'devenv.save':
    case 'devenv.remove':
    case 'devenv.start':
    case 'devenv.stop':
    case 'devenv.clearLog':
    case 'devenv.openLogs':
    case 'devenv.openWorkingDir':
      return { ok: true, message: '开发环境操作成功（浏览器模拟）' }

    case 'preview.current':
      return { paths: ['C:\demo\readme.txt'] }

    case 'preview.load':
      return {
        ok: true,
        path: String(params.path ?? 'C:\demo\readme.txt'),
        name: 'readme.txt',
        directory: 'C:\demo',
        size: 12,
        sizeText: '12 B',
        kind: 'Text',
        fileUrl: null,
        text: '浏览器模拟预览内容',
        encoding: 'utf-8',
        hexText: null,
        truncated: false,
        notice: null,
        entries: null,
      }

    case 'preview.close':
    case 'preview.openLegacy':
      return { ok: true, message: '预览操作成功（浏览器模拟）' }

    case 'clipboard.list':
      return {
        items: [
          { id: 1, timestamp: '2026-12-11 10:00:00', type: 'text', text: '浏览器模拟剪贴板文本', imagePath: null, imageFullPath: null, displayText: '2026-12-11 10:00:00\n浏览器模拟剪贴板文本', isImage: false, imageUrl: null },
        ],
        stats: { total: 1, text: 1, image: 0, retentionDays: 3 },
      }

    case 'clipboard.stats':
      return { total: 1, text: 1, image: 0, retentionDays: 3 }

    case 'clipboard.paste':
    case 'clipboard.delete':
    case 'clipboard.clear':
    case 'clipboard.export':
      return { ok: true, message: '剪贴板操作成功（浏览器模拟）' }

    case 'netrepair.diagnose':
      emitMockEvent('netrepair.diagnose.done', {
        timestamp: new Date().toISOString(),
        checks: [
          { key: 'adapter', title: '网络适配器', status: 0, summary: '已连接', detail: '', fixId: '', fixText: '' },
          { key: 'dns', title: 'DNS', status: 1, summary: '使用公共 DNS', detail: '', fixId: 'flush-dns', fixText: '刷新 DNS' },
        ],
        requiresAdministrator: false,
        problemCount: 1,
        errorCount: 0,
        warningCount: 1,
        healthScore: 92,
        overviewStatus: 1,
        overviewText: '可以联网，但存在 1 个隐患',
      })
      return { ok: true, message: '开始诊断（浏览器模拟）' }

    case 'netrepair.adapters':
      return [
        { id: 'adapter-1', name: '以太网', description: '浏览器模拟', enabled: true, macAddress: '00:11:22:33:44:55', statusText: '已连接', ipv4Text: '192.168.1.10', gatewayText: '192.168.1.1', dnsText: '1.1.1.1', hasDefaultGateway: true, enabledText: '已启用' },
      ]

    case 'netrepair.dns':
      return [{ adapterName: '以太网', servers: ['1.1.1.1'], isPublic: true, serversText: '1.1.1.1' }]

    case 'netrepair.proxy':
      return { enabled: false, server: '', bypass: '', autoConfigUrl: '', autoDetect: false, hasResidue: false }

    case 'netrepair.hosts':
      return { path: 'C:\Windows\System32\drivers\etc\hosts', entryCount: 1, suspiciousCount: 0, summary: 'Hosts 正常', lastBackupPath: '' }

    case 'netrepair.history':
      return [
        { id: '1', timestamp: new Date().toISOString(), title: '刷新 DNS 缓存', succeeded: true, summary: '完成', backupPath: '', timeText: new Date().toLocaleString() },
      ]

    case 'netrepair.clearHistory':
    case 'netrepair.applyFix':
    case 'netrepair.fullRepair':
      return { ok: true, message: '修复操作已开始（浏览器模拟）' }

    case 'netrepair.connectivity':
      return { target: String(params.target ?? 'www.baidu.com'), reachable: true, elapsedMs: 20, summary: '可达，20 ms' }

    case 'arp.status':
      return {
        timestamp: new Date().toISOString(),
        monitoring: true,
        autoStart: true,
        autoRepair: false,
        notify: true,
        intervalSeconds: 5,
        isElevated: false,
        scanning: false,
        scanDone: 0,
        scanTotal: 0,
        protectionKind: 'active',
        protectionText: 'ARP 防护运行中',
        summary: '监控已开启 · 设备 2 · 绑定 1 · 高危 0 · 警告 0',
        gatewaySummary: '以太网 · 网关 192.168.1.1 · AA:BB:CC:DD:EE:FF',
        dangerCount: 0,
        warningCount: 0,
        trustedCount: 1,
        presentCount: 2,
        dataDirectory: 'C:\Users\demo\Documents\FNSoftware\DevEnv\ArpGuard',
        adapters: [
          { index: 1, name: '以太网', description: '浏览器模拟', macAddress: '00:11:22:33:44:55', ipv4Addresses: ['192.168.1.10'], gatewayIp: '192.168.1.1', gatewayMac: 'AA:BB:CC:DD:EE:FF', display: '以太网', gatewayDisplay: '192.168.1.1 · AA:BB:CC:DD:EE:FF' },
        ],
        devices: [
          { interfaceIndex: 1, interfaceName: '以太网', ipAddress: '192.168.1.1', macAddress: 'AA:BB:CC:DD:EE:FF', isStatic: true, isGateway: true, isTrusted: true, isPresent: true, statusKind: 'trusted', statusText: '受信任', note: '', lastSeen: new Date().toISOString() },
        ],
        bindings: [
          { interfaceIndex: 1, interfaceName: '以太网', ipAddress: '192.168.1.1', macAddress: 'AA:BB:CC:DD:EE:FF', isGateway: true, boundAt: new Date().toISOString() },
        ],
        events: [],
      }

    case 'arp.start':
    case 'arp.stop':
    case 'arp.refresh':
    case 'arp.bindGateways':
    case 'arp.learnBaselines':
    case 'arp.repairAll':
    case 'arp.scanLan':
    case 'arp.clearEvents':
    case 'arp.settings':
      return { ok: true, message: 'ARP 操作成功（浏览器模拟）' }

    case 'lava.processes':
      return [
        { name: 'mysql', displayName: 'MySQL', description: '浏览器模拟', status: 'Stopped', statusText: '未运行', statusColor: '#888', processId: null, canStart: true, canStop: false, needsInstall: false },
      ]

    case 'lava.start':
    case 'lava.stop':
    case 'lava.startDownload':
    case 'lava.cancelDownload':
    case 'lava.clearDownloads':
    case 'lava.openDownloaded':
    case 'lava.configureMirror':
    case 'lava.openApps':
    case 'lava.openDataRoot':
    case 'lava.openMirrorsConfig':
    case 'lava.openCache':
    case 'lava.openEnvironmentVariables':
      return { ok: true, message: '熔岩操作成功（浏览器模拟）' }

    case 'lava.catalog':
      return [
        {
          category: '数据库',
          items: [
            { name: 'MySQL', description: '关系型数据库', icon: '', versions: [{ version: '8.4', url: 'https://example.com/mysql.zip', fileName: 'mysql.zip' }] },
          ],
        },
      ]

    case 'lava.downloads':
      return {
        items: [],
        stats: { total: 0, completed: 0, failed: 0, downloading: 0, totalBytes: 0, totalBytesText: '0 B' },
      }

    case 'lava.mirrors':
      return {
        tool: 'Pip',
        tools: [{ key: 'Pip', label: 'pip' }, { key: 'Npm', label: 'npm' }],
        current: 'official',
        mirrors: [
          { key: 'official', name: '官方源', url: 'https://pypi.org/simple', responseTimeMs: 120 },
        ],
      }

    case 'lava.testMirrors':
      return {
        ok: true,
        message: '测速完成（浏览器模拟）',
        test: {
          mirrors: [{ key: 'official', name: '官方源', url: 'https://pypi.org/simple', responseTimeMs: 120 }],
          recommended: { key: 'official', name: '官方源', url: 'https://pypi.org/simple', responseTimeMs: 120 },
        },
      }

    case 'lava.scan':
      return [
        { type: 'Python', name: 'Python 3.12', version: '3.12.4', path: 'C:\Python312', isInPath: true },
      ]

    case 'devenv.log':
      return { text: '浏览器模拟日志\n[info] demo started' }

    case 'contextmenu.system.toggle':
    case 'contextmenu.system.delete':
    case 'contextmenu.custom.save':
    case 'contextmenu.custom.delete':
    case 'contextmenu.win11':
    case 'contextmenu.backups':
      return { ok: true, message: '操作成功（浏览器模拟）' }

    case 'dialog.pickFiles':
      return { paths: [] }

    case 'dialog.pickFolder':
    case 'dialog.saveFile':
      return { path: null }

    case 'clipboard.setText':
      return { ok: true, message: '已复制（浏览器模拟）' }

    case 'app.restartElevated':
      return { ok: true, message: '已请求重启（浏览器模拟）' }

    case 'tool.open':
      return { ok: true, message: `已请求打开工具 ${String(params.id ?? '')}（浏览器模拟）` }

    case 'system.run':
      return { ok: true, message: `已请求运行系统工具 ${String(params.key ?? '')}（浏览器模拟）` }

    case 'translator.open':
      return { ok: true, message: '已请求打开熔岩翻译（浏览器模拟）' }

    case 'clipboard.open':
      return { ok: true, message: '已请求打开熔岩剪贴板（浏览器模拟）' }

    case 'window.hide':
      return { ok: true, message: '已请求隐藏主窗口（浏览器模拟）' }

    case 'legacy.openSettings':
      return { ok: true, message: '已请求打开旧设置窗口（浏览器模拟）' }

    case 'log.error':
      console.error('[webui mock]', params.message, params.stack)
      return { ok: true }

    default:
      throw new Error(`未知 bridge 方法：${request.method}`)
  }
}

function mockConfig() {
  return {
    trayIcon: true,
    selfStarting: false,
    baseEnvPath: '',
    language: 'zh-CN',
    darkMode: false,
    showWindowHotkey: 'Ctrl+Alt+D',
    clipboardHotkey: 'Ctrl+Space',
    translatorHotkey: 'Alt+Space',
  }
}

function emitMockEvent(event: string, payload: unknown) {
  window.setTimeout(() => {
    window.dispatchEvent(new MessageEvent('message', { data: { event, payload } }))
  }, 250)
}

function mockSigXorSettings() {
  return {
    textFontFamily: 'Consolas',
    textFontSize: 13,
    hexFontSize: 14,
    bytesPerRow: 16,
    backupEnabled: true,
    wordWrap: true,
    autoStartEnabled: true,
    checkUpdatesOnStartup: true,
    trayHintShown: false,
    voice: {
      shortcut: 'right-alt',
      holdThresholdSeconds: 0.4,
      engine: 'sensevoice',
      language: 'auto',
      useClipboard: true,
      typingDelay: 0.05,
      autoStartService: true,
      debugMode: false,
      saveAudioFiles: false,
    },
    capture: { enabled: true, modifier: 'alt', allowBareBacktick: false },
    preview: { openShortcut: 'Space', closeShortcut: 'Esc' },
    ui: { showNotifications: true, minimizeToTray: true, silentStart: true },
    sigXorMigrated: true,
  }
}

function mockSigXorStatus() {
  return {
    available: true,
    voiceInstalled: true,
    voiceRunning: true,
    voiceProcessing: false,
    voiceStatus: '语音服务就绪（浏览器模拟）',
    speechInstalled: true,
    speechLegacy: false,
    speechSize: 241591910,
    speechStatus: 'SenseVoice 已就绪',
    ocrReady: true,
    ocrLegacy: false,
    ocrSize: 31457280,
    ocrStatus: 'OCR 模型已就绪',
    ocrEngineInstalled: true,
    components: [
      { id: 'office', name: 'Office 预览', installed: true, version: '1.4.2', approximateBytes: 2100000 },
      { id: 'ocr', name: 'OCR 引擎', installed: true, version: '1.4.2', approximateBytes: 11700000 },
      { id: 'voice', name: '语音引擎', installed: true, version: '1.4.2', approximateBytes: 7600000 },
    ],
    shortcutHint: '语音：右 Alt；截屏：左 Alt + `；文件预览：空格；关闭预览：Esc。',
  }
}

function item(
  id: string,
  title: string,
  category: string,
  description: string,
  color: string,
  action: 'tool' | 'system' | 'translator' | 'clipboard' | 'placeholder',
) {
  return { id, title, category, description, glyph: '', color, action }
}

function mockCatalog() {
  return {
    toolCount: 21,
    generatedAt: new Date().toISOString(),
    groups: [
      {
        id: 'system',
        title: '系统工具',
        categories: [
          {
            name: '系统管理',
            items: [
              item('computer', '计算机管理', '系统管理', '综合系统管理工具', '#2563EB', 'system'),
              item('server', '服务', '系统管理', '在内置服务监控页管理 Windows 系统服务', '#2563EB', 'system'),
            ],
          },
          {
            name: '性能与监控',
            items: [
              item('task', '任务管理器', '性能与监控', '查看和管理系统进程', '#7C3AED', 'system'),
            ],
          },
        ],
      },
      {
        id: 'builtin',
        title: '内置工具',
        categories: [
          {
            name: '监控',
            items: [
              item('network', '网络监控', '监控', '按进程查看连接与速率', '#2563EB', 'tool'),
              item('processes', '进程监控', '监控', 'CPU / 内存与结束进程', '#7C3AED', 'tool'),
              item('services', '服务监控', '监控', 'Windows 服务启停与启动类型', '#0891B2', 'tool'),
            ],
          },
          {
            name: '窗口入口',
            items: [
              item('translator', '熔岩翻译', '窗口入口', '翻译剪贴板文本', '#EA580C', 'translator'),
              item('clipboard', '熔岩剪贴板', '窗口入口', '剪贴板历史与图片', '#7C3AED', 'clipboard'),
            ],
          },
        ],
      },
      {
        id: 'utility',
        title: '实用工具',
        categories: [
          {
            name: '文本与编码',
            items: [
              item('json', 'JSON 格式化器', '文本与编码', '格式化与校验 JSON', '#0891B2', 'tool'),
              item('codec', '编码工具箱', '文本与编码', '编解码 / 加解密 / 哈希 / 时间', '#4F46E5', 'tool'),
            ],
          },
          {
            name: '文件与图像',
            items: [
              item('hash', '文件哈希计算器', '文件与图像', '计算文件校验值', '#475569', 'tool'),
              item('color', '颜色工具', '文件与图像', 'HEX / RGB / HSL 互转', '#DB2777', 'tool'),
            ],
          },
          {
            name: '系统维护',
            items: [
              item('hosts', 'Hosts 文件编辑器', '系统维护', '编辑系统 hosts 解析记录', '#DC2626', 'tool'),
              item('disk-cleaner', 'C 盘清理', '系统维护', '清理临时文件与系统缓存', '#65A30D', 'tool'),
            ],
          },
        ],
      },
    ],
  }
}
