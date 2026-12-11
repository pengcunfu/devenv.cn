using System.Text.Json;
using System.Windows;
using DevEnv.Core;
using DevEnv.Core.Services;
using DevEnv.Core.Translator.Models;
using DevEnv.Core.Translator.Services;
using Microsoft.Web.WebView2.Core;
using WpfClipboard = System.Windows.Clipboard;

namespace DevEnv.Host.WebShell;

/// <summary>
/// 熔岩翻译集成在主 WebView2 里：Alt + Space 直接导航到翻译站，页面右上角注入
/// 「返回主页 / 站点切换 / 填充剪贴板」浮动条，不再创建第二个 WebView。
/// </summary>
public partial class WebShellWindow
{
    private bool _translatorMode;
    private bool _translatorFilling;
    private string? _translatorSiteId;
    private string? _pendingTranslatorText;

    /// <summary>主 WebView 当前是否停在外部翻译站。</summary>
    public bool IsTranslatorMode => _translatorMode;

    /// <summary>打开熔岩翻译：导航到翻译站，必要时把剪贴板文本填进原文框。</summary>
    internal void OpenTranslator(TranslatorRequest request)
    {
        if (!request.Visible)
        {
            CloseTranslator();
            return;
        }

        // 预览模式有自己的无边框标题栏，进翻译页前先恢复普通窗口。
        ExitPreviewMode();

        WebTranslateSite site = WebTranslateCatalog.FindById(request.SiteId)
            ?? WebTranslateCatalog.FindById(CoreServices.Translator.GetLastSiteId())
            ?? WebTranslateCatalog.All[0];

        string? text = request.Text;
        if (string.IsNullOrWhiteSpace(text) && request.FillClipboard)
            text = TryGetClipboardText();

        _translatorMode = true;
        _translatorSiteId = site.Id;
        _pendingTranslatorText = string.IsNullOrWhiteSpace(text) ? null : text;
        if (!string.Equals(site.Id, CoreServices.Translator.GetLastSiteId(), StringComparison.OrdinalIgnoreCase))
            CoreServices.Translator.SetDefaultSite(site.Id);

        ShowAndActivate();

        Uri target = site.HomeUrl;
        if (!string.IsNullOrWhiteSpace(request.Url)
            && Uri.TryCreate(request.Url, UriKind.Absolute, out Uri? requested)
            && (requested.Scheme == Uri.UriSchemeHttps || requested.Scheme == Uri.UriSchemeHttp)
            && HostMatchesSite(requested, site))
        {
            target = requested;
        }

        CoreWebView2? core = _browser.CoreWebView2;
        if (core is null)
            return;

        if (IsSamePage(core.Source, target)
            || (Uri.TryCreate(core.Source, UriKind.Absolute, out Uri? current)
                && HostMatchesSite(current, site)))
        {
            // 已经在同一站点的某个页面（例如翻译结果页）时不要重置，只补浮动条并填充。
            _ = InjectTranslatorBarAsync();
            _ = FillPendingTranslatorTextAsync();
            return;
        }

        core.Navigate(target.ToString());
    }

    /// <summary>关闭翻译并回到 SPA 首页。</summary>
    internal void CloseTranslator()
    {
        if (!_translatorMode)
            return;
        ReturnToApp("/");
    }

    /// <summary>从外部翻译站回到 SPA 指定路由（哈希由 BuildUrl 拼上）。</summary>
    internal void ReturnToApp(string? route)
    {
        string normalized = string.IsNullOrWhiteSpace(route)
            ? "/"
            : route.StartsWith('/') ? route : "/" + route;

        _translatorMode = false;
        _pendingTranslatorText = null;
        _pendingRoute = normalized;

        CoreWebView2? core = _browser.CoreWebView2;
        core?.Navigate(BuildUrl(normalized));
    }

    /// <summary>
    /// 外部页面注入的浮动条通过 chrome.webview.postMessage 发回控制消息。
    /// 只接受仍在翻译模式、且来源是翻译站域名的最小子集。
    /// </summary>
    internal bool TryHandleTranslatorMessage(string? source, string? json)
    {
        if (!_translatorMode || string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("devenvTranslator", out JsonElement actionElement)
                || actionElement.ValueKind != JsonValueKind.String)
                return false;
            if (!IsTrustedTranslatorSource(source))
                return false;

            if (string.Equals(
                actionElement.GetString(), "fill", StringComparison.OrdinalIgnoreCase))
            {
                _ = FillTranslatorClipboardAsync();
                return true;
            }
        }
        catch
        {
            // 不是翻译条消息
        }

