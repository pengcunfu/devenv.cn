using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using DevEnv.Core;
using DevEnv.Core.Codec;
using DevEnv.Core.ColorTools.Models;
using DevEnv.Core.ColorTools.Services;
using DevEnv.Core.Components;
using DevEnv.Core.DiskCleaner.Models;
using DevEnv.Core.FileTools.Models;
using DevEnv.Core.FileTools.Services;
using DevEnv.Core.ArpGuard.Models;
using DevEnv.Core.LavaEnv.Services;
using DevEnv.Core.Models;
using DevEnv.Core.NetworkRepair.Models;
using DevEnv.Core.NetworkWatch.Models;
using DevEnv.Core.ServiceWatch.Models;
using DevEnv.Core.Services;
using DevEnv.Core.SigXor;
using DevEnv.Core.SigXor.Markdown;
using DevEnv.Core.SystemInfo.Services;
using DevEnv.Core.TextTools.Models;
using DevEnv.Core.TextTools.Services;
using DevEnv.Core.Wifi.Models;
using DevEnv.Core.Wifi.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor;
using DevEnv.Host.SigXor.Services;
using DevEnv.Host.SigXor.Toolkit.Models;
using DevEnv.Host.SigXor.Toolkit.Ocr;
using DevEnv.Host.SigXor.Toolkit.Voice;
using DevEnv.Host.Themes;
using Microsoft.Web.WebView2.Core;

namespace DevEnv.Host.WebShell;

