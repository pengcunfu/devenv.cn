using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Windows;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.Themes;
using DevEnv.Host.Windows;

namespace DevEnv.Host.WebShell;

/// <summary>
/// Vue 壳自检：--webui-check [report]
/// 验证窗口加载、Bridge 握手、工具菜单、设置页、主题事件、RPC 往返与 console error。
/// 跑完由 App 退出进程，不创建托盘、不抢单实例。
/// </summary>
public static class WebShellProbe
{
    public const string Argument = "--webui-check";

    /// <summary>带 SigXor 模块的完整自检：验证真实设置、服务状态与第二个 WebView2。</summary>
    public const string FullArgument = "--webui-full-check";

    public static async Task<int> RunAsync(string[] args, bool expectSigXor = false)
    {
        string reportPath = args.FirstOrDefault() is { Length: > 0 } custom
            ? custom
            : Path.Combine(Path.GetTempPath(), "webui-check.txt");

        var lines = new List<string>
        {
            $"DevEnv Vue WebUI check {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            $"report: {reportPath}",
            "",
        };
        int failures = 0;
        bool originalDark = ThemeManager.IsDark;

        void Check(string name, bool ok, string detail = "")
        {
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}{(string.IsNullOrWhiteSpace(detail) ? "" : "  (" + detail + ")")}");
            if (!ok) failures++;
        }