        return false;
    }

    /// <summary>导航成功落在外部翻译站：注入浮动条并处理待填充文本。</summary>
    private async Task OnTranslatorPageLoadedAsync()
    {
        try
        {
            if (!_translatorMode || _browser.CoreWebView2 is not { } core)
                return;

            UpdateTranslatorSiteFromUri(core.Source);
            await InjectTranslatorBarAsync();
            if (_pendingTranslatorText is { Length: > 0 } text)
            {
                _pendingTranslatorText = null;
                await FillTranslatorTextAsync(text);
            }
        }
        catch
        {
            // 翻译页注入失败不影响浏览
        }
    }

    private async Task FillPendingTranslatorTextAsync()
    {
        if (_pendingTranslatorText is not { Length: > 0 } text)
            return;
        _pendingTranslatorText = null;
        await FillTranslatorTextAsync(text);
    }

    private async Task FillTranslatorClipboardAsync()
    {
        string? text = TryGetClipboardText();
        if (string.IsNullOrWhiteSpace(text))
        {
            await SetTranslatorStatusAsync("剪贴板没有文本");
            return;
        }
        await FillTranslatorTextAsync(text);
    }

    private async Task FillTranslatorTextAsync(string text)
    {
        if (_translatorFilling)
            return;
        _translatorFilling = true;
        try
        {
            CoreWebView2? core = _browser.CoreWebView2;
            if (core is null)
                return;

            WebTranslateSite site = CurrentTranslatorSite;
            await SetTranslatorStatusAsync($"正在填入 {site.Name}…");

            for (var attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    string json = await core.ExecuteScriptAsync(
                        WebFillAutomation.BuildFillScript(site.Id, text));
                    if (TryParseFillResult(json, out bool ok, out _) && ok)
                    {
                        await SetTranslatorStatusAsync("已填入剪贴板内容");
                        return;
                    }
                }
                catch
                {
                    break;
                }

                await Task.Delay(400);
            }

            await SetTranslatorStatusAsync("未能自动填入，可 Ctrl+V 粘贴");
        }
        finally
        {
            _translatorFilling = false;
        }
    }

    private async Task SetTranslatorStatusAsync(string message)
    {
        if (_browser.CoreWebView2 is not { } core)
            return;
        string json = JsonSerializer.Serialize(message);
        try
        {
            await core.ExecuteScriptAsync(
                "(function(){var e=document.getElementById('devenv-translator-status');"
                + $"if(e)e.textContent={json};}})();");
        }
        catch
        {
            // 页面已切走
        }
    }

    /// <summary>
    /// 在翻译页右上角注入浮动条。站点是外站，CSP 不可控，所以样式全部走
    /// CSSOM（不受 style-src 限制），并由宿主在每次导航完成后重新注入。
    /// </summary>
    private async Task InjectTranslatorBarAsync()
    {
        if (!_translatorMode || _browser.CoreWebView2 is not { } core)
            return;

        var sites = WebTranslateCatalog.All
            .Select(site => new { id = site.Id, name = site.Name, url = site.HomeUrl.ToString() })
            .ToList();

        string script = TranslatorBarScript
            .Replace("__SITES__", JsonSerializer.Serialize(sites))
            .Replace("__CURRENT__", JsonSerializer.Serialize(_translatorSiteId ?? ""))
            .Replace("__HOME__", JsonSerializer.Serialize(BuildUrl("/")));

        try
        {
            await core.ExecuteScriptAsync(script);
        }
        catch
        {
            // 目标站禁止脚本注入时保持原页面
        }
    }

    private void UpdateTranslatorSiteFromUri(string? source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out Uri? uri))
            return;

        WebTranslateSite? site = WebTranslateCatalog.All
            .FirstOrDefault(candidate => HostMatchesSite(uri, candidate));
        if (site is null)
            return;

        _translatorSiteId = site.Id;
        if (!string.Equals(
            site.Id, CoreServices.Translator.GetLastSiteId(), StringComparison.OrdinalIgnoreCase))
        {
            CoreServices.Translator.SetDefaultSite(site.Id);
        }
    }

    private WebTranslateSite CurrentTranslatorSite =>
        WebTranslateCatalog.FindById(_translatorSiteId) ?? WebTranslateCatalog.All[0];

    private static bool IsTrustedTranslatorSource(string? source) =>
        Uri.TryCreate(source, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && WebTranslateCatalog.All.Any(site => HostMatchesSite(uri, site));

    private static bool HostMatchesSite(Uri uri, WebTranslateSite site)
    {
        string host = BaseHost(uri);
        string siteHost = BaseHost(site.HomeUrl);
        return string.Equals(host, siteHost, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + siteHost, StringComparison.OrdinalIgnoreCase);
    }

    private static string BaseHost(Uri uri)
    {
        string host = uri.Host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    private static bool IsSamePage(string? current, Uri target) =>
        Uri.TryCreate(current, UriKind.Absolute, out Uri? uri)
        && string.Equals(uri.Scheme, target.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(uri.Host, target.Host, StringComparison.OrdinalIgnoreCase)
        && uri.Port == target.Port
        && string.Equals(uri.AbsolutePath, target.AbsolutePath, StringComparison.OrdinalIgnoreCase);

    private static string? TryGetClipboardText()
    {
        try
        {
            return WpfClipboard.ContainsText() ? WpfClipboard.GetText()?.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryParseFillResult(string? json, out bool ok, out string detail)
    {
        ok = false;
        detail = "未知原因";
        if (string.IsNullOrWhiteSpace(json))
            return false;
        try
        {
            if (json.Length >= 2 && json[0] == '"' && json[^1] == '"')
                json = JsonSerializer.Deserialize<string>(json) ?? json;

            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.TryGetProperty("ok", out JsonElement okElement)
                && okElement.ValueKind == JsonValueKind.True)
                ok = true;
            if (document.RootElement.TryGetProperty("detail", out JsonElement detailElement))
                detail = detailElement.GetString() ?? detail;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private const string TranslatorBarScript = """
        (function () {
          try {
            var sites = __SITES__;
            var current = __CURRENT__;
            var existing = document.getElementById('devenv-translator-bar');
            if (existing) {
              var oldSelect = existing.querySelector('select');
              if (oldSelect) {
                var match = sites.filter(function (s) { return s.id === current; })[0];
                if (match) oldSelect.value = match.url;
              }
              return;
            }

            var bar = document.createElement('div');
            bar.id = 'devenv-translator-bar';
            bar.style.cssText = 'position:fixed;top:10px;right:12px;z-index:2147483647;'
              + 'display:flex;align-items:center;gap:6px;padding:6px 8px;border-radius:10px;'
              + 'background:rgba(24,24,27,.92);color:#fff;font:12px/1.4 "Segoe UI","Microsoft YaHei",sans-serif;'
              + 'box-shadow:0 6px 20px rgba(0,0,0,.35);';

            function makeButton(text, accent) {
              var button = document.createElement('button');
              button.type = 'button';
              button.textContent = text;
              button.style.cssText = 'border:0;border-radius:6px;padding:4px 8px;cursor:pointer;'
                + 'font:inherit;color:#fff;background:' + (accent ? '#ea580c' : '#3f3f46') + ';';
              return button;
            }

            var home = makeButton('← 返回主页', true);
            home.addEventListener('click', function () { location.href = __HOME__; });

            var select = document.createElement('select');
            select.style.cssText = 'border:1px solid #52525b;border-radius:6px;padding:3px 6px;'
              + 'background:#27272a;color:#fff;font:inherit;max-width:130px;';
            sites.forEach(function (site) {
              var option = document.createElement('option');
              option.value = site.url;
              option.textContent = site.name;
              if (site.id === current) option.selected = true;
              select.appendChild(option);
            });
            select.addEventListener('change', function () {
              if (select.value) location.href = select.value;
            });

            var fill = makeButton('填充剪贴板', false);
            fill.addEventListener('click', function () {
              try {
                window.chrome.webview.postMessage({ devenvTranslator: 'fill' });
              } catch (e) { }
            });

            var status = document.createElement('span');
            status.id = 'devenv-translator-status';
            status.style.cssText = 'opacity:.75;max-width:180px;overflow:hidden;'
              + 'text-overflow:ellipsis;white-space:nowrap;';

            bar.appendChild(home);
            bar.appendChild(select);
            bar.appendChild(fill);
            bar.appendChild(status);
            document.documentElement.appendChild(bar);
          } catch (e) { }
        })();
        """;
}