/// <summary>
/// Vue SPA 与宿主之间的进程内 JSON-RPC。
/// 传输用 WebView2 的 WebMessage：JS → C# 走 postMessage，C# → JS 走 PostWebMessageAsJson。
/// 只接受 devenv.local 的消息；预览等不可信页面不能调用这里的方法。
/// </summary>
internal sealed class WebShellBridge : IDisposable
{
    private const string AppOrigin = "https://devenv.local";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly Dictionary<string, string> CategoryColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["系统管理"] = "#2563EB",
        ["硬件与设备"] = "#0891B2",
        ["网络与安全"] = "#DC2626",
        ["性能与监控"] = "#7C3AED",
        ["文件与截图"] = "#16A34A",
        ["实用工具"] = "#0891B2",
    };

    /// <summary>已迁移到 Vue 的工具 → SPA 路由。迁移一个就加一条。</summary>
    private static readonly Dictionary<string, string> MigratedToolRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["json"] = "/tools/json",
        ["codec"] = "/tools/codec",
        ["regex"] = "/tools/regex",
        ["text-diff"] = "/tools/text-diff",
        ["hash"] = "/tools/hash",
        ["color"] = "/tools/color",
        ["sysinfo"] = "/tools/sysinfo",
        ["startup"] = "/tools/startup",
        ["disk-cleaner"] = "/tools/disk-cleaner",
        ["hosts"] = "/tools/hosts",
        ["batch-rename"] = "/tools/batch-rename",
        ["image"] = "/tools/image",
        ["file-tools"] = "/tools/file-tools",
        ["context-menu"] = "/tools/context-menu",
        ["processes"] = "/tools/processes",
        ["services"] = "/tools/services",
        ["network"] = "/tools/network",
        ["ports"] = "/tools/ports",
        ["speed"] = "/tools/speed",
        ["net-repair"] = "/tools/net-repair",
        ["arp-guard"] = "/tools/arp-guard",
        ["wx-image"] = "/tools/wx-image",
        ["wx-music"] = "/tools/wx-music",
        ["wx-video"] = "/tools/wx-video",
        ["wx-note"] = "/tools/wx-note",
        ["wifi-password"] = "/tools/wifi-password",
    };

    /// <summary>系统工具菜单里已经能直接进 Vue 页面的 key。</summary>
    private static readonly Dictionary<string, string> MigratedSystemToolRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["json_formatter"] = "/tools/json",
        ["hosts_editor"] = "/tools/hosts",
        ["hash_calculator"] = "/tools/hash",
        ["image_converter"] = "/tools/image",
    };

    private readonly CoreWebView2 _core;
    private readonly WebShellWindow _window;
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private HotkeyCaptureService? _hotkeyCapture;
    private CancellationTokenSource? _shredCts;
    private bool _disposed;

    public WebShellBridge(CoreWebView2 core, WebShellWindow window)
    {
        _core = core;
        _window = window;
        ThemeManager.ThemeChanged += OnThemeChanged;
    }

    public Task Ready => _ready.Task;

    public bool IsReady => _ready.Task.IsCompletedSuccessfully;

    public void Attach()
    {
        _core.WebMessageReceived += OnWebMessageReceived;
    }

    public void PostPreviewOpen(IReadOnlyList<string> paths) =>
        PostEvent("preview.open", new { paths });

    public void PostPreviewClosed() => PostEvent("preview.closed", new { });

    public void PostEvent(string name, object? payload)
    {
        if (_disposed) return;
        try
        {
            string json = JsonSerializer.Serialize(new { @event = name, payload }, JsonOptions);
            _core.PostWebMessageAsJson(json);
        }
        catch
        {
            // 页面正在销毁 / 进程已退出时忽略
        }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        long id = 0;
        try
        {
            // 外部翻译站注入的浮动条用 chrome.webview.postMessage 发回控制消息，
            // 来源不是 devenv.local，单独走翻译模式的白名单校验。
            if (_window.TryHandleTranslatorMessage(e.Source, e.WebMessageAsJson))
                return;

            if (!IsTrustedOrigin(e.Source))
            {
                LogError($"拒绝来源不明的 WebMessage：{e.Source}", "WebShellBridge");
                return;
            }

            JsonDocument document = JsonDocument.Parse(e.WebMessageAsJson);
            using (document)
            {
                JsonElement root = document.RootElement;
                // 兼容 JS 显式 postMessage(JSON.stringify(...)) 的情况
                if (root.ValueKind == JsonValueKind.String)
                {
                    using JsonDocument inner = JsonDocument.Parse(root.GetString() ?? "{}");
                    root = inner.RootElement.Clone();
                }

                if (!root.TryGetProperty("id", out JsonElement idElement)
                    || !idElement.TryGetInt64(out id))
                    return;
                if (!root.TryGetProperty("method", out JsonElement methodElement)
                    || methodElement.ValueKind != JsonValueKind.String)
                    return;

                string method = methodElement.GetString() ?? "";
                JsonElement? parameters = root.TryGetProperty("params", out JsonElement parametersElement)
                    ? parametersElement.Clone()
                    : null;

                object? result = await DispatchAsync(method, parameters);
                PostResult(id, result);
            }
        }
        catch (Exception ex)
        {
            LogError(ex, "WebShellBridge");
            if (id != 0)
                PostError(id, "E_HOST", ex.Message);
        }
    }

    private async Task<object?> DispatchAsync(string method, JsonElement? parameters)
    {
        switch (method)
        {
            case "app.ready":
            {
                var info = BuildInfo();
                _ready.TrySetResult(true);
                return info;
            }
            case "app.ping":
                return new { value = GetString(parameters, "value") ?? "", at = DateTimeOffset.Now.ToString("O") };

            case "theme.get":
                return ThemeResult();

            case "theme.set":
            {
                bool dark = GetBool(parameters, "dark");
                ThemeManager.Apply(dark);
                return ThemeResult();
            }

            case "catalog.get":
                return BuildCatalog();

            case "settings.get":
                return CoreServices.Settings.GetConfig();

            case "settings.saveGeneral":
            {
                AppConfig? config = parameters is { } element
                    ? JsonSerializer.Deserialize<AppConfig>(element.GetRawText(), JsonOptions)
                    : null;
                if (config is null)
                    return new OperationDto { Ok = false, Message = "缺少设置参数" };
                OperationResult saved = CoreServices.Settings.SaveGeneral(config);
                return new OperationDto { Ok = saved.Ok, Message = saved.DisplayMessage };
            }

            case "settings.saveHotkeys":
            {
                string show = GetString(parameters, "showWindowHotkey") ?? "";
                string clipboard = GetString(parameters, "clipboardHotkey") ?? "";
                string translator = GetString(parameters, "translatorHotkey") ?? "";
                OperationResult result = CoreServices.Settings.SaveHotkeys(show, clipboard, translator);
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "hotkeys.beginCapture":
            {
                _hotkeyCapture?.Dispose();
                _hotkeyCapture = null;
                var capture = new HotkeyCaptureService(_window.Dispatcher, OnHotkeyCaptured);
                if (!capture.Start())
                    return new OperationDto { Ok = false, Message = "无法安装键盘钩子，请重试" };
                _hotkeyCapture = capture;
                return new OperationDto { Ok = true, Message = "请按下组合键，Esc 取消" };
            }

            case "hotkeys.cancelCapture":
            {
                _hotkeyCapture?.Dispose();
                _hotkeyCapture = null;
                PostEvent("hotkeys.cancelled", new { });
                return new OperationDto { Ok = true, Message = "已取消录制" };
            }

            case "sigxor.settings.get":
            {
                SigXorHost? sigxor = (Application.Current as App)?.SigXorModule;
                return sigxor?.GetSettingsSnapshot() ?? new AppSettings();
            }

            case "sigxor.settings.save":
            {
                SigXorHost? sigxor = (Application.Current as App)?.SigXorModule;
                if (sigxor is null)
                    return new OperationDto { Ok = false, Message = "SigXor 模块尚未初始化" };

                AppSettings? incoming = parameters is { } element
                    ? JsonSerializer.Deserialize<AppSettings>(element.GetRawText(), JsonOptions)
                    : null;
                if (incoming is null)
                    return new OperationDto { Ok = false, Message = "缺少设置参数" };

                try
                {
                    sigxor.ApplySettings(incoming);
                    return new OperationDto { Ok = true, Message = "已保存" };
                }
                catch (Exception ex)
                {
                    return new OperationDto { Ok = false, Message = ex.Message };
                }
            }

            case "sigxor.service.status":
            {
                SigXorHost? sigxor = (Application.Current as App)?.SigXorModule;
                return sigxor is null
                    ? new { available = false, components = Array.Empty<object>() }
                    : BuildSigXorStatus(sigxor);
            }

            case "sigxor.component.install":
            {
                ComponentDefinition? definition = ComponentCatalog.Find(GetString(parameters, "id"));
                if (definition is null)
                    return new OperationDto { Ok = false, Message = "未知组件" };
                _ = InstallComponentAsync(definition);
                return new OperationDto { Ok = true, Message = $"开始安装 {definition.DisplayName}" };
            }

            case "sigxor.component.remove":
                return RemoveComponent(GetString(parameters, "id") ?? "");

            case "sigxor.component.openFolder":
                return OpenComponentFolder(GetString(parameters, "id") ?? "");

            case "sigxor.voice.start":
            {
                SigXorHost? sigxor = (Application.Current as App)?.SigXorModule;
                if (sigxor is null)
                    return new OperationDto { Ok = false, Message = "SigXor 模块尚未初始化" };
                sigxor.StartVoiceService();
                return new OperationDto { Ok = true, Message = "正在启动语音服务" };
            }

            case "sigxor.voice.stop":
            {
                SigXorHost? sigxor = (Application.Current as App)?.SigXorModule;
                if (sigxor is null)
                    return new OperationDto { Ok = false, Message = "SigXor 模块尚未初始化" };
                sigxor.StopVoiceService();
                return new OperationDto { Ok = true, Message = "已停止语音服务" };
            }

            case "sigxor.model.download":
            {
                string kind = GetString(parameters, "kind") ?? "";
                if (kind is not ("speech" or "ocr"))
                    return new OperationDto { Ok = false, Message = "未知模型类型" };
                _ = DownloadModelAsync(kind);
                return new OperationDto { Ok = true, Message = "开始下载模型" };
            }

            case "sigxor.model.delete":
                return DeleteModel(GetString(parameters, "kind") ?? "");

            case "sigxor.model.openFolder":
                return OpenModelFolder(GetString(parameters, "kind") ?? "");

            case "sigxor.models.migrate":
                _ = MigrateModelsAsync();
                return new OperationDto { Ok = true, Message = "开始迁移旧版模型" };

            case "json.format":
            {
                string text = GetString(parameters, "text") ?? "";
                bool minify = GetBool(parameters, "minify");
                OperationResult result = CoreServices.Utility.FormatJson(text, minify);
                return result.Ok
                    ? new { ok = true, text = result.Message ?? "", error = "" }
                    : new { ok = false, text = "", error = result.DisplayMessage };
            }

            case "codec.convert":
            {
                string kind = (GetString(parameters, "kind") ?? "").ToLowerInvariant();
                string operation = (GetString(parameters, "operation") ?? "").ToLowerInvariant();
                string input = GetString(parameters, "input") ?? "";
                string encoding = GetString(parameters, "encoding") ?? "UTF-8";
                string password = GetString(parameters, "password") ?? "";
                string algorithm = GetString(parameters, "algorithm") ?? "SHA256";
                bool useMilliseconds = GetBool(parameters, "useMilliseconds");

                CodecResult result = kind switch
                {
                    "base64" => operation == "decode"
                        ? CodecToolkit.Base64Decode(input, encoding)
                        : CodecToolkit.Base64Encode(input, encoding),
                    "url" => operation == "decode"
                        ? CodecToolkit.UrlDecode(input)
                        : CodecToolkit.UrlEncode(input),
                    "hex" => operation == "decode"
                        ? CodecToolkit.HexDecode(input, encoding)
                        : CodecToolkit.HexEncode(input, encoding),
                    "unicode" => operation == "decode"
                        ? CodecToolkit.UnicodeDecode(input)
                        : CodecToolkit.UnicodeEncode(input),
                    "html" => operation == "decode"
                        ? CodecToolkit.HtmlDecode(input)
                        : CodecToolkit.HtmlEncode(input),
                    "aes" => operation == "decode"
                        ? CodecToolkit.AesDecrypt(input, password, encoding)
                        : CodecToolkit.AesEncrypt(input, password, encoding),
                    "xor" => operation == "decode"
                        ? CodecToolkit.XorDecryptHex(input, password, encoding)
                        : CodecToolkit.XorCrypt(input, password, encoding),
                    "hash" => CodecToolkit.HashText(input, algorithm, encoding),
                    "time" => operation switch
                    {
                        "todate" => CodecToolkit.UnixToDateTime(input, useMilliseconds),
                        "tounix" => CodecToolkit.DateTimeToUnix(input, useMilliseconds),
                        _ => CodecToolkit.NowTimestamps(),
                    },
                    _ => CodecResult.Fail("未知的编码工具类型"),
                };

                return new { ok = result.Ok, text = result.Text, error = result.Error };
            }

            case "regex.test":
            {
                RegexOptions options = RegexOptions.None;
                if (GetBool(parameters, "ignoreCase")) options |= RegexOptions.IgnoreCase;
                if (GetBool(parameters, "multiline")) options |= RegexOptions.Multiline;
                if (GetBool(parameters, "singleline")) options |= RegexOptions.Singleline;

                RegexTestResult result = new RegexTesterService().Test(
                    GetString(parameters, "pattern"),
                    GetString(parameters, "input"),
                    options);

                return new
                {
                    ok = result.Ok,
                    error = result.Error,
                    elapsedMs = result.ElapsedMs,
                    truncated = result.Truncated,
                    matches = result.Matches.Select(match => new
                    {
                        index = match.Index,
                        length = match.Length,
                        value = match.Value,
                        groups = match.Groups,
                    }),
                };
            }

            case "textdiff.compare":
            {
                TextDiffResult result = new TextDiffService().Compare(
                    GetString(parameters, "left"),
                    GetString(parameters, "right"),
                    GetBool(parameters, "ignoreCase"),
                    GetBool(parameters, "ignoreWhitespace"));

                return new
                {
                    ok = result.Ok,
                    error = result.Error,
                    addedCount = result.AddedCount,
                    removedCount = result.RemovedCount,
                    lines = result.Lines.Select(line => new
                    {
                        kind = line.Kind.ToString(),
                        oldLine = line.OldLineNumber,
                        newLine = line.NewLineNumber,
                        text = line.Text,
                    }),
                };
            }

            case "hash.calculate":
            {
                (OperationResult result, HashResultView? hash) = await CoreServices.Utility.CalculateHashAsync(
                    GetString(parameters, "algorithm"),
                    GetString(parameters, "path"),
                    GetString(parameters, "text"));

                return new
                {
                    ok = result.Ok,
                    message = result.DisplayMessage,
                    hash = hash?.Hash,
                    algorithm = hash?.Algorithm,
                    fileSize = hash?.FileSize,
                    elapsedMs = hash?.ElapsedMs ?? 0,
                };
            }

            case "color.convert":
            {
                ColorValue color;
                string? error;
                string? hex = GetString(parameters, "hex");
                if (!string.IsNullOrWhiteSpace(hex))
                {
                    if (!ColorToolkit.TryParse(hex, out color, out error))
                        return new { ok = false, error = error ?? "无法识别该颜色", hex = "", rgb = "", hsl = "", palette = Array.Empty<string>() };
                }
                else
                {
                    color = new ColorValue(
                        (byte)Math.Clamp(GetLong(parameters, "a", 255), 0, 255),
                        (byte)Math.Clamp(GetLong(parameters, "r"), 0, 255),
                        (byte)Math.Clamp(GetLong(parameters, "g"), 0, 255),
                        (byte)Math.Clamp(GetLong(parameters, "b"), 0, 255));
                }

                return new
                {
                    ok = true,
                    error = "",
                    hex = color.Hex,
                    rgb = color.RgbText,
                    hsl = ColorToolkit.HslText(color),
                    palette = ColorToolkit.GetPalette(color).Select(item => item.Hex).ToList(),
                };
            }

            case "sysinfo.get":
            {
                IReadOnlyList<DevEnv.Core.SystemInfo.Models.SystemInfoGroup> groups =
                    await Task.Run(() => new SystemInfoService().Collect());
                return groups;
            }

            case "startup.get":
                return CoreServices.Startup.GetEntries();

            case "startup.add":
            {
                OperationResult result = CoreServices.Startup.Add(
                    GetString(parameters, "name"),
                    GetString(parameters, "command"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "startup.delete":
            {
                OperationResult result = CoreServices.Startup.Delete(GetString(parameters, "id") ?? "");
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "disk.scan":
                _ = ScanDiskAsync();
                return new OperationDto { Ok = true, Message = "开始扫描" };

            case "disk.clean":
            {
                List<string> ids = GetStringArray(parameters, "ids");
                long totalBytes = GetLong(parameters, "totalBytes");
                int totalFiles = (int)GetLong(parameters, "totalFiles");
                _ = CleanDiskAsync(ids, totalBytes, totalFiles);
                return new OperationDto { Ok = true, Message = "开始清理" };
            }

            case "hosts.get":
                return CoreServices.Utility.ReadHosts();

            case "hosts.save":
            {
                OperationResult result = CoreServices.Utility.SaveHosts(GetString(parameters, "text") ?? "");
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "dialog.pickFiles":
            {
                string filter = GetString(parameters, "filter") ?? "所有文件|*.*";
                string[]? paths = HostCallbacks.PickFiles?.Invoke(filter);
                return new { paths = paths ?? [] };
            }

            case "dialog.pickFolder":
            {
                string? path = HostCallbacks.PickFolder?.Invoke();
                return new { path };
            }

            case "dialog.saveFile":
            {
                string? path = HostCallbacks.SaveFile?.Invoke(
                    GetString(parameters, "suggested") ?? "file.txt",
                    GetString(parameters, "filter") ?? "所有文件|*.*");
                return new { path };
            }

            case "clipboard.setText":
            {
                HostCallbacks.SetClipboardText?.Invoke(GetString(parameters, "text") ?? "");
                return new OperationDto { Ok = true, Message = "已复制" };
            }

            case "app.restartElevated":
            {
                HostCallbacks.RestartElevated?.Invoke(true);
                return new OperationDto { Ok = true, Message = "正在以管理员身份重启" };
            }

            case "batchrename.preview":
            {
                string folder = GetString(parameters, "folder") ?? "";
                BatchRenameOptions options = parameters is JsonElement element
                    && element.TryGetProperty("options", out JsonElement optionsElement)
                    ? JsonSerializer.Deserialize<BatchRenameOptions>(optionsElement.GetRawText(), JsonOptions)
                      ?? new BatchRenameOptions()
                    : new BatchRenameOptions();

                BatchRenamePreview preview = new BatchRenameService().Preview(folder, options);
                return new
                {
                    ok = true,
                    totalCount = preview.TotalCount,
                    changedCount = preview.ChangedCount,
                    errorCount = preview.ErrorCount,
                    items = preview.Items.Select(item => new
                    {
                        sourcePath = item.SourcePath,
                        originalName = item.OriginalName,
                        newName = item.NewName,
                        changed = item.Changed,
                        error = item.Error,
                        statusText = item.StatusText,
                    }),
                };
            }

            case "batchrename.apply":
            {
                string folder = GetString(parameters, "folder") ?? "";
                if (parameters is not JsonElement element
                    || !element.TryGetProperty("items", out JsonElement itemsElement))
                    return new OperationDto { Ok = false, Message = "缺少预览结果，请先预览" };

                List<BatchRenameItem>? items = JsonSerializer.Deserialize<List<BatchRenameItem>>(
                    itemsElement.GetRawText(), JsonOptions);
                if (items is null || items.Count == 0)
                    return new OperationDto { Ok = false, Message = "没有需要重命名的文件" };

                OperationResult result = new BatchRenameService().Apply(folder, items);
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "image.convert":
            {
                List<string> files = GetStringArray(parameters, "files");
                if (files.Count == 0)
                    return new OperationDto { Ok = false, Message = "请先选择图片" };

                string format = GetString(parameters, "format") ?? "png";
                string? outputDirectory = GetString(parameters, "outputDirectory");
                int quality = (int)GetLong(parameters, "quality", 95);

                ImageConvertBatch batch = await CoreServices.Utility.ConvertImagesAsync(
                    files,
                    format,
                    string.IsNullOrWhiteSpace(outputDirectory) ? null : outputDirectory,
                    quality);

                return new
                {
                    ok = true,
                    successCount = batch.SuccessCount,
                    totalCount = batch.Results.Count,
                    results = batch.Results.Select(item => new
                    {
                        input = item.Input,
                        output = item.Output,
                        success = item.Success,
                        error = item.Error,
                    }),
                };
            }

            case "filetools.scan":
            {
                string path = GetString(parameters, "path") ?? "";
                _ = ScanFileLocksAsync(path);
                return new OperationDto { Ok = true, Message = "开始检测占用" };
            }

            case "filetools.endProcess":
            {
                int processId = (int)GetLong(parameters, "processId");
                OperationResult result = CoreServices.FileUnlock.EndProcess(
                    processId,
                    GetBool(parameters, "entireTree"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "filetools.shred":
            {
                List<string> paths = GetStringArray(parameters, "paths");
                int passes = (int)GetLong(parameters, "passes", 3);
                if (paths.Count == 0)
                    return new OperationDto { Ok = false, Message = "请先添加要粉碎的文件或文件夹" };
                _ = ShredFilesAsync(paths, passes);
                return new OperationDto { Ok = true, Message = "开始粉碎" };
            }

            case "filetools.shred.cancel":
            {
                _shredCts?.Cancel();
                return new OperationDto { Ok = true, Message = "正在取消粉碎" };
            }

            case "contextmenu.status":
            {
                ContextMenuService service = CoreServices.ContextMenu;
                return new
                {
                    isWindows11 = service.IsWindows11,
                    isClassic = service.IsWin11MenuDisabled,
                    win11Status = service.Win11StatusText,
                    isAdmin = service.IsAdmin(),
                    summary = service.GetStatusSummary(),
                    configPath = ContextMenuService.ConfigFilePath,
                    backupDir = Path.Combine(ContextMenuService.UserDataDirectory, "backups"),
                };
            }

            case "contextmenu.system.list":
                return CoreServices.ContextMenu.GetSystemEntries();

            case "contextmenu.system.toggle":
            {
                SystemContextMenuItem? item = parameters is JsonElement element
                    && element.TryGetProperty("item", out JsonElement itemElement)
                    ? JsonSerializer.Deserialize<SystemContextMenuItem>(itemElement.GetRawText(), JsonOptions)
                    : null;
                if (item is null)
                    return new OperationDto { Ok = false, Message = "缺少菜单项" };
                bool enabled = GetBool(parameters, "enabled");
                OperationResult result = await Task.Run(
                    () => CoreServices.ContextMenu.SetSystemEntryEnabled(item, enabled));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "contextmenu.system.delete":
            {
                SystemContextMenuItem? item = parameters is JsonElement element
                    && element.TryGetProperty("item", out JsonElement itemElement)
                    ? JsonSerializer.Deserialize<SystemContextMenuItem>(itemElement.GetRawText(), JsonOptions)
                    : null;
                if (item is null)
                    return new OperationDto { Ok = false, Message = "缺少菜单项" };
                OperationResult result = await Task.Run(
                    () => CoreServices.ContextMenu.DeleteSystemEntry(item));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "contextmenu.custom.list":
            {
                ContextMenuService service = CoreServices.ContextMenu;
                var items = service.GetEntries()
                    .Select((entry, index) => new
                    {
                        index,
                        name = entry.Name,
                        root = entry.Root,
                        path = entry.Path,
                        forFiles = entry.ForFiles,
                        forDirectories = entry.ForDirectories,
                        forDirectoryBackground = entry.ForDirectoryBackground,
                        forDesktop = entry.ForDesktop,
                        scopeText = entry.ScopeText,
                        enabled = service.IsEntryEnabled(entry),
                    })
                    .ToList();

                return new
                {
                    configPath = ContextMenuService.ConfigFilePath,
                    backupDir = Path.Combine(ContextMenuService.UserDataDirectory, "backups"),
                    isAdmin = service.IsAdmin(),
                    items,
                };
            }

            case "contextmenu.custom.save":
            {
                ContextMenuEntry? entry = parameters is JsonElement element
                    && element.TryGetProperty("entry", out JsonElement entryElement)
                    ? JsonSerializer.Deserialize<ContextMenuEntry>(entryElement.GetRawText(), JsonOptions)
                    : null;
                if (entry is null)
                    return new OperationDto { Ok = false, Message = "缺少菜单配置" };

                int index = (int)GetLong(parameters, "index", -1);
                bool apply = GetBool(parameters, "apply");
                ContextMenuService service = CoreServices.ContextMenu;

                if (string.IsNullOrWhiteSpace(entry.Root))
                    entry.Root = service.GenerateUniqueRoot(entry.Name);

                ContextMenuEntry? previous = index >= 0
                    ? service.GetEntries().ElementAtOrDefault(index)
                    : null;
                if (previous is not null
                    && !string.Equals(previous.Root, entry.Root, StringComparison.OrdinalIgnoreCase))
                {
                    await Task.Run(() => service.RemoveEntryFromSystem(previous));
                }

                OperationResult saved = service.SaveEntry(entry, index >= 0 ? index : null);
                if (!saved.Ok)
                    return new OperationDto { Ok = false, Message = saved.DisplayMessage };

                if (!apply)
                    return new OperationDto { Ok = true, Message = "配置已保存（未写入注册表）" };

                OperationResult applied = await Task.Run(() => service.ApplyEntry(entry));
                return new OperationDto { Ok = applied.Ok, Message = applied.DisplayMessage };
            }

            case "contextmenu.custom.delete":
            {
                int index = (int)GetLong(parameters, "index", -1);
                ContextMenuService service = CoreServices.ContextMenu;
                IReadOnlyList<ContextMenuEntry> entries = service.GetEntries();
                if (index < 0 || index >= entries.Count)
                    return new OperationDto { Ok = false, Message = "找不到要删除的配置" };

                ContextMenuEntry entry = entries[index];
                OperationResult removed = await Task.Run(() => service.RemoveEntryFromSystem(entry));
                OperationResult deleted = service.DeleteEntry(index);
                string message = deleted.Ok
                    ? (removed.Ok ? "已删除并从注册表移除" : $"配置已删除，注册表移除失败：{removed.DisplayMessage}")
                    : deleted.DisplayMessage;
                return new OperationDto { Ok = deleted.Ok, Message = message };
            }

            case "contextmenu.win11":
            {
                bool classic = GetBool(parameters, "classic");
                OperationResult result = await Task.Run(
                    () => CoreServices.ContextMenu.SetWin11ClassicMenu(classic));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "contextmenu.backups":
            {
                string directory = Path.Combine(ContextMenuService.UserDataDirectory, "backups");
                Directory.CreateDirectory(directory);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
                return new OperationDto { Ok = true, Message = "已打开备份目录" };
            }

            case "process.snapshot":
            {
                string sort = GetString(parameters, "sort") ?? "cpu";
                ProcessSnapshotView snapshot = await Task.Run(
                    () => CoreServices.Processes.GetSnapshot(sort));
                return snapshot;
            }

            case "process.kill":
            {
                OperationResult result = CoreServices.Processes.Kill(
                    (int)GetLong(parameters, "pid"),
                    GetBool(parameters, "entireTree"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "process.openFolder":
            {
                OperationResult result = CoreServices.Processes.OpenFolder((int)GetLong(parameters, "pid"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "service.snapshot":
            {
                ServiceSnapshot snapshot = await Task.Run(
                    () => CoreServices.WindowsServices.GetSnapshot());
                return snapshot;
            }

            case "service.start":
            case "service.stop":
            case "service.restart":
            case "service.pause":
            case "service.continue":
            {
                string name = GetString(parameters, "name") ?? "";
                string action = method;
                OperationResult result = await Task.Run(() => action switch
                {
                    "service.start" => CoreServices.WindowsServices.Start(name),
                    "service.stop" => CoreServices.WindowsServices.Stop(name),
                    "service.restart" => CoreServices.WindowsServices.Restart(name),
                    "service.pause" => CoreServices.WindowsServices.Pause(name),
                    _ => CoreServices.WindowsServices.Continue(name),
                });
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "service.setStartup":
            {
                string name = GetString(parameters, "name") ?? "";
                int mode = (int)GetLong(parameters, "mode");
                OperationResult result = await Task.Run(
                    () => CoreServices.WindowsServices.SetStartupType(
                        name, (ServiceStartupMode)Math.Clamp(mode, 0, 3)));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "service.restartElevated":
            {
                OperationResult result = CoreServices.WindowsServices.RestartElevated(
                    GetBool(parameters, "asAdmin"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "network.snapshot":
            {
                NetworkSnapshotView snapshot = await Task.Run(
                    () => CoreServices.Network.GetSnapshot(GetBool(parameters, "sortByTraffic", true)));
                return snapshot;
            }

            case "network.ports":
            {
                IReadOnlyList<PortRowView> ports = await Task.Run(
                    () => CoreServices.Network.GetPorts());
                return ports;
            }

            case "network.killPort":
            {
                OperationResult result = CoreServices.Network.KillPortProcess((int)GetLong(parameters, "pid"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "network.portDetail":
            {
                PortRowView? row = parameters is JsonElement element
                    && element.TryGetProperty("row", out JsonElement rowElement)
                    ? JsonSerializer.Deserialize<PortRowView>(rowElement.GetRawText(), JsonOptions)
                    : null;
                if (row is null)
                    return new OperationDto { Ok = false, Message = "缺少端口行" };
                ProcessDetailInfo detail = await Task.Run(
                    () => CoreServices.Network.GetPortProcessDetail(row));
                return detail;
            }

            case "network.speedStatus":
                return CoreServices.Network.GetSpeedTestStatus();

            case "network.speedStart":
            {
                OperationResult result = CoreServices.Network.StartSpeedTest();
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "network.speedCancel":
                CoreServices.Network.CancelSpeedTest();
                return new OperationDto { Ok = true, Message = "正在取消测速" };

            case "devenv.list":
                return CoreServices.DevEnvServices.GetServices();

            case "devenv.getConfig":
            {
                string id = GetString(parameters, "id") ?? "";
                return CoreServices.DevEnvServices.GetConfig(id);
            }

            case "devenv.save":
            {
                DevServiceConfig? config = parameters is JsonElement element
                    && element.TryGetProperty("config", out JsonElement configElement)
                    ? JsonSerializer.Deserialize<DevServiceConfig>(configElement.GetRawText(), JsonOptions)
                    : null;
                if (config is null)
                    return new OperationDto { Ok = false, Message = "缺少服务配置" };
                OperationResult result = CoreServices.DevEnvServices.Save(config);
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "devenv.remove":
            {
                OperationResult result = CoreServices.DevEnvServices.Remove(GetString(parameters, "id") ?? "");
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "devenv.start":
            case "devenv.stop":
            {
                string id = GetString(parameters, "id") ?? "";
                string action = method;
                OperationResult result = await Task.Run(() =>
                    action == "devenv.start"
                        ? CoreServices.DevEnvServices.Start(id)
                        : CoreServices.DevEnvServices.Stop(id));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "devenv.log":
                return new { text = CoreServices.DevEnvServices.GetLogText(GetString(parameters, "id") ?? "") };

            case "devenv.clearLog":
                CoreServices.DevEnvServices.ClearLog(GetString(parameters, "id") ?? "");
                return new OperationDto { Ok = true, Message = "已清空日志" };

            case "devenv.openLogs":
            {
                OperationResult result = CoreServices.DevEnvServices.OpenLogsDirectory();
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "devenv.openWorkingDir":
            {
                OperationResult result = CoreServices.DevEnvServices.OpenWorkingDirectory(
                    GetString(parameters, "id") ?? "");
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "lava.processes":
                return CoreServices.Lava.GetProcesses();

            case "lava.start":
            case "lava.stop":
            {
                string name = GetString(parameters, "name") ?? "";
                string action = method;
                OperationResult result = await (action == "lava.start"
                    ? CoreServices.Lava.StartProcessAsync(name)
                    : CoreServices.Lava.StopProcessAsync(name));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "lava.catalog":
                return CoreServices.Lava.GetSoftwareCatalog();

            case "lava.downloads":
                return CoreServices.Lava.GetDownloads();

            case "lava.startDownload":
            {
                OperationResult result = await CoreServices.Lava.StartDownloadAsync(
                    GetString(parameters, "url"),
                    GetString(parameters, "fileName"),
                    GetString(parameters, "softwareName") ?? "software",
                    GetString(parameters, "version") ?? "");
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "lava.cancelDownload":
            {
                CoreServices.Lava.CancelDownload(GetString(parameters, "id") ?? "");
                return new OperationDto { Ok = true, Message = "已取消下载" };
            }

            case "lava.clearDownloads":
            {
                string mode = (GetString(parameters, "mode") ?? "completed").ToLowerInvariant();
                if (mode == "failed") CoreServices.Lava.ClearFailedDownloads();
                else if (mode == "all") CoreServices.Lava.ClearAllDownloads();
                else CoreServices.Lava.ClearCompletedDownloads();
                return new OperationDto { Ok = true, Message = "已清理下载记录" };
            }

            case "lava.openDownloaded":
            {
                OperationResult result = CoreServices.Lava.OpenDownloadedFile(GetString(parameters, "id") ?? "");
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "lava.mirrors":
                return await CoreServices.Lava.GetMirrorsAsync(GetString(parameters, "tool"));

            case "lava.testMirrors":
            {
                (OperationResult operation, MirrorTestResult? test) =
                    await CoreServices.Lava.TestMirrorsAsync(GetString(parameters, "tool"));
                return new { ok = operation.Ok, message = operation.DisplayMessage, test };
            }

            case "lava.configureMirror":
            {
                OperationResult result = await CoreServices.Lava.ConfigureMirrorAsync(
                    GetString(parameters, "tool"),
                    GetString(parameters, "key"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "lava.scan":
                return await CoreServices.Lava.ScanAsync();

            case "lava.openApps":
                return ToOperation(CoreServices.Lava.OpenAppsDirectory());
            case "lava.openDataRoot":
                return ToOperation(CoreServices.Lava.OpenDataRoot());
            case "lava.openMirrorsConfig":
                return ToOperation(CoreServices.Lava.OpenMirrorsConfigFile());
            case "lava.openCache":
                return ToOperation(CoreServices.Lava.OpenCacheDirectory());
            case "lava.openEnvironmentVariables":
                return ToOperation(CoreServices.Lava.OpenEnvironmentVariables());

            case "clipboard.list":
            {
                string? search = GetString(parameters, "search");
                string? type = GetString(parameters, "type");
                var entries = CoreServices.Clipboard.GetEntries(search, type)
                    .Select(entry =>
                    {
                        string? imageUrl = null;
                        if (entry.IsImage && entry.ImageFullPath is { } path)
                        {
                            _window.FileServer?.Authorize(path);
                            imageUrl = "https://files.local/get?path=" + Uri.EscapeDataString(path);
                        }

                        return new
                        {
                            id = entry.Id,
                            timestamp = entry.Timestamp,
                            type = entry.Type,
                            text = entry.Text,
                            imagePath = entry.ImagePath,
                            imageFullPath = entry.ImageFullPath,
                            displayText = entry.DisplayText,
                            isImage = entry.IsImage,
                            imageUrl,
                        };
                    })
                    .ToList();
                return new { items = entries, stats = CoreServices.Clipboard.GetStats() };
            }

            case "clipboard.stats":
                return CoreServices.Clipboard.GetStats();

            case "clipboard.paste":
            {
                OperationResult result = CoreServices.Clipboard.Paste((long)GetLong(parameters, "id"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "clipboard.delete":
            {
                OperationResult result = CoreServices.Clipboard.Delete((long)GetLong(parameters, "id"));
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "clipboard.clear":
            {
                int removed = CoreServices.Clipboard.Clear(
                    GetString(parameters, "mode") ?? "all",
                    GetString(parameters, "type"));
                return new OperationDto { Ok = true, Message = removed > 0 ? $"已删除 {removed} 条" : "没有符合条件的记录" };
            }

            case "clipboard.export":
            {
                OperationResult result = CoreServices.Clipboard.Export();
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "netrepair.diagnose":
                _ = DiagnoseNetworkAsync();
                return new OperationDto { Ok = true, Message = "开始诊断" };

            case "netrepair.adapters":
                return CoreServices.NetworkRepair.GetAdapters();

            case "netrepair.dns":
                return CoreServices.NetworkRepair.GetDnsServers();

            case "netrepair.proxy":
                return CoreServices.NetworkRepair.GetProxy();

            case "netrepair.hosts":
                return CoreServices.NetworkRepair.GetHosts();

            case "netrepair.history":
                return CoreServices.NetworkRepair.GetHistory();

            case "netrepair.clearHistory":
                CoreServices.NetworkRepair.ClearHistory();
                return new OperationDto { Ok = true, Message = "已清除修复历史" };

            case "netrepair.applyFix":
                _ = ApplyNetworkFixAsync(
                    GetString(parameters, "fixId") ?? "",
                    GetString(parameters, "adapterName"),
                    GetString(parameters, "primaryDns"),
                    GetString(parameters, "secondaryDns"));
                return new OperationDto { Ok = true, Message = "开始修复" };

            case "netrepair.fullRepair":
                _ = ApplyNetworkFixAsync("full-repair", null, null, null);
                return new OperationDto { Ok = true, Message = "开始一键修复" };

            case "netrepair.connectivity":
                return await CoreServices.NetworkRepair.TestConnectivityAsync(
                    GetString(parameters, "target") ?? "www.baidu.com");

            case "arp.status":
                return CoreServices.ArpGuard.GetSnapshot();

            case "arp.start":
                CoreServices.ArpGuard.StartMonitoring();
                return new OperationDto { Ok = true, Message = "ARP 防护已开启" };

            case "arp.stop":
                CoreServices.ArpGuard.StopMonitoring();
                return new OperationDto { Ok = true, Message = "ARP 防护已停止" };

            case "arp.refresh":
                CoreServices.ArpGuard.RefreshNow();
                return new OperationDto { Ok = true, Message = "已刷新" };

            case "arp.bindGateways":
                return ToOperation(CoreServices.ArpGuard.BindGateways());

            case "arp.learnBaselines":
                return ToOperation(CoreServices.ArpGuard.LearnBaselines());

            case "arp.repairAll":
                return ToOperation(CoreServices.ArpGuard.RepairAll());

            case "arp.scanLan":
                _ = ScanLanArpAsync();
                return new OperationDto { Ok = true, Message = "开始扫描局域网" };

            case "arp.clearEvents":
                return ToOperation(CoreServices.ArpGuard.ClearEvents());

            case "arp.settings":
            {
                if (parameters is JsonElement element && element.ValueKind == JsonValueKind.Object)
                {
                    if (element.TryGetProperty("autoStart", out JsonElement autoStart))
                        CoreServices.ArpGuard.SetAutoStart(autoStart.ValueKind == JsonValueKind.True);
                    if (element.TryGetProperty("autoRepair", out JsonElement autoRepair))
                        CoreServices.ArpGuard.SetAutoRepair(autoRepair.ValueKind == JsonValueKind.True);
                    if (element.TryGetProperty("notify", out JsonElement notify))
                        CoreServices.ArpGuard.SetNotify(notify.ValueKind == JsonValueKind.True);
                    if (element.TryGetProperty("intervalSeconds", out JsonElement interval)
                        && interval.TryGetInt32(out int seconds))
                        CoreServices.ArpGuard.SetIntervalSeconds(seconds);
                }
                return new OperationDto { Ok = true, Message = "设置已保存" };
            }

            case "preview.current":
                return new { paths = _window.PreviewPaths };

            case "preview.close":
                _window.ExitPreviewMode();
                return new OperationDto { Ok = true, Message = "已关闭预览" };

            case "preview.toggleSmall":
                return new { ok = true, small = _window.TogglePreviewSmall() };

            case "wifi.scan":
            {
                WifiScanResult result = await WifiPasswordService.ScanAsync();
                return new
                {
                    ok = result.Ok,
                    error = result.Error,
                    elevated = result.Elevated,
                    profiles = result.Profiles,
                };
            }

            case "files.list":
            {
                string path = GetString(parameters, "path") ?? "";
                string filter = GetString(parameters, "kind") ?? "all";
                if (!Directory.Exists(path))
                    return new { ok = false, error = "文件夹不存在", entries = Array.Empty<object>() };

                var entries = new List<FileEntry>();
                int skipped = 0;
                try
                {
                    foreach (string file in Directory.EnumerateFiles(path))
                    {
                        try
                        {
                            ContentKind kind = FileTypeDetector.ByExtension(Path.GetExtension(file));
                            if (!MatchesFileKind(filter, kind))
                                continue;
                            var info = new FileInfo(file);
                            entries.Add(new FileEntry
                            {
                                Name = info.Name,
                                FullPath = info.FullName,
                                Length = info.Length,
                                LastWriteTime = info.LastWriteTime,
                                Kind = kind,
                            });
                            if (entries.Count >= 3000)
                                break;
                        }
                        catch
                        {
                            skipped++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    return new { ok = false, error = ex.Message, entries = Array.Empty<object>() };
                }

                var ordered = entries
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(entry => new
                    {
                        name = entry.Name,
                        fullPath = entry.FullPath,
                        size = entry.Length,
                        sizeText = entry.SizeText,
                        modified = entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),
                        kind = entry.Kind.ToString(),
                        kindText = entry.KindText,
                    })
                    .ToList();
                return new
                {
                    ok = true,
                    path = Path.GetFullPath(path),
                    directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "",
                    entries = ordered,
                    skipped,
                };
            }

            case "files.url":
            {
                string path = GetString(parameters, "path") ?? "";
                if (!File.Exists(path))
                    return new { ok = false, error = "文件不存在", url = (string?)null };
                _window.FileServer?.Authorize(path);
                return new
                {
                    ok = true,
                    url = "https://files.local/get?path=" + Uri.EscapeDataString(path),
                };
            }

            case "media.urls":
            {
                var items = new List<object>();
                if (parameters is JsonElement element
                    && element.TryGetProperty("paths", out JsonElement pathsElement)
                    && pathsElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in pathsElement.EnumerateArray())
                    {
                        string path = item.GetString() ?? "";
                        if (!File.Exists(path))
                            continue;
                        try
                        {
                            _window.FileServer?.Authorize(path);
                            var info = new FileInfo(path);
                            items.Add(new
                            {
                                path = info.FullName,
                                name = info.Name,
                                size = info.Length,
                                sizeText = FileEntry.FormatSize(info.Length),
                                url = "https://files.local/get?path=" + Uri.EscapeDataString(info.FullName),
                            });
                        }
                        catch
                        {
                            // 单个文件失败时跳过
                        }
                    }
                }
                return new { ok = true, items };
            }

            case "text.encodings":
                return new { encodings = NoteTextService.EncodingNames };

            case "text.read":
            {
                string path = GetString(parameters, "path") ?? "";
                return NoteTextService.Read(path);
            }

            case "text.write":
            case "files.writeText":
            {
                string path = GetString(parameters, "path") ?? "";
                string text = GetString(parameters, "text") ?? "";
                string encoding = GetString(parameters, "encoding") ?? "UTF-8";
                string lineEnding = GetString(parameters, "lineEnding") ?? "CRLF";
                (bool Ok, string Error) saved = NoteTextService.Write(path, text, encoding, lineEnding);
                return new OperationDto { Ok = saved.Ok, Message = saved.Error };
            }

            case "preview.openLegacy":
            {
                string path = GetString(parameters, "path") ?? "";
                if (Application.Current is App app && !string.IsNullOrWhiteSpace(path))
                    app.SigXorModule?.ShowPreviewForPaths([path], forceLegacy: true);
                _window.ExitPreviewMode();
                return new OperationDto { Ok = true, Message = "已在旧预览窗口中打开" };
            }

            case "preview.load":
                return BuildPreview(GetString(parameters, "path") ?? "");

            case "preview.markdown":
                return BuildMarkdown(GetString(parameters, "path") ?? "");

            case "preview.saveText":
                return await SavePreviewTextAsync(parameters);

            case "preview.saveHex":
                return await SavePreviewHexAsync(parameters);

            case "update.check":
            {
                OperationResult result = await CoreServices.Update.CheckAsync();
                UpdateStatusView status = CoreServices.Update.GetStatus();
                return new
                {
                    ok = result.Ok,
                    message = result.DisplayMessage,
                    currentVersion = status.CurrentVersion,
                    pendingVersion = status.PendingVersion,
                    canUpdate = status.CanUpdate,
                };
            }

            case "shell.openUrl":
            {
                string url = GetString(parameters, "url") ?? "";
                if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? target)
                    || target.Scheme is not ("http" or "https"))
                    return new OperationDto { Ok = false, Message = "只允许打开 http/https 链接" };
                Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
                return new OperationDto { Ok = true, Message = "已在默认浏览器打开" };
            }

            case "shell.openFolder":
            {
                string path = GetString(parameters, "path") ?? "";
                if (!Directory.Exists(path))
                    return new OperationDto { Ok = false, Message = "文件夹不存在" };
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
                return new OperationDto { Ok = true, Message = "已在资源管理器中打开" };
            }

            case "shell.openLogs":
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevEnv");
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                return new OperationDto { Ok = true, Message = "已打开日志目录" };
            }

            case "tool.open":
            {
                string id = GetString(parameters, "id") ?? "";
                if (string.IsNullOrWhiteSpace(id))
                    return new OperationDto { Ok = false, Message = "缺少工具 id" };
                if (MigratedToolRoutes.TryGetValue(id, out string? route))
                {
                    _window.SetRoute(route);
                    return new OperationDto { Ok = true, Message = "已切换到工具页面" };
                }
                return new OperationDto { Ok = false, Message = $"未知工具：{id}" };
            }

            case "system.run":
            {
                string key = GetString(parameters, "key") ?? "";
                if (string.IsNullOrWhiteSpace(key))
                    return new OperationDto { Ok = false, Message = "缺少系统工具 key" };
                OperationResult result = CoreServices.Shortcuts.RunSystemTool(key);
                return new OperationDto { Ok = result.Ok, Message = result.DisplayMessage };
            }

            case "translator.open":
            {
                string? text = GetString(parameters, "text");
                _window.OpenTranslator(new TranslatorRequest
                {
                    Visible = true,
                    FillClipboard = string.IsNullOrEmpty(text),
                    Text = string.IsNullOrEmpty(text) ? null : text,
                });
                return new OperationDto { Ok = true, Message = "已打开熔岩翻译" };
            }

            case "clipboard.open":
            {
                _window.SetRoute("/clipboard");
                return new OperationDto { Ok = true, Message = "已打开熔岩剪贴板" };
            }

            case "window.hide":
            {
                _ = _window.Dispatcher.BeginInvoke(new Action(_window.Hide));
                return new OperationDto { Ok = true, Message = "已隐藏主窗口" };
            }

            case "window.close":
            {
                // 与原生关闭按钮一致：常规状态收起主窗口，预览模式退出预览。
                _ = _window.Dispatcher.BeginInvoke(new Action(_window.CloseFromChrome));
                return new OperationDto { Ok = true, Message = "已关闭主窗口" };
            }

            case "window.state":
                return new
                {
                    state = _window.WindowState switch
                    {
                        WindowState.Minimized => "minimized",
                        WindowState.Maximized => "maximized",
                        _ => "normal",
                    },
                    maximized = _window.WindowState == WindowState.Maximized,
                };

            case "window.minimize":
            {
                _ = _window.Dispatcher.BeginInvoke(new Action(_window.MinimizeWindow));
                return new OperationDto { Ok = true, Message = "已最小化" };
            }

            case "window.toggleMaximize":
            {
                bool maximized = _window.ToggleMaximize();
                return new { ok = true, maximized };
            }

            case "window.drag":
            {
                // 先返回结果，再进入系统移动循环，避免 RPC 响应被模态拖拽阻塞。
                _ = _window.Dispatcher.BeginInvoke(
                    new Action(_window.BeginWindowDrag), DispatcherPriority.Input);
                return new OperationDto { Ok = true, Message = "开始拖动" };
            }

            case "log.error":
            {
                string message = GetString(parameters, "message") ?? "unknown";
                string? stack = GetString(parameters, "stack");
                string? source = GetString(parameters, "source");
                LogError($"{message}{Environment.NewLine}{stack}", source ?? "WebUI");
                return new { ok = true };
            }

            default:
                throw new InvalidOperationException($"未知 bridge 方法：{method}");
        }
    }

    private static bool MatchesFileKind(string filter, ContentKind kind) => filter.ToLowerInvariant() switch
    {
        "image" => kind is ContentKind.Image or ContentKind.Svg,
        "audio" => kind is ContentKind.Audio,
        "video" => kind is ContentKind.Video,
        "text" => kind is ContentKind.Text or ContentKind.Code
            or ContentKind.Markdown or ContentKind.Csv or ContentKind.WebPage,
        _ => true,
    };

    private WebShellInfoDto BuildInfo()
    {
        string version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        string runtime;
        try
        {
            runtime = "WebView2 " + (CoreWebView2Environment.GetAvailableBrowserVersionString() ?? "unknown");
        }
        catch
        {
            runtime = "WebView2 unknown";
        }

        return new WebShellInfoDto
        {
            Version = version,
            Theme = ThemeManager.IsDark ? "dark" : "light",
            Dark = ThemeManager.IsDark,
            Runtime = runtime,
            WebUi = "P0",
        };
    }

    private static object ThemeResult() => new
    {
        dark = ThemeManager.IsDark,
        theme = ThemeManager.IsDark ? "dark" : "light",
    };

    private static CatalogDto BuildCatalog()
    {
        Dictionary<string, string> tools = ToolCatalog.Tools
            .ToDictionary(tool => tool.Id, tool => tool.Title, StringComparer.OrdinalIgnoreCase);

        return new CatalogDto
        {
            Groups =
            [
                BuildSystemGroup(),
                BuildDefinitionGroup("builtin", "内置工具", ToolCatalog.BuiltinDefinitions, tools),
                BuildDefinitionGroup("utility", "实用工具", ToolCatalog.UtilityDefinitions, tools),
            ],
            ToolCount = tools.Count,
            GeneratedAt = DateTimeOffset.Now.ToString("O"),
        };
    }

    private static CatalogGroupDto BuildSystemGroup()
    {
        List<ToolInfo> tools = CoreServices.Shortcuts.GetSystemTools().ToList();
        List<CatalogCategoryDto> categories = tools
            .GroupBy(tool => tool.Category, StringComparer.OrdinalIgnoreCase)
            .Select(group => new CatalogCategoryDto
            {
                Name = group.Key,
                Items = group.Select(tool => new CatalogItemDto
                {
                    Id = tool.Key,
                    Title = tool.Name,
                    Category = tool.Category,
                    Description = tool.Description,
                    Glyph = "",
                    Color = CategoryColors.GetValueOrDefault(tool.Category, "#2563EB"),
                    Action = MigratedSystemToolRoutes.TryGetValue(tool.Key, out string? route) ? "route" : "system",
                    Route = MigratedSystemToolRoutes.GetValueOrDefault(tool.Key),
                }).ToList(),
            })
            .ToList();

        return new CatalogGroupDto
        {
            Id = "system",
            Title = "系统工具",
            Categories = categories,
        };
    }

    private static CatalogGroupDto BuildDefinitionGroup(
        string id,
        string title,
        IReadOnlyList<(string Key, string Name, string Category, string Description, string Glyph, string Color)> definitions,
        IReadOnlyDictionary<string, string> tools)
    {
        List<CatalogCategoryDto> categories = definitions
            .GroupBy(definition => definition.Category, StringComparer.OrdinalIgnoreCase)
            .Select(group => new CatalogCategoryDto
            {
                Name = group.Key,
                Items = group.Select(definition => new CatalogItemDto
                {
                    Id = definition.Key,
                    Title = definition.Name,
                    Category = definition.Category,
                    Description = definition.Description,
                    Glyph = definition.Glyph,
                    Color = definition.Color,
                    Action = MigratedToolRoutes.TryGetValue(definition.Key, out string? route)
                        ? "route"
                        : definition.Key switch
                        {
                            "translator" => "translator",
                            "clipboard" => "clipboard",
                            _ => tools.ContainsKey(definition.Key) ? "tool" : "placeholder",
                        },
                    Route = MigratedToolRoutes.GetValueOrDefault(definition.Key),
                }).ToList(),
            })
            .ToList();

        return new CatalogGroupDto
        {
            Id = id,
            Title = title,
            Categories = categories,
        };
    }

    private void OnHotkeyCaptured(HotkeyCaptureResult result)
    {
        _hotkeyCapture = null;
        if (result.Success)
        {
            PostEvent("hotkeys.captured", new { hotkey = result.Hotkey });
        }
        else if (result.Cancelled)
        {
            PostEvent("hotkeys.cancelled", new { });
        }
        else
        {
            PostEvent("hotkeys.captureError", new { message = result.Error ?? "快捷键无效" });
        }
    }

    private static object BuildSigXorStatus(SigXorHost sigxor)
    {
        var components = ComponentCatalog.All
            .Select(definition =>
            {
                string? version = CoreServices.Components.GetInstalledVersion(definition.Id);
                return new
                {
                    id = definition.Id,
                    name = definition.DisplayName,
                    installed = version is not null,
                    version,
                    approximateBytes = definition.ApproximateBytes,
                };
            })
            .ToList();

        return new
        {
            available = true,
            voiceInstalled = CoreServices.Components.IsInstalled(ComponentCatalog.Voice),
            voiceRunning = sigxor.IsVoiceServiceRunning,
            voiceProcessing = sigxor.IsVoiceServiceProcessing,
            voiceStatus = sigxor.VoiceStatusMessage,
            speechInstalled = SpeechModelManager.IsInstalled,
            speechLegacy = SpeechModelManager.IsUsingLegacy,
            speechSize = SpeechModelManager.GetSizeOnDisk(),
            speechStatus = SpeechModelManager.StatusText,
            ocrReady = OcrModelManager.IsReady,
            ocrLegacy = OcrModelManager.IsUsingLegacy,
            ocrSize = OcrModelManager.GetSizeOnDisk(),
            ocrStatus = OcrModelManager.StatusText,
            ocrEngineInstalled = CoreServices.Components.IsInstalled(ComponentCatalog.Ocr),
            components,
            shortcutHint = sigxor.CurrentShortcutHint,
        };
    }

    private async Task InstallComponentAsync(ComponentDefinition definition)
    {
        var progress = new Progress<ComponentProgress>(item =>
            PostEventSafe("sigxor.component.progress", new
            {
                id = definition.Id,
                percent = item.Percent,
                message = item.Message,
            }));

        try
        {
            await CoreServices.ComponentsInstaller.InstallAsync(definition.Id, progress);
            if (CoreServices.Components.GetDirectory(definition.Id) is { } directory)
                ComponentLoader.Register(directory);
            PostEventSafe("sigxor.component.done", new
            {
                id = definition.Id,
                ok = true,
                message = $"{definition.DisplayName} 安装完成",
            });
        }
        catch (Exception ex)
        {
            PostEventSafe("sigxor.component.done", new
            {
                id = definition.Id,
                ok = false,
                message = ex.Message,
            });
        }
    }

    private object BuildPreview(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new { ok = false, error = "缺少路径" };

        if (Directory.Exists(path))
        {
            List<FileEntry> folderEntries = FileSystemService.Enumerate(path);
            return new
            {
                ok = true,
                path,
                name = new DirectoryInfo(path).Name,
                directory = Directory.GetParent(path)?.FullName ?? "",
                size = 0,
                sizeText = "",
                kind = "folder",
                fileUrl = (string?)null,
                text = (string?)null,
                encoding = (string?)null,
                hexText = (string?)null,
                truncated = false,
                notice = (string?)null,
                entries = MapFolderEntries(folderEntries),
            };
        }

        if (!File.Exists(path))
            return new { ok = false, error = "文件不存在" };

        ContentKind kind = FileTypeDetector.Detect(path);
        var info = new FileInfo(path);
        string? fileUrl = null;
        string? text = null;
        string? encodingName = null;
        string? hexText = null;
        string? hex = null;
        string? notice = null;
        bool truncated = false;
        object? entries = null;

        if (kind is ContentKind.Image or ContentKind.Svg or ContentKind.Audio
            or ContentKind.Video or ContentKind.Pdf or ContentKind.Font or ContentKind.WebPage)
        {
            _window.FileServer?.Authorize(path);
            fileUrl = "https://files.local/get?path=" + Uri.EscapeDataString(path);
        }

        switch (kind)
        {
            case ContentKind.Text:
            case ContentKind.Code:
            case ContentKind.Markdown:
            case ContentKind.WebPage:
            case ContentKind.Csv:
            {
                (string? text, string? encoding) loaded = TryReadPreviewText(path, out notice);
                text = loaded.text;
                encodingName = loaded.encoding;
                break;
            }
            case ContentKind.Binary:
            {
                try
                {
                    const int maxBytes = 64 * 1024;
                    using var stream = new FileStream(
                        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    int count = (int)Math.Min(stream.Length, maxBytes);
                    var bytes = new byte[count];
                    stream.ReadExactly(bytes);
                    hexText = FormatHex(bytes);
                    hex = Convert.ToHexString(bytes);
                    truncated = stream.Length > maxBytes;
                }
                catch (Exception ex)
                {
                    notice = ex.Message;
                }
                break;
            }
            case ContentKind.Archive:
            {
                ArchiveListing listing = ArchiveListingService.List(path);
                entries = listing.Entries.Select(entry => new
                {
                    name = entry.Path,
                    fullPath = string.Empty,
                    isDirectory = entry.IsDirectory,
                    size = entry.Size ?? 0,
                    sizeText = entry.Size is { } size ? FileEntry.FormatSize(size) : "",
                    kind = entry.IsDirectory ? "Folder" : "File",
                    kindText = entry.IsDirectory ? "文件夹" : "文件",
                    modified = entry.Modified?.ToString("yyyy-MM-dd HH:mm:ss") ?? "",
                }).ToList();
                notice = listing.Notice;
                break;
            }
            case ContentKind.Document:
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                bool supported = extension is
                    ".docx" or ".docm" or
                    ".xlsx" or ".xlsm" or ".xls" or
                    ".pptx" or ".pptm";
                if (!supported)
                {
                    notice = "此 Office 格式暂不支持内置网页预览，可用旧预览窗口打开。";
                    break;
                }

                _window.FileServer?.Authorize(path);
                fileUrl = "https://files.local/get?path=" + Uri.EscapeDataString(path);
                break;
            }
            case ContentKind.Unknown:
                notice = "无法识别此文件类型。";
                break;
        }

        return new
        {
            ok = true,
            path,
            name = info.Name,
            directory = info.DirectoryName ?? "",
            size = info.Length,
            sizeText = FileEntry.FormatSize(info.Length),
            kind = kind.ToString(),
            fileUrl,
            text,
            encoding = encodingName,
            hexText,
            hex,
            truncated,
            notice,
            entries,
        };
    }

    private async Task<object> SavePreviewTextAsync(JsonElement? parameters)
    {
        string path = GetString(parameters, "path") ?? "";
        string text = GetString(parameters, "text") ?? "";
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return new { ok = false, error = "文件不存在" };

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex)
        {
            return new { ok = false, error = ex.Message };
        }

        bool inPreview = _window.PreviewPaths.Any(
            item => string.Equals(Path.GetFullPath(item), full, StringComparison.OrdinalIgnoreCase));
        if (!inPreview)
            return new { ok = false, error = "文件不在当前预览队列，拒绝写入" };

        ContentKind kind = FileTypeDetector.Detect(full);
        if (kind is not (ContentKind.Text or ContentKind.Code or ContentKind.Csv or ContentKind.Markdown))
            return new { ok = false, error = "此类型不支持文本编辑" };

        try
        {
            byte[] original = await File.ReadAllBytesAsync(full);
            Encoding detected = EncodingService.Detect(original);
            bool writeBom = detected.GetPreamble().Length > 0
                && original.AsSpan().StartsWith(detected.GetPreamble());
            var option = EncodingService.Options.FirstOrDefault(
                item => item.Encoding.CodePage == detected.CodePage && item.WriteBom == writeBom);
            if (string.IsNullOrEmpty(option.Name))
                option = EncodingService.Options.FirstOrDefault(
                    item => item.Encoding.CodePage == detected.CodePage);
            if (string.IsNullOrEmpty(option.Name))
                option = EncodingService.Options[0];

            byte[] bytes = EncodingService.EncodeWithBom(text, option.Encoding, option.WriteBom);
            await AtomicFile.WriteAsync(full, bytes);
            return new { ok = true, message = "已保存", size = bytes.Length };
        }
        catch (Exception ex)
        {
            return new { ok = false, error = "保存失败：" + ex.Message };
        }
    }

    private async Task<object> SavePreviewHexAsync(JsonElement? parameters)
    {
        string path = GetString(parameters, "path") ?? "";
        string hex = GetString(parameters, "hex") ?? "";
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return new { ok = false, error = "文件不存在" };

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex)
        {
            return new { ok = false, error = ex.Message };
        }

        bool inPreview = _window.PreviewPaths.Any(
            item => string.Equals(Path.GetFullPath(item), full, StringComparison.OrdinalIgnoreCase));
        if (!inPreview)
            return new { ok = false, error = "文件不在当前预览队列，拒绝写入" };
        if (FileTypeDetector.Detect(full) != ContentKind.Binary)
            return new { ok = false, error = "此类型不支持十六进制编辑" };
        if (new FileInfo(full).Length > 64 * 1024)
            return new { ok = false, error = "文件超过 64 KB，暂不支持编辑" };

        string cleaned = string.Concat(hex.Where(
            c => !char.IsWhiteSpace(c) && c != ',' && c != '-' && c != ':'));
        if (cleaned.Length == 0 || cleaned.Length % 2 != 0
            || cleaned.Any(c => !Uri.IsHexDigit(c)))
            return new { ok = false, error = "十六进制内容格式不正确" };

        try
        {
            byte[] bytes = Convert.FromHexString(cleaned);
            await AtomicFile.WriteAsync(full, bytes);
            return new { ok = true, message = "已保存", size = bytes.Length };
        }
        catch (Exception ex)
        {
            return new { ok = false, error = "保存失败：" + ex.Message };
        }
    }

    private static object BuildMarkdown(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return new { ok = false, error = "文件不存在" };
        if (FileTypeDetector.Detect(path) != ContentKind.Markdown)
            return new { ok = false, error = "不是 Markdown 文件" };

        try
        {
            (string? text, string? encoding) loaded = TryReadPreviewText(path, out string? notice);
            if (loaded.text is null)
                return new { ok = false, error = notice ?? "无法读取 Markdown 文件" };
            string html = MarkdownRenderer.ToHtml(loaded.text);
            return new { ok = true, html, encoding = loaded.encoding, truncated = notice is not null, notice };
        }
        catch (Exception ex)
        {
            return new { ok = false, error = ex.Message };
        }
    }

    private static (string? text, string? encoding) TryReadPreviewText(string path, out string? notice)
    {
        notice = null;
        try
        {
            const long maxBytes = 5 * 1024 * 1024;
            var info = new FileInfo(path);
            if (info.Length > maxBytes)
            {
                notice = $"文件大小 {FileEntry.FormatSize(info.Length)}，超过 5 MB 文本预览上限。";
                return (null, null);
            }

            using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[info.Length];
            stream.ReadExactly(bytes);
            Encoding encoding = EncodingService.Detect(bytes);
            return (encoding.GetString(bytes), encoding.WebName);
        }
        catch (Exception ex)
        {
            notice = ex.Message;
            return (null, null);
        }
    }

    private static object[] MapFolderEntries(IReadOnlyList<FileEntry> entries) =>
        entries.Select(entry => (object)new
        {
            name = entry.Name,
            fullPath = entry.FullPath,
            isDirectory = entry.IsDirectory,
            size = entry.Length,
            sizeText = entry.SizeText,
            kind = entry.Kind.ToString(),
            kindText = entry.KindText,
            modified = entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),
        }).ToArray();

    private static string FormatHex(byte[] bytes)
    {
        var builder = new StringBuilder();
        for (var offset = 0; offset < bytes.Length; offset += 16)
        {
            int count = Math.Min(16, bytes.Length - offset);
            builder.Append(offset.ToString("X8")).Append("  ");
            for (var i = 0; i < 16; i++)
            {
                if (i < count)
                    builder.Append(bytes[offset + i].ToString("X2")).Append(' ');
                else
                    builder.Append("   ");
                if (i == 7)
                    builder.Append(' ');
            }

            builder.Append(" |");
            for (var i = 0; i < count; i++)
            {
                byte value = bytes[offset + i];
                builder.Append(value is >= 32 and < 127 ? (char)value : '.');
            }
            builder.Append('|').AppendLine();
        }
        return builder.ToString();
    }

    private async Task DiagnoseNetworkAsync()
    {
        try
        {
            var progress = new Progress<string>(message =>
                PostEventSafe("netrepair.progress", new { message }));
            DiagnosticReport report = await CoreServices.NetworkRepair.DiagnoseAsync(progress);
            PostEventSafe("netrepair.diagnose.done", report);
        }
        catch (Exception ex)
        {
            PostEventSafe("netrepair.diagnose.done", new { error = ex.Message });
        }
    }

    private async Task ApplyNetworkFixAsync(
        string fixId,
        string? adapterName,
        string? primaryDns,
        string? secondaryDns)
    {
        try
        {
            RepairOutcome outcome = await CoreServices.NetworkRepair.ApplyFixAsync(
                fixId, adapterName, primaryDns, secondaryDns);
            PostEventSafe("netrepair.fix.done", outcome);
        }
        catch (Exception ex)
        {
            PostEventSafe("netrepair.fix.done", new
            {
                title = "修复",
                succeeded = false,
                summary = ex.Message,
                requiresRestart = false,
                actions = Array.Empty<object>(),
            });
        }
    }

    private async Task ScanLanArpAsync()
    {
        try
        {
            OperationResult result = await CoreServices.ArpGuard.ScanLanAsync();
            PostEventSafe("arp.scan.done", new { ok = result.Ok, message = result.DisplayMessage });
        }
        catch (Exception ex)
        {
            PostEventSafe("arp.scan.done", new { ok = false, message = ex.Message });
        }
    }

    private static OperationDto ToOperation(OperationResult result) =>
        new() { Ok = result.Ok, Message = result.DisplayMessage };

    private static OperationDto RemoveComponent(string id)
    {
        ComponentDefinition? definition = ComponentCatalog.Find(id);
        if (definition is null)
            return new OperationDto { Ok = false, Message = "未知组件" };

        if (string.Equals(definition.Id, ComponentCatalog.Voice, StringComparison.OrdinalIgnoreCase)
            && Application.Current is App app)
        {
            app.SigXorModule?.StopVoiceService();
        }

        if (!CoreServices.ComponentsInstaller.Remove(definition.Id, out string? error))
            return new OperationDto { Ok = false, Message = error ?? "删除组件失败" };

        return new OperationDto { Ok = true, Message = $"{definition.DisplayName} 已删除" };
    }

    private static OperationDto OpenComponentFolder(string id)
    {
        ComponentDefinition? definition = ComponentCatalog.Find(id);
        if (definition is null)
            return new OperationDto { Ok = false, Message = "未知组件" };

        string directory = CoreServices.Components.GetDirectory(definition.Id)
                           ?? CoreServices.Components.GetComponentRoot(definition.Id);
        try
        {
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
            return new OperationDto { Ok = true, Message = "已打开组件目录" };
        }
        catch (Exception ex)
        {
            return new OperationDto { Ok = false, Message = ex.Message };
        }
    }

    private async Task DownloadModelAsync(string kind)
    {
        try
        {
            if (string.Equals(kind, "speech", StringComparison.OrdinalIgnoreCase))
            {
                var progress = new Progress<ModelDownloadProgress>(item =>
                    PostEventSafe("sigxor.model.progress", new
                    {
                        kind,
                        percent = item.Percent,
                        message = item.Message,
                    }));

                bool ok = await SpeechModelManager.DownloadAsync(progress);
                PostEventSafe("sigxor.model.done", new
                {
                    kind,
                    ok,
                    message = ok ? "SenseVoice 模型已就绪" : "SenseVoice 模型下载失败",
                });
                return;
            }

            var status = new Progress<string>(message =>
                PostEventSafe("sigxor.model.progress", new { kind, percent = -1, message }));
            bool ocrOk = await OcrModelManager.EnsureReadyAsync(((IProgress<string>)status).Report);
            PostEventSafe("sigxor.model.done", new
            {
                kind,
                ok = ocrOk,
                message = ocrOk ? "OCR 模型已就绪" : "OCR 模型下载失败",
            });
        }
        catch (Exception ex)
        {
            PostEventSafe("sigxor.model.done", new { kind, ok = false, message = ex.Message });
        }
    }

    private static OperationDto DeleteModel(string kind)
    {
        if (string.Equals(kind, "speech", StringComparison.OrdinalIgnoreCase))
        {
            if (Application.Current is App app)
                app.SigXorModule?.StopVoiceService();
            return SpeechModelManager.Delete(out string? error)
                ? new OperationDto { Ok = true, Message = "SenseVoice 模型已删除" }
                : new OperationDto { Ok = false, Message = error ?? "删除模型失败" };
        }

        if (string.Equals(kind, "ocr", StringComparison.OrdinalIgnoreCase))
        {
            return OcrModelManager.Delete(out string? ocrError)
                ? new OperationDto { Ok = true, Message = "OCR 模型已删除" }
                : new OperationDto { Ok = false, Message = ocrError ?? "删除模型失败" };
        }

        return new OperationDto { Ok = false, Message = "未知模型类型" };
    }

    private static OperationDto OpenModelFolder(string kind)
    {
        try
        {
            if (string.Equals(kind, "speech", StringComparison.OrdinalIgnoreCase))
                SpeechModelManager.OpenFolder();
            else if (string.Equals(kind, "ocr", StringComparison.OrdinalIgnoreCase))
                OcrModelManager.OpenFolder();
            else
                return new OperationDto { Ok = false, Message = "未知模型类型" };

            return new OperationDto { Ok = true, Message = "已打开模型目录" };
        }
        catch (Exception ex)
        {
            return new OperationDto { Ok = false, Message = ex.Message };
        }
    }

    private async Task MigrateModelsAsync()
    {
        var status = new Progress<string>(message =>
            PostEventSafe("sigxor.model.progress", new { kind = "migrate", percent = -1, message }));

        try
        {
            bool speech = await SpeechModelManager.MigrateFromLegacyAsync(
                ((IProgress<string>)status).Report);
            bool ocr = await OcrModelManager.MigrateFromLegacyAsync(
                ((IProgress<string>)status).Report);
            bool ok = speech || ocr;
            PostEventSafe("sigxor.model.done", new
            {
                kind = "migrate",
                ok,
                message = ok ? "模型迁移完成" : "未找到可迁移的旧版模型",
            });
        }
        catch (Exception ex)
        {
            PostEventSafe("sigxor.model.done", new { kind = "migrate", ok = false, message = ex.Message });
        }
    }

    private void PostEventSafe(string name, object payload)
    {
        if (_window.Dispatcher.CheckAccess())
        {
            PostEvent(name, payload);
            return;
        }

        _ = _window.Dispatcher.BeginInvoke(new Action(() => PostEvent(name, payload)));
    }

    private void OnThemeChanged(bool dark)
    {
        PostEvent("theme.changed", new { dark, theme = dark ? "dark" : "light" });
    }

    private void PostResult(long id, object? result)
    {
        if (_disposed) return;
        try
        {
            _core.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, result }, JsonOptions));
        }
        catch
        {
            // 页面已销毁
        }
    }

    private void PostError(long id, string code, string message)
    {
        if (_disposed) return;
        try
        {
            _core.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                id,
                error = new { code, message },
            }, JsonOptions));
        }
        catch
        {
            // ignore
        }
    }

    private static bool IsTrustedOrigin(string? source)
    {
        if (string.IsNullOrEmpty(source))
            return false;
        if (source.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase))
            return true;
        string? devUrl = Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL");
        return !string.IsNullOrWhiteSpace(devUrl)
            && source.StartsWith(devUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetString(JsonElement? parameters, string name)
    {
        if (parameters is not JsonElement element
            || element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(name, out JsonElement value))
            return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static bool GetBool(JsonElement? parameters, string name, bool fallback = false)
    {
        if (parameters is not JsonElement element
            || element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(name, out JsonElement value))
            return fallback;
        return value.ValueKind == JsonValueKind.True
            || (value.ValueKind == JsonValueKind.String
                && bool.TryParse(value.GetString(), out bool parsed)
                && parsed);
    }

    private static long GetLong(JsonElement? parameters, string name, long fallback = 0)
    {
        if (parameters is not JsonElement element
            || element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(name, out JsonElement value))
            return fallback;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number))
            return number;
        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), out number))
            return number;
        return fallback;
    }

    private static List<string> GetStringArray(JsonElement? parameters, string name)
    {
        if (parameters is not JsonElement element
            || element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(name, out JsonElement value)
            || value.ValueKind != JsonValueKind.Array)
            return [];

        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? "")
            .Where(item => item.Length > 0)
            .ToList();
    }

    private async Task ScanFileLocksAsync(string path)
    {
        try
        {
            (OperationResult result, FileLockScanResult? scan) = await Task.Run(
                () => CoreServices.FileUnlock.Scan(path));

            object[] processes = scan is null
                ? []
                : scan.Processes.Select(process => (object)new
                {
                    processId = process.ProcessId,
                    name = process.Name,
                    executablePath = process.ExecutablePath,
                    appTypeText = process.AppTypeText,
                    isService = process.IsService,
                    isCritical = process.IsCritical,
                    isCurrentProcess = process.IsCurrentProcess,
                    canEnd = process.CanEnd,
                    startTimeText = process.StartTimeText,
                    pathText = process.PathText,
                }).ToArray();

            PostEventSafe("filetools.scan.done", new
            {
                ok = result.Ok,
                message = result.DisplayMessage,
                elevated = ElevationHelper.IsAdministrator(),
                processes,
                warnings = scan?.Warnings.ToArray() ?? [],
                registeredFileCount = scan?.RegisteredFileCount ?? 0,
                truncated = scan?.Truncated ?? false,
            });
        }
        catch (Exception ex)
        {
            PostEventSafe("filetools.scan.done", new { ok = false, message = ex.Message });
        }
    }

    private async Task ShredFilesAsync(IReadOnlyList<string> paths, int passes)
    {
        _shredCts?.Dispose();
        var cts = new CancellationTokenSource();
        _shredCts = cts;

        try
        {
            var progress = new Progress<ShredProgress>(item =>
                PostEventSafe("filetools.shred.progress", new
                {
                    percent = item.Percent,
                    currentPath = item.CurrentPath,
                    fileIndex = item.FileIndex,
                    fileCount = item.FileCount,
                    pass = item.Pass,
                    passes = item.Passes,
                }));

            var options = new ShredOptions
            {
                Passes = Math.Clamp(passes, 1, 35),
                DeleteAfterShred = true,
                RandomizeName = true,
            };

            ShredResult result = await CoreServices.FileShred.ShredAsync(
                paths, options, progress, cts.Token);

            PostEventSafe("filetools.shred.done", new
            {
                ok = result.Ok,
                canceled = result.Canceled,
                totalFiles = result.TotalFiles,
                shreddedFiles = result.ShreddedFiles,
                failedFiles = result.FailedFiles,
                removedDirectories = result.RemovedDirectories,
                overwrittenBytes = result.OverwrittenBytes,
                fatalError = result.FatalError,
                failures = result.Failures.Select(failure => new
                {
                    path = failure.Path,
                    error = failure.Error,
                }).ToArray(),
                warnings = result.Warnings.ToArray(),
            });
        }
        catch (Exception ex)
        {
            PostEventSafe("filetools.shred.done", new { ok = false, message = ex.Message });
        }
        finally
        {
            if (ReferenceEquals(_shredCts, cts))
                _shredCts = null;
            cts.Dispose();
        }
    }

    private async Task ScanDiskAsync()
    {
        try
        {
            IReadOnlyList<CleanupTargetDefinition> definitions = CoreServices.DiskCleanup.GetTargets();
            DiskSpaceInfo space = CoreServices.DiskCleanup.GetDriveSpace();
            CleanupScanResult scan = await Task.Run(() => CoreServices.DiskCleanup.Scan(definitions));
            PostEventSafe("disk.scan.done", BuildDiskScan(space, scan));
        }
        catch (Exception ex)
        {
            PostEventSafe("disk.scan.done", new { ok = false, message = ex.Message });
        }
    }

    private static object BuildDiskScan(DiskSpaceInfo space, CleanupScanResult scan) => new
    {
        ok = true,
        elapsedMs = scan.Elapsed.TotalMilliseconds,
        totalBytes = scan.TotalBytes,
        totalFiles = scan.TotalFiles,
        warnings = scan.Warnings,
        elevated = ElevationHelper.IsAdministrator(),
        drive = new
        {
            available = space.Available,
            totalBytes = space.TotalBytes,
            freeBytes = space.FreeBytes,
            usedBytes = space.UsedBytes,
            usedPercent = space.UsedPercent,
        },
        targets = scan.Items.Select(item => new
        {
            id = item.Definition.Id,
            name = item.Definition.Name,
            category = item.Definition.Category,
            description = item.Definition.Description,
            requiresAdmin = item.Definition.RequiresAdministrator,
            defaultSelected = item.Definition.DefaultSelected,
            sizeBytes = item.SizeBytes,
            fileCount = item.FileCount,
            exists = item.Exists,
            accessible = item.Accessible,
        }),
    };

    private async Task CleanDiskAsync(IReadOnlyList<string> ids, long totalBytes, int totalFiles)
    {
        try
        {
            var selected = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
            List<CleanupTargetDefinition> definitions = CoreServices.DiskCleanup.GetTargets()
                .Where(definition => selected.Contains(definition.Id))
                .ToList();
            if (definitions.Count == 0)
            {
                PostEventSafe("disk.clean.done", new { ok = false, message = "没有选中清理项" });
                return;
            }

            var progress = new Progress<CleanupProgress>(item =>
                PostEventSafe("disk.progress", new
                {
                    percent = item.Percent,
                    target = item.TargetName,
                    processedFiles = item.ProcessedFiles,
                    totalFiles = item.TotalFiles,
                    path = item.CurrentPath,
                }));

            CleanupResult result = await Task.Run(() =>
                CoreServices.DiskCleanup.Clean(definitions, totalBytes, totalFiles, progress));

            PostEventSafe("disk.clean.done", new
            {
                ok = true,
                canceled = result.Canceled,
                freedBytes = result.TotalFreedBytes,
                deletedFiles = result.TotalDeletedFiles,
                skippedFiles = result.TotalSkippedFiles,
                warnings = result.Warnings,
                outcomes = result.Outcomes.Select(outcome => new
                {
                    id = outcome.Id,
                    name = outcome.Name,
                    freedBytes = outcome.FreedBytes,
                    deletedFiles = outcome.DeletedFiles,
                    skippedFiles = outcome.SkippedFiles,
                    error = outcome.Error,
                }),
            });
        }
        catch (Exception ex)
        {
            PostEventSafe("disk.clean.done", new { ok = false, message = ex.Message });
        }
    }

    internal static void LogError(Exception exception, string source) =>
        LogError(exception.ToString(), source);

    internal static void LogError(string message, string source)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevEnv");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "crash.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [WebUI:{source}]{Environment.NewLine}{message}{Environment.NewLine}{Environment.NewLine}",
                Encoding.UTF8);
        }
        catch
        {
            // 日志写入失败不影响界面
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _hotkeyCapture?.Dispose();
        _hotkeyCapture = null;
        try { _shredCts?.Cancel(); _shredCts?.Dispose(); } catch { /* 退出路径 */ }
        _shredCts = null;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        try
        {
            _core.WebMessageReceived -= OnWebMessageReceived;
        }
        catch
        {
            // 进程退出路径
        }
        Debug.WriteLine("WebShellBridge disposed");
    }
}