        WebShellWindow? window = null;
        try
        {
            await WebShellHost.PrewarmAsync(TimeSpan.FromSeconds(25));
            window = WebShellHost.Window;
            Check("主窗口创建", window is not null);
            if (window is null)
                throw new InvalidOperationException("WebShellHost.Window 为空");

            Check("WebView2 初始化", window.Bridge is not null);
            if (window.Bridge is null)
                throw new InvalidOperationException("WebShellBridge 为空");
            Check("WebView2 控件可见", window.IsBrowserVisible);

            // 诊断用：让窗口真正可见并抓一张 WebView2 画面，排除“进程正常但页面白屏”。
            window.ShowAndActivate();
            await Task.Delay(800);
            string screenshotPath = Path.Combine(Path.GetTempPath(), "webui-probe.png");
            try
            {
                await window.CapturePreviewAsync(screenshotPath);
                lines.Add($"      screenshot: {screenshotPath}");
            }
            catch (Exception ex)
            {
                lines.Add($"      screenshot failed: {ex.Message}");
            }

            string infoJson = Unwrap(await window.ExecuteScriptAsync(
                "JSON.stringify({ ready: window.__devenvReady === true, hash: location.hash, theme: document.documentElement.dataset.theme, title: document.title })"));
            using (JsonDocument info = JsonDocument.Parse(infoJson))
            {
                JsonElement root = info.RootElement;
                Check("SPA app.ready", root.GetProperty("ready").GetBoolean());
                Check("路由已加载", root.GetProperty("hash").GetString() is { Length: > 0 },
                    root.GetProperty("hash").GetString() ?? "");
                Check("主题已下发", root.GetProperty("theme").GetString() is "light" or "dark",
                    root.GetProperty("theme").GetString() ?? "");
                lines.Add($"      document.title = {root.GetProperty("title").GetString()}");
            }

            string menuJson = Unwrap(await window.ExecuteScriptAsync(
                "JSON.stringify(Array.from(document.querySelectorAll('[data-menu-group]')).map(e => (e.textContent || '').trim()))"));
            using (JsonDocument menu = JsonDocument.Parse(menuJson))
            {
                List<string> titles = menu.RootElement.EnumerateArray()
                    .Select(item => item.GetString() ?? "")
                    .ToList();
                Check("顶部菜单分组 >= 3", titles.Count >= 3, string.Join(" / ", titles));
                Check("系统工具菜单存在", titles.Contains("系统工具"));
                Check("内置工具菜单存在", titles.Contains("内置工具"));
                Check("实用工具菜单存在", titles.Contains("实用工具"));
            }

            string chromeJson = Unwrap(await window.ExecuteScriptAsync(
                "JSON.stringify({"
                + "brand: (document.querySelector('[data-testid=app-brand]')?.textContent || '').trim(),"
                + "controls: document.querySelectorAll('[data-testid=app-window-controls] button').length"
                + "})"));
            using (JsonDocument chrome = JsonDocument.Parse(chromeJson))
            {
                JsonElement root = chrome.RootElement;
                string brand = root.GetProperty("brand").GetString() ?? "";
                int controls = root.GetProperty("controls").GetInt32();
                Check("标题栏品牌与图标", brand.Contains("燧岚开发盒子"), brand);
                Check("标题栏窗口按钮", controls == 3, controls.ToString());
                Check("主窗口去掉原生标题栏", window.WindowStyle == WindowStyle.None);
            }

            await window.ExecuteScriptAsync("window.__devenvSetRoute && window.__devenvSetRoute('/settings');");
            await Task.Delay(400);
            bool settingsVisible = bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                "document.querySelector('[data-testid=settings-page]') !== null")));
            Check("设置页路由渲染", settingsVisible);

            Check("设置页「常规」页签", bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                "document.querySelector('[data-testid=settings-general-tab]') !== null"))));

            Check("切到「快捷键」页签", await ClickTabAsync(window, "快捷键"));
            Check("快捷键页渲染", bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                "document.querySelector('[data-testid=settings-hotkeys-tab]') !== null"))));

            Check("切到「语音与截屏」页签", await ClickTabAsync(window, "语音与截屏"));
            Check("语音页渲染", bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                "document.querySelector('[data-testid=settings-voice-tab]') !== null"))));

            Check("切到「服务与模型」页签", await ClickTabAsync(window, "服务与模型"));
            Check("服务页渲染", bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                "document.querySelector('[data-testid=settings-service-tab]') !== null"))));

            await window.ExecuteScriptAsync(
                "window.__probeSigxor = null; " +
                "window.__devenvInvoke('sigxor.settings.get')" +
                ".then(s => window.__probeSigxor = s)" +
                ".catch(e => window.__probeSigxor = { error: String(e) });");
            await Task.Delay(400);
            string sigxorJson = Unwrap(await window.ExecuteScriptAsync(
                "JSON.stringify(window.__probeSigxor || null)"));
            using (JsonDocument sigxor = JsonDocument.Parse(sigxorJson))
            {
                bool hasVoice = sigxor.RootElement.ValueKind == JsonValueKind.Object
                                && sigxor.RootElement.TryGetProperty("voice", out _)
                                && sigxor.RootElement.TryGetProperty("preview", out _);
                Check("SigXor 设置可读取", hasVoice);

                if (expectSigXor && hasVoice)
                {
                    bool hasTextSize = sigxor.RootElement.TryGetProperty("textFontSize", out JsonElement textSize)
                                       && textSize.ValueKind == JsonValueKind.Number
                                       && textSize.GetDouble() > 0;
                    Check("SigXor 设置包含真实字段", hasTextSize);
                }
            }

            if (expectSigXor)
            {
                await window.ExecuteScriptAsync(
                    "window.__probeService = null; " +
                    "window.__devenvInvoke('sigxor.service.status')" +
                    ".then(s => window.__probeService = s)" +
                    ".catch(e => window.__probeService = { available: false, error: String(e) });");
                await Task.Delay(600);
                string serviceJson = Unwrap(await window.ExecuteScriptAsync(
                    "JSON.stringify(window.__probeService || null)"));
                using JsonDocument service = JsonDocument.Parse(serviceJson);
                bool available = service.RootElement.ValueKind == JsonValueKind.Object
                                 && service.RootElement.TryGetProperty("available", out JsonElement availableElement)
                                 && availableElement.ValueKind == JsonValueKind.True;
                Check("SigXor 服务状态可读取", available);
            }

            if (expectSigXor)
            {
                await window.ExecuteScriptAsync(
                    "window.__probeSigxorSave = null; " +
                    "window.__devenvInvoke('sigxor.settings.get')" +
                    ".then(s => window.__devenvInvoke('sigxor.settings.save', s))" +
                    ".then(r => window.__probeSigxorSave = r)" +
                    ".catch(e => window.__probeSigxorSave = { ok: false, message: String(e) });");
                await Task.Delay(500);
                string saveJson = Unwrap(await window.ExecuteScriptAsync(
                    "JSON.stringify(window.__probeSigxorSave || null)"));
                using JsonDocument save = JsonDocument.Parse(saveJson);
                bool saved = save.RootElement.ValueKind == JsonValueKind.Object
                             && save.RootElement.TryGetProperty("ok", out JsonElement saveOk)
                             && saveOk.ValueKind == JsonValueKind.True;
                Check("SigXor 设置保存往返", saved, saveJson);
            }

            if (expectSigXor)
            {
                await window.ExecuteScriptAsync(
                    "window.__probeCatalog = null; " +
                    "window.__devenvInvoke('catalog.get')" +
                    ".then(c => window.__probeCatalog = c)" +
                    ".catch(e => window.__probeCatalog = { error: String(e) });");
                await Task.Delay(600);
                string catalogJson = Unwrap(await window.ExecuteScriptAsync(
                    "JSON.stringify(window.__probeCatalog || null)"));
                using JsonDocument catalog = JsonDocument.Parse(catalogJson);
                bool migratedRoute = false;
                bool fullCoverage = false;
                if (catalog.RootElement.ValueKind == JsonValueKind.Object
                    && catalog.RootElement.TryGetProperty("groups", out JsonElement groupsElement))
                {
                    foreach (JsonElement group in groupsElement.EnumerateArray())
                    {
                        foreach (JsonElement category in group.GetProperty("categories").EnumerateArray())
                        {
                            foreach (JsonElement item in category.GetProperty("items").EnumerateArray())
                            {
                                string id = item.GetProperty("id").GetString() ?? "";
                                string action = item.GetProperty("action").GetString() ?? "";
                                if (id == "json" && action == "route"
                                    && item.TryGetProperty("route", out JsonElement route)
                                    && route.GetString() == "/tools/json")
                                    migratedRoute = true;
                                if (id == "arp-guard" && action == "route")
                                    fullCoverage = true;
                            }
                        }
                    }
                }
                Check("已迁移工具返回 SPA 路由", migratedRoute);
                Check("工具路由覆盖到 ARP 防护", fullCoverage);
            }

            if (expectSigXor)
            {
                await window.ExecuteScriptAsync(
                    "window.__probeHotkeySave = null; " +
                    "window.__devenvInvoke('settings.get')" +
                    ".then(c => window.__devenvInvoke('settings.saveHotkeys', {" +
                    "showWindowHotkey: c.showWindowHotkey, " +
                    "clipboardHotkey: c.clipboardHotkey, " +
                    "translatorHotkey: c.translatorHotkey }))" +
                    ".then(r => window.__probeHotkeySave = r)" +
                    ".catch(e => window.__probeHotkeySave = { ok: false, message: String(e) });");
                await Task.Delay(500);
                string hotkeySaveJson = Unwrap(await window.ExecuteScriptAsync(
                    "JSON.stringify(window.__probeHotkeySave || null)"));
                using JsonDocument hotkeySave = JsonDocument.Parse(hotkeySaveJson);
                bool hotkeySaved = hotkeySave.RootElement.ValueKind == JsonValueKind.Object
                                   && hotkeySave.RootElement.TryGetProperty("ok", out JsonElement hotkeyOk)
                                   && hotkeyOk.ValueKind == JsonValueKind.True;
                Check("主热键保存往返", hotkeySaved, hotkeySaveJson);
            }

            bool captureStarted = false;
            await window.ExecuteScriptAsync(
                "window.__probeHotkey = null; " +
                "window.__devenvSubscribe('hotkeys.captured', p => window.__probeHotkey = p.hotkey || '');" +
                "window.__probeCapture = null; " +
                "window.__devenvInvoke('hotkeys.beginCapture')" +
                ".then(r => window.__probeCapture = r)" +
                ".catch(e => window.__probeCapture = { ok: false, message: String(e) });");
            await Task.Delay(600);
            string captureJson = Unwrap(await window.ExecuteScriptAsync(
                "JSON.stringify(window.__probeCapture || null)"));
            using (JsonDocument capture = JsonDocument.Parse(captureJson))
            {
                captureStarted = capture.RootElement.ValueKind == JsonValueKind.Object
                                 && capture.RootElement.TryGetProperty("ok", out JsonElement ok)
                                 && ok.ValueKind == JsonValueKind.True;
            }
            Check("快捷键录制可启动", captureStarted);

            if (expectSigXor && captureStarted)
            {
                // 完整自检：用 SendInput 注入 Ctrl+Alt+F10，验证低级钩子确实捕获了组合键。
                const int vkControl = 0x11;
                const int vkAlt = 0x12;
                const int vkF10 = 0x79;
                string captured = "";
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    if (attempt > 0)
                    {
                        await window.ExecuteScriptAsync(
                            "window.__probeHotkey = null; " +
                            "window.__devenvInvoke('hotkeys.beginCapture').catch(() => {});");
                        await Task.Delay(700);
                    }

                    KeyboardInputSender.SendKey(vkControl, keyUp: false);
                    KeyboardInputSender.SendKey(vkAlt, keyUp: false);
                    KeyboardInputSender.SendKey(vkF10, keyUp: false);
                    await Task.Delay(350);
                    KeyboardInputSender.SendKey(vkF10, keyUp: true);
                    KeyboardInputSender.SendKey(vkAlt, keyUp: true);
                    KeyboardInputSender.SendKey(vkControl, keyUp: true);
                    await Task.Delay(800);
                    captured = Unwrap(await window.ExecuteScriptAsync("window.__probeHotkey || ''"));
                    if (captured.Contains("F10", StringComparison.OrdinalIgnoreCase))
                        break;
                }
                Check("快捷键录制可捕获组合键", captured.Contains("F10", StringComparison.OrdinalIgnoreCase), captured);
            }

            await window.ExecuteScriptAsync("window.__devenvInvoke('hotkeys.cancelCapture').catch(() => {});");
            await Task.Delay(200);

            if (expectSigXor)
            {
                (string Route, string TestId)[] toolPages =
                [
                    ("/tools/json", "tool-json"),
                    ("/tools/codec", "tool-codec"),
                    ("/tools/regex", "tool-regex"),
                    ("/tools/text-diff", "tool-text-diff"),
                    ("/tools/hash", "tool-hash"),
                    ("/tools/color", "tool-color"),
                    ("/tools/sysinfo", "tool-sysinfo"),
                    ("/tools/startup", "tool-startup"),
                    ("/tools/disk-cleaner", "tool-disk-cleaner"),
                    ("/tools/hosts", "tool-hosts"),
                    ("/tools/batch-rename", "tool-batch-rename"),
                    ("/tools/image", "tool-image"),
                    ("/tools/file-tools", "tool-file-tools"),
                    ("/tools/context-menu", "tool-context-menu"),
                    ("/tools/processes", "tool-processes"),
                    ("/tools/services", "tool-services"),
                    ("/tools/network", "tool-network"),
                    ("/tools/ports", "tool-ports"),
                    ("/tools/speed", "tool-speed"),
                    ("/devenv", "devenv-workspace"),
                    ("/lava", "lava-workspace"),
                    ("/tools/net-repair", "tool-net-repair"),
                    ("/tools/arp-guard", "tool-arp-guard"),
                    ("/tools/wifi-password", "wifi-password-page"),
                    ("/tools/wx-image", "wx-image-page"),
                    ("/tools/wx-music", "wx-music-page"),
                    ("/tools/wx-video", "wx-video-page"),
                    ("/tools/wx-note", "wx-note-page"),
                    ("/clipboard", "clipboard-page"),
                ];
                foreach ((string route, string testId) in toolPages)
                {
                    await window.ExecuteScriptAsync(
                        $"window.__devenvSetRoute && window.__devenvSetRoute({JsonSerializer.Serialize(route)});");
                    bool visible = false;
                    for (var attempt = 0; attempt < 8; attempt++)
                    {
                        await Task.Delay(250);
                        visible = bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                            $"document.querySelector('[data-testid={testId}]') !== null")));
                        if (visible)
                            break;
                    }
                    Check($"工具页 {testId}", visible);
                }

                const string toolsScriptTemplate = """
                    window.__probeTools = null;
                    (async () => {
                      const r = {};
                      r.json = await window.__devenvInvoke('json.format', { text: '{"a":1}', minify: false });
                      r.codec = await window.__devenvInvoke('codec.convert', { kind: 'base64', operation: 'encode', input: 'hello' });
                      r.regex = await window.__devenvInvoke('regex.test', { pattern: '[0-9]+', input: 'abc123', ignoreCase: false, multiline: false, singleline: false });
                      r.diff = await window.__devenvInvoke('textdiff.compare', { left: 'a\nb', right: 'a\nc', ignoreCase: false, ignoreWhitespace: false });
                      r.hash = await window.__devenvInvoke('hash.calculate', { algorithm: 'SHA256', text: 'hello' });
                      r.color = await window.__devenvInvoke('color.convert', { hex: '#3B82F6' });
                      r.sysinfo = await window.__devenvInvoke('sysinfo.get');
                      r.startup = await window.__devenvInvoke('startup.get');
                      r.hosts = await window.__devenvInvoke('hosts.get');
                      r.renamePreview = await window.__devenvInvoke('batchrename.preview', {
                        folder: __RENAME__,
                        options: { prefix: 'renamed_', suffix: '', find: '', replace: '', useNumbering: false, startNumber: 1, step: 1, numberWidth: 2, numberSeparator: '_', includeExtension: false, caseMode: 0 }
                      });
                      r.renameApply = await window.__devenvInvoke('batchrename.apply', {
                        folder: __RENAME__,
                        items: r.renamePreview.items
                      });
                      window.__probeLock = null;
                      window.__probeShred = null;
                      window.__devenvSubscribe('filetools.scan.done', p => window.__probeLock = p);
                      window.__devenvSubscribe('filetools.shred.done', p => window.__probeShred = p);
                      await window.__devenvInvoke('filetools.scan', { path: __LOCK__ });
                      await window.__devenvInvoke('filetools.shred', { paths: [__SHRED__], passes: 1 });
                      r.contextStatus = await window.__devenvInvoke('contextmenu.status');
                      r.contextSystem = await window.__devenvInvoke('contextmenu.system.list');
                      r.contextCustom = await window.__devenvInvoke('contextmenu.custom.list');
                      r.process = await window.__devenvInvoke('process.snapshot', { sort: 'cpu' });
                      r.services = await window.__devenvInvoke('service.snapshot');
                      r.network = await window.__devenvInvoke('network.snapshot', { sortByTraffic: true });
                      r.ports = await window.__devenvInvoke('network.ports');
                      r.speed = await window.__devenvInvoke('network.speedStatus');
                      r.devenv = await window.__devenvInvoke('devenv.list');
                      r.lavaProcesses = await window.__devenvInvoke('lava.processes');
                      r.lavaDownloads = await window.__devenvInvoke('lava.downloads');
                      r.lavaCatalog = await window.__devenvInvoke('lava.catalog');
                      r.lavaMirrors = await window.__devenvInvoke('lava.mirrors', { tool: 'Pip' });
                      r.repairAdapters = await window.__devenvInvoke('netrepair.adapters');
                      r.repairHistory = await window.__devenvInvoke('netrepair.history');
                      r.arp = await window.__devenvInvoke('arp.status');
                      r.clipboard = await window.__devenvInvoke('clipboard.list', {});
                      window.__probeTools = r;
                    })().catch(e => window.__probeTools = { error: String(e) });
                    """;

                string renameDir = Path.Combine(
                    Path.GetTempPath(),
                    "devenv-webui-rename-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(renameDir);
                File.WriteAllText(Path.Combine(renameDir, "a.txt"), "a");
                File.WriteAllText(Path.Combine(renameDir, "b.txt"), "b");

                string lockFile = Path.Combine(
                    Path.GetTempPath(),
                    "devenv-webui-lock-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(lockFile, "lock");
                string shredFile = Path.Combine(
                    Path.GetTempPath(),
                    "devenv-webui-shred-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(shredFile, "shred");

                string toolsScript = toolsScriptTemplate
                    .Replace("__RENAME__", JsonSerializer.Serialize(renameDir))
                    .Replace("__LOCK__", JsonSerializer.Serialize(lockFile))
                    .Replace("__SHRED__", JsonSerializer.Serialize(shredFile));
                await window.ExecuteScriptAsync(toolsScript);
                await Task.Delay(25000);
                string toolsJson = Unwrap(await window.ExecuteScriptAsync(
                    "JSON.stringify(window.__probeTools || null)"));
                using JsonDocument tools = JsonDocument.Parse(toolsJson);
                JsonElement root = tools.RootElement;

                bool JsonOk(string key) => root.ValueKind == JsonValueKind.Object
                    && root.TryGetProperty(key, out JsonElement value)
                    && value.ValueKind == JsonValueKind.Object
                    && value.TryGetProperty("ok", out JsonElement ok)
                    && ok.ValueKind == JsonValueKind.True;

                Check("JSON 格式化", JsonOk("json"));
                Check("Base64 编码", JsonOk("codec")
                    && root.GetProperty("codec").GetProperty("text").GetString() == "aGVsbG8=");
                Check("正则匹配", JsonOk("regex")
                    && root.GetProperty("regex").GetProperty("matches").GetArrayLength() == 1);
                Check("文本对比", JsonOk("diff")
                    && root.GetProperty("diff").GetProperty("lines").GetArrayLength() > 0);
                Check("文本哈希", JsonOk("hash")
                    && root.GetProperty("hash").GetProperty("hash").GetString()?.Length == 64);
                Check("颜色转换", JsonOk("color")
                    && root.GetProperty("color").GetProperty("hex").GetString() == "#3B82F6");
                Check("系统信息", root.TryGetProperty("sysinfo", out JsonElement sysinfo)
                    && sysinfo.ValueKind == JsonValueKind.Array
                    && sysinfo.GetArrayLength() > 0);
                Check("启动项读取", root.TryGetProperty("startup", out JsonElement startup)
                    && startup.ValueKind == JsonValueKind.Array);
                Check("Hosts 读取", root.TryGetProperty("hosts", out JsonElement hosts)
                    && hosts.ValueKind == JsonValueKind.Object
                    && !string.IsNullOrWhiteSpace(hosts.GetProperty("path").GetString()));
                Check("批量重命名预览", root.TryGetProperty("renamePreview", out JsonElement renamePreview)
                    && renamePreview.ValueKind == JsonValueKind.Object
                    && renamePreview.GetProperty("changedCount").GetInt32() == 2);
                Check("批量重命名执行", root.TryGetProperty("renameApply", out JsonElement renameApply)
                    && renameApply.ValueKind == JsonValueKind.Object
                    && renameApply.GetProperty("ok").GetBoolean()
                    && File.Exists(Path.Combine(renameDir, "renamed_a.txt"))
                    && File.Exists(Path.Combine(renameDir, "renamed_b.txt")));

                string lockJson = Unwrap(await window.ExecuteScriptAsync(
                    "JSON.stringify(window.__probeLock || null)"));
                using (JsonDocument lockResult = JsonDocument.Parse(lockJson))
                {
                    bool lockOk = lockResult.RootElement.ValueKind == JsonValueKind.Object
                                  && lockResult.RootElement.TryGetProperty("ok", out JsonElement lockOkElement)
                                  && lockOkElement.ValueKind == JsonValueKind.True;
                    Check("文件占用检测", lockOk, lockJson);
                }

                string shredJson = Unwrap(await window.ExecuteScriptAsync(
                    "JSON.stringify(window.__probeShred || null)"));
                using (JsonDocument shredResult = JsonDocument.Parse(shredJson))
                {
                    bool shredOk = shredResult.RootElement.ValueKind == JsonValueKind.Object
                                   && shredResult.RootElement.TryGetProperty("ok", out JsonElement shredOkElement)
                                   && shredOkElement.ValueKind == JsonValueKind.True
                                   && !File.Exists(shredFile);
                    Check("文件粉碎", shredOk, shredJson);

                Check("右键菜单状态", root.TryGetProperty("contextStatus", out JsonElement contextStatus)
                    && contextStatus.ValueKind == JsonValueKind.Object
                    && !string.IsNullOrWhiteSpace(contextStatus.GetProperty("configPath").GetString()));
                Check("已有右键菜单读取", root.TryGetProperty("contextSystem", out JsonElement contextSystem)
                    && contextSystem.ValueKind == JsonValueKind.Array);
                Check("自定义右键菜单读取", root.TryGetProperty("contextCustom", out JsonElement contextCustom)
                    && contextCustom.ValueKind == JsonValueKind.Object
                    && contextCustom.TryGetProperty("items", out JsonElement contextItems)
                    && contextItems.ValueKind == JsonValueKind.Array);

                Check("进程快照", root.TryGetProperty("process", out JsonElement processSnapshot)
                    && processSnapshot.ValueKind == JsonValueKind.Object
                    && processSnapshot.GetProperty("processCount").GetInt32() > 0);
                Check("服务快照", root.TryGetProperty("services", out JsonElement serviceSnapshot)
                    && serviceSnapshot.ValueKind == JsonValueKind.Object
                    && serviceSnapshot.GetProperty("services").GetArrayLength() > 0);
                Check("网络快照", root.TryGetProperty("network", out JsonElement networkSnapshot)
                    && networkSnapshot.ValueKind == JsonValueKind.Object
                    && networkSnapshot.GetProperty("processes").ValueKind == JsonValueKind.Array);
                Check("端口列表", root.TryGetProperty("ports", out JsonElement portList)
                    && portList.ValueKind == JsonValueKind.Array);
                Check("测速状态", root.TryGetProperty("speed", out JsonElement speedStatus)
                    && speedStatus.ValueKind == JsonValueKind.Object
                    && speedStatus.TryGetProperty("running", out _));
                Check("开发环境列表", root.TryGetProperty("devenv", out JsonElement devenvList)
                    && devenvList.ValueKind == JsonValueKind.Array);
                Check("熔岩进程列表", root.TryGetProperty("lavaProcesses", out JsonElement lavaProcesses)
                    && lavaProcesses.ValueKind == JsonValueKind.Array);
                Check("熔岩下载列表", root.TryGetProperty("lavaDownloads", out JsonElement lavaDownloads)
                    && lavaDownloads.ValueKind == JsonValueKind.Object
                    && lavaDownloads.TryGetProperty("items", out _));
                Check("熔岩软件目录", root.TryGetProperty("lavaCatalog", out JsonElement lavaCatalog)
                    && lavaCatalog.ValueKind == JsonValueKind.Array);
                Check("熔岩镜像读取", root.TryGetProperty("lavaMirrors", out JsonElement lavaMirrors)
                    && lavaMirrors.ValueKind == JsonValueKind.Object
                    && lavaMirrors.TryGetProperty("tools", out _));
                Check("断网修复适配器", root.TryGetProperty("repairAdapters", out JsonElement repairAdapters)
                    && repairAdapters.ValueKind == JsonValueKind.Array);
                Check("断网修复历史", root.TryGetProperty("repairHistory", out JsonElement repairHistory)
                    && repairHistory.ValueKind == JsonValueKind.Array);
                Check("ARP 状态", root.TryGetProperty("arp", out JsonElement arpStatus)
                    && arpStatus.ValueKind == JsonValueKind.Object
                    && arpStatus.TryGetProperty("devices", out _));
                Check("剪贴板列表", root.TryGetProperty("clipboard", out JsonElement clipboardList)
                    && clipboardList.ValueKind == JsonValueKind.Object
                    && clipboardList.TryGetProperty("items", out _)
                    && clipboardList.TryGetProperty("stats", out _));

                string previewFile = Path.Combine(
                    Path.GetTempPath(),
                    "devenv-webui-preview-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(previewFile, "preview-probe-content");
                try
                {
                    if (Application.Current is App app)
                        app.SigXorModule?.ShowPreviewForPaths([previewFile]);
                    else
                        WebShellHost.ShowPreview([previewFile]);
                    bool previewPage = false;
                    bool previewText = false;
                    for (var attempt = 0; attempt < 12; attempt++)
                    {
                        await Task.Delay(300);
                        previewPage = bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                            "document.querySelector('[data-testid=preview-page]') !== null")));
                        previewText = bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                            "(document.querySelector('[data-testid=preview-page] pre')?.textContent || '').indexOf('preview-probe-content') >= 0")));
                        if (previewPage && previewText)
                            break;
                    }
                    Check("文件预览进入单页", previewPage);
                    Check("文本预览内容", previewText);
                    Check("预览去掉原生标题栏", WebShellHost.IsPreviewFrameless);
                    bool previewWindowControls = bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                        "document.querySelector('[data-testid=preview-window-controls]') !== null")));
                    Check("预览窗口按钮", previewWindowControls);
                    bool previewHomeButton = bool.Parse(Unwrap(await window.ExecuteScriptAsync(
                        "Array.from(document.querySelectorAll('[data-testid=preview-titlebar] button'))"
                        + ".some(function(b){return (b.textContent||'').indexOf('返回主页') >= 0;})")));
                    Check("预览返回主页按钮", previewHomeButton);

                    const string savedText = "preview-probe-content-saved";
                    string saveScript = """
                        window.__probeSaveResult = null;
                        window.__devenvInvoke('preview.saveText', { path: __PATH__, text: __TEXT__ })
                          .then(r => window.__probeSaveResult = r)
                          .catch(e => window.__probeSaveResult = { ok: false, error: String(e) });
                        """
                        .Replace("__PATH__", JsonSerializer.Serialize(previewFile))
                        .Replace("__TEXT__", JsonSerializer.Serialize(savedText));
                    await window.ExecuteScriptAsync(saveScript);
                    for (var attempt = 0; attempt < 20; attempt++)
                    {
                        await Task.Delay(150);
                        string pending = Unwrap(await window.ExecuteScriptAsync(
                            "JSON.stringify(window.__probeSaveResult)"));
                        if (pending != "null")
                            break;
                    }
                    Check("文本保存", File.ReadAllText(previewFile) == savedText);

                    string noteFile = Path.Combine(
                        Path.GetTempPath(),
                        "devenv-note-probe-" + Guid.NewGuid().ToString("N") + ".txt");
                    File.WriteAllText(noteFile, "note-probe");
                    try
                    {
                        string noteScript = """
                            window.__probeNote = null;
                            (async () => {
                              const read = await window.__devenvInvoke('text.read', { path: __PATH__ });
                              const write = await window.__devenvInvoke('text.write', {
                                path: __PATH__, text: 'note-saved', encoding: 'UTF-8', lineEnding: 'LF'
                              });
                              window.__probeNote = { read, write };
                            })().catch(e => window.__probeNote = { error: String(e) });
                            """.Replace("__PATH__", JsonSerializer.Serialize(noteFile));
                        await window.ExecuteScriptAsync(noteScript);
                        for (var attempt = 0; attempt < 20; attempt++)
                        {
                            await Task.Delay(100);
                            string pending = Unwrap(await window.ExecuteScriptAsync(
                                "JSON.stringify(window.__probeNote || null)"));
                            if (pending != "null")
                                break;
                        }
                        string noteJson = Unwrap(await window.ExecuteScriptAsync(
                            "JSON.stringify(window.__probeNote || null)"));
                        using (JsonDocument note = JsonDocument.Parse(noteJson))
                        {
                            JsonElement noteRoot = note.RootElement;
                            bool noteOk = noteRoot.ValueKind == JsonValueKind.Object
                                && noteRoot.TryGetProperty("read", out JsonElement readElement)
                                && readElement.GetProperty("ok").GetBoolean()
                                && noteRoot.TryGetProperty("write", out JsonElement writeElement)
                                && writeElement.GetProperty("ok").GetBoolean()
                                && File.ReadAllText(noteFile) == "note-saved";
                            Check("WxNote 文本读写", noteOk, noteJson);
                        }
                    }
                    finally
                    {
                        try { File.Delete(noteFile); } catch { /* ignore */ }
                    }

                    string typeDir = Path.Combine(
                        Path.GetTempPath(),
                        "devenv-webui-preview-types-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(typeDir);
                    string typeText = Path.Combine(typeDir, "a.txt");
                    string typePng = Path.Combine(typeDir, "a.png");
                    string typeCsv = Path.Combine(typeDir, "a.csv");
                    string typeBin = Path.Combine(typeDir, "a.bin");
                    string typeZip = Path.Combine(typeDir, "a.zip");
                    string typePdf = Path.Combine(typeDir, "a.pdf");
                    string typeSvg = Path.Combine(typeDir, "a.svg");
                    string typeAudio = Path.Combine(typeDir, "a.mp3");
                    string typeFont = Path.Combine(typeDir, "a.ttf");
                    string typeDoc = Path.Combine(typeDir, "a.docx");
                    string typeFolder = Path.Combine(typeDir, "folder");
                    File.WriteAllText(typeText, "preview types text");
                    File.WriteAllBytes(typePng, Convert.FromBase64String(
                        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII="));
                    File.WriteAllText(typeCsv, "name,value\na,1");
                    File.WriteAllBytes(typeBin, [0, 1, 2, 3, 255]);
                    using (var zip = ZipFile.Open(typeZip, ZipArchiveMode.Create))
                    {
                        using var entry = zip.CreateEntry("note.txt").Open();
                        using var writer = new StreamWriter(entry);
                        writer.Write("zip-content");
                    }
                    File.WriteAllText(typePdf, "%PDF-1.4\n%%EOF");
                    File.WriteAllText(typeSvg, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\" fill=\"red\"/></svg>");
                    File.WriteAllBytes(typeAudio, [0x49, 0x44, 0x33]);
                    File.WriteAllBytes(typeFont, [0]);
                    using (var docx = ZipFile.Open(typeDoc, ZipArchiveMode.Create))
                    {
                        static void AddDocxPart(ZipArchive archive, string name, string content)
                        {
                            using var entry = archive.CreateEntry(name).Open();
                            using var writer = new StreamWriter(entry, new UTF8Encoding(false));
                            writer.Write(content);
                        }

                        AddDocxPart(docx, "[Content_Types].xml",
                            """
                            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                              <Default Extension="xml" ContentType="application/xml"/>
                              <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                            </Types>
                            """);
                        AddDocxPart(docx, "_rels/.rels",
                            """
                            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                            </Relationships>
                            """);
                        AddDocxPart(docx, "word/document.xml",
                            """
                            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                              <w:body><w:p><w:r><w:t>DEVEMV-OFFICE-PROBE</w:t></w:r></w:p><w:sectPr/></w:body>
                            </w:document>
                            """);
                    }
                    Directory.CreateDirectory(typeFolder);
                    File.WriteAllText(Path.Combine(typeFolder, "child.txt"), "child");

                    string fileListScript = """
                        window.__probeFileList = null;
                        window.__devenvInvoke('files.list', { path: __DIR__, kind: 'image' })
                          .then(r => window.__probeFileList = r)
                          .catch(e => window.__probeFileList = { ok: false, error: String(e) });
                        """.Replace("__DIR__", JsonSerializer.Serialize(typeDir));
                    await window.ExecuteScriptAsync(fileListScript);
                    for (var attempt = 0; attempt < 20; attempt++)
                    {
                        await Task.Delay(100);
                        string pending = Unwrap(await window.ExecuteScriptAsync(
                            "JSON.stringify(window.__probeFileList || null)"));
                        if (pending != "null")
                            break;
                    }
                    string fileListJson = Unwrap(await window.ExecuteScriptAsync(
                        "JSON.stringify(window.__probeFileList || null)"));
                    using (JsonDocument fileList = JsonDocument.Parse(fileListJson))
                    {
                        JsonElement listRoot = fileList.RootElement;
                        bool listOk = listRoot.ValueKind == JsonValueKind.Object
                            && listRoot.GetProperty("ok").GetBoolean()
                            && listRoot.TryGetProperty("entries", out JsonElement listEntries)
                            && listEntries.ValueKind == JsonValueKind.Array
                            && listEntries.EnumerateArray().Any(item =>
                                item.GetProperty("name").GetString() == "a.png"
                                && item.GetProperty("kind").GetString() == "Image");
                        Check("WxImage 文件夹列表", listOk, fileListJson);
                    }

                    var previewPaths = new Dictionary<string, string>
                    {
                        ["text"] = typeText,
                        ["image"] = typePng,
                        ["csv"] = typeCsv,
                        ["binary"] = typeBin,
                        ["archive"] = typeZip,
                        ["pdf"] = typePdf,
                        ["svg"] = typeSvg,
                        ["audio"] = typeAudio,
                        ["font"] = typeFont,
                        ["document"] = typeDoc,
                        ["folder"] = typeFolder,
                    };

                    string typesScript = """
                        window.__probePreviewTypes = null;
                        (async () => {
                          const paths = __PATHS__;
                          const results = {};
                          for (const [key, path] of Object.entries(paths)) {
                            results[key] = await window.__devenvInvoke('preview.load', { path });
                          }
                          window.__probePreviewTypes = results;
                        })().catch(e => window.__probePreviewTypes = { error: String(e) });
                        """.Replace("__PATHS__", JsonSerializer.Serialize(previewPaths));

                    await window.ExecuteScriptAsync(typesScript);
                    await Task.Delay(3000);
                    string typesJson = Unwrap(await window.ExecuteScriptAsync(
                        "JSON.stringify(window.__probePreviewTypes || null)"));
                    using (JsonDocument types = JsonDocument.Parse(typesJson))
                    {
                        JsonElement typeRoot = types.RootElement;
                        string TypeKind(string key) =>
                            typeRoot.ValueKind == JsonValueKind.Object
                            && typeRoot.TryGetProperty(key, out JsonElement item)
                            && item.ValueKind == JsonValueKind.Object
                            && item.TryGetProperty("kind", out JsonElement kindElement)
                                ? kindElement.GetString() ?? ""
                                : "";
                        bool HasUrl(string key) =>
                            typeRoot.ValueKind == JsonValueKind.Object
                            && typeRoot.TryGetProperty(key, out JsonElement item)
                            && item.ValueKind == JsonValueKind.Object
                            && item.TryGetProperty("fileUrl", out JsonElement url)
                            && url.ValueKind == JsonValueKind.String
                            && !string.IsNullOrWhiteSpace(url.GetString());
                        bool HasArray(string key, string property) =>
                            typeRoot.ValueKind == JsonValueKind.Object
                            && typeRoot.TryGetProperty(key, out JsonElement item)
                            && item.ValueKind == JsonValueKind.Object
                            && item.TryGetProperty(property, out JsonElement array)
                            && array.ValueKind == JsonValueKind.Array
                            && array.GetArrayLength() > 0;

                        Check("预览类型 文本", TypeKind("text") == "Text");
                        Check("预览类型 图片", TypeKind("image") == "Image" && HasUrl("image"));
                        Check("预览类型 CSV", TypeKind("csv") == "Csv");
                        Check("预览类型 二进制", TypeKind("binary") == "Binary");
                        Check("预览类型 压缩包", TypeKind("archive") == "Archive" && HasArray("archive", "entries"));
                        Check("预览类型 PDF", TypeKind("pdf") == "Pdf" && HasUrl("pdf"));
                        Check("预览类型 SVG", TypeKind("svg") == "Svg" && HasUrl("svg"));
                        Check("预览类型 音频", TypeKind("audio") == "Audio" && HasUrl("audio"));
                        Check("预览类型 字体", TypeKind("font") == "Font" && HasUrl("font"));
                        Check("预览类型 Office", TypeKind("document") == "Document" && HasUrl("document"));
                        Check("预览类型 文件夹", TypeKind("folder") == "folder" && HasArray("folder", "entries"));
                    }

                    WebShellHost.ShowPreview([typeFolder]);
                    string treeText = "";
                    for (var attempt = 0; attempt < 12; attempt++)
                    {
                        await Task.Delay(300);
                        treeText = Unwrap(await window.ExecuteScriptAsync(
                            "(document.querySelector('[data-testid=preview-file-tree]')?.innerText || '')"));
                        if (treeText.Contains("child.txt", StringComparison.Ordinal))
                            break;
                    }
                    Check(
                        "文件夹预览显示文件树",
                        treeText.Contains("child.txt", StringComparison.Ordinal),
                        treeText.Length > 80 ? treeText[..80] : treeText);

                    await window.ExecuteScriptAsync(
                        "(() => { const row = Array.from(document.querySelectorAll("
                        + "'[data-testid=preview-file-tree] .tree-row')).find(r => "
                        + "(r.textContent || '').includes('child.txt')); row?.click(); })()");
                    string treeDetail = "";
                    for (var attempt = 0; attempt < 12; attempt++)
                    {
                        await Task.Delay(250);
                        treeDetail = Unwrap(await window.ExecuteScriptAsync(
                            "(document.querySelector('[data-testid=preview-detail] pre')?.textContent || '')"));
                        if (treeDetail.Contains("child", StringComparison.Ordinal))
                            break;
                    }
                    Check(
                        "文件树点击后在右侧预览",
                        treeDetail.Contains("child", StringComparison.Ordinal),
                        treeDetail);

                    WebShellHost.ShowPreview([typeDoc]);
                    string officeText = "";
                    for (var attempt = 0; attempt < 40; attempt++)
                    {
                        await Task.Delay(300);
                        officeText = Unwrap(await window.ExecuteScriptAsync(
                            "(document.querySelector('[data-testid=office-preview]')?.innerText || '')"));
                        if (officeText.Contains("DEVEMV-OFFICE-PROBE", StringComparison.Ordinal))
                            break;
                    }
                    Check(
                        "Office 预览渲染",
                        officeText.Contains("DEVEMV-OFFICE-PROBE", StringComparison.Ordinal),
                        officeText.Length > 80 ? officeText[..80] : officeText);

                    try { Directory.Delete(typeDir, recursive: true); } catch { /* ignore */ }
                }
                finally
                {
                    WebShellHost.ClosePreview();
                    await Task.Delay(600);
                    Check("预览关闭恢复", !WebShellHost.IsPreviewVisible);
                    try { File.Delete(previewFile); } catch { /* ignore */ }
                }
                }

                try { Directory.Delete(renameDir, recursive: true); } catch { /* ignore */ }
                try { File.Delete(lockFile); } catch { /* ignore */ }
                try { File.Delete(shredFile); } catch { /* ignore */ }
            }

            ThemeManager.Apply(true);
            string darkTheme = "";
            for (var attempt = 0; attempt < 10; attempt++)
            {
                await Task.Delay(200);
                darkTheme = Unwrap(await window.ExecuteScriptAsync(
                    "document.documentElement.dataset.theme || ''"));
                if (darkTheme == "dark")
                    break;
            }
            Check("theme.changed 事件下发深色", darkTheme == "dark", darkTheme);

            ThemeManager.Apply(false);
            string lightTheme = "";
            for (var attempt = 0; attempt < 10; attempt++)
            {
                await Task.Delay(200);
                lightTheme = Unwrap(await window.ExecuteScriptAsync(
                    "document.documentElement.dataset.theme || ''"));
                if (lightTheme == "light")
                    break;
            }
            Check("theme.changed 事件下发浅色", lightTheme == "light", lightTheme);

            await window.ExecuteScriptAsync(
                "window.__probePong = null; " +
                "window.__devenvInvoke('app.ping', { value: 'probe' })" +
                ".then(r => window.__probePong = r.value)" +
                ".catch(e => window.__probePong = 'ERR:' + (e && e.message ? e.message : e));");
            await Task.Delay(1200);
            string pong = Unwrap(await window.ExecuteScriptAsync("window.__probePong || ''"));
            if (pong != "probe")
            {
                await window.ExecuteScriptAsync(
                    "window.__probePong = null; " +
                    "window.__devenvInvoke('app.ping', { value: 'probe' })" +
                    ".then(r => window.__probePong = r.value)" +
                    ".catch(e => window.__probePong = 'ERR:' + (e && e.message ? e.message : e));");
                await Task.Delay(1200);
                pong = Unwrap(await window.ExecuteScriptAsync("window.__probePong || ''"));
            }
            Check("Bridge RPC 往返", pong == "probe", pong);

            string probeFile = Path.Combine(Path.GetTempPath(), "devenv-webui-probe.txt");
            try
            {
                File.WriteAllBytes(probeFile, Encoding.ASCII.GetBytes("0123456789abcdefghij"));
                WebShellHost.AuthorizeFile(probeFile);
                string fileUrl = "https://files.local/get?path=" + Uri.EscapeDataString(probeFile);
                string script =
                    "window.__probeFile = null; " +
                    $"fetch({JsonSerializer.Serialize(fileUrl)}, {{ headers: {{ Range: 'bytes=10-14' }} }})" +
                    ".then(r => r.text()).then(t => window.__probeFile = t)" +
                    ".catch(e => window.__probeFile = 'ERR:' + (e && e.message ? e.message : e));";
                await window.ExecuteScriptAsync(script);
                string fileText = "";
                for (var attempt = 0; attempt < 12; attempt++)
                {
                    await Task.Delay(300);
                    fileText = Unwrap(await window.ExecuteScriptAsync("window.__probeFile || ''"));
                    if (fileText == "abcde")
                        break;
                }
                Check("files.local Range 读取", fileText == "abcde", fileText);
            }
            finally
            {
                try { File.Delete(probeFile); } catch { /* ignore */ }
            }

            // 熔岩翻译与主 SPA 共用同一个 WebView2，自检只验证站点目录与 bridge 入口存在。
            Check("翻译站点目录（单 WebView）", DevEnv.Core.Services.CoreServices.Translator.GetSites().Count >= 5);

            await window.ExecuteScriptAsync("window.__devenvSetRoute && window.__devenvSetRoute('/');");

            string errorsJson = Unwrap(await window.ExecuteScriptAsync(
                "JSON.stringify(window.__devenvErrors || [])"));
            using (JsonDocument errors = JsonDocument.Parse(errorsJson))
            {
                List<string> captured = errors.RootElement.EnumerateArray()
                    .Select(item => item.GetString() ?? "")
                    .ToList();
                Check("无 JS 未捕获错误", captured.Count == 0, string.Join(" | ", captured.Take(3)));
            }

            Check("无窗口级启动错误", window.LastFailure is null, window.LastFailure ?? "");
        }
        catch (Exception ex)
        {
            Check("探针执行", false, ex.GetType().Name + ": " + ex.Message);
            lines.Add(ex.ToString());
        }
        finally
        {
            try { ThemeManager.Apply(originalDark); } catch { /* ignore */ }

            lines.Add("");
            lines.Add(failures == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({failures})");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
                File.WriteAllText(reportPath, string.Join(Environment.NewLine, lines), Encoding.UTF8);
            }
            catch
            {
                // 报告写不出去时至少让进程退出码反映失败
            }

            try
            {
                WebShellHost.Close();
            }
            catch
            {
                // 退出路径忽略
            }
        }

        return failures == 0 ? 0 : 1;
    }

    private static string Unwrap(string raw)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(raw);
            return document.RootElement.ValueKind == JsonValueKind.String
                ? document.RootElement.GetString() ?? ""
                : raw;
        }
        catch
        {
            return raw;
        }
    }

    private static async Task<bool> ClickTabAsync(WebShellWindow window, string label)
    {
        string script =
            "(function(){const label=" + JsonSerializer.Serialize(label) + ";" +
            "const el=Array.from(document.querySelectorAll('.el-tabs__item'))" +
            ".find(e=>((e.textContent||'').indexOf(label)>=0));" +
            "if(!el) return false; el.click(); return true;})()";
        bool clicked = bool.Parse(Unwrap(await window.ExecuteScriptAsync(script)));
        if (clicked)
            await Task.Delay(350);
        return clicked;
    }

    private static async Task<bool> StartHotkeyCaptureAsync(WebShellWindow window)
    {
        const string recordingCheck =
            "(function(){const b=document.querySelector('[data-testid=settings-hotkeys-tab] [data-testid=hotkey-record]');" +
            "return !!(b && ((b.textContent||'').indexOf('取消')>=0));})()";

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await ClickTabAsync(window, "快捷键");
            await Task.Delay(300);

            if (bool.Parse(Unwrap(await window.ExecuteScriptAsync(recordingCheck))))
                return true;

            await window.ExecuteScriptAsync(
                "(function(){const btn=document.querySelector('[data-testid=settings-hotkeys-tab] [data-testid=hotkey-record]'); if(btn) btn.click();})();");

            for (var poll = 0; poll < 16; poll++)
            {
                await Task.Delay(250);
                if (bool.Parse(Unwrap(await window.ExecuteScriptAsync(recordingCheck))))
                    return true;
            }
        }

        return false;
    }
}
