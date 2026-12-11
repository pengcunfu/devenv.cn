using System.IO;
using Microsoft.Web.WebView2.Core;

namespace DevEnv.Host.WebShell;

/// <summary>
/// 给 SPA 提供本地文件读取（图片 / 音频 / 视频 / PDF / 字体）。
/// 只服务显式授权的路径：预览打开时由宿主登记，SPA 不能任意读盘。
/// 支持 Range，音视频与 PDF 可以按需分段加载。
/// </summary>
internal sealed class WebResourceServer : IDisposable
{
    public const string FileHost = "files.local";
    public const string FileOrigin = "https://files.local";

    private const string CorsHeaders =
        "Access-Control-Allow-Origin: *\r\n" +
        "Access-Control-Allow-Methods: GET, OPTIONS\r\n" +
        "Access-Control-Allow-Headers: Range\r\n" +
        "Access-Control-Expose-Headers: Content-Range, Content-Length, Accept-Ranges\r\n";

    private readonly CoreWebView2Environment _environment;
    private readonly HashSet<string> _authorized = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private CoreWebView2? _core;

    public WebResourceServer(CoreWebView2Environment environment) => _environment = environment;

    public void Attach(CoreWebView2 core)
    {
        _core = core;
        core.AddWebResourceRequestedFilter(FileOrigin + "/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnWebResourceRequested;
    }

    /// <summary>允许 SPA 通过 files.local 读取一个已存在的文件。</summary>
    public void Authorize(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            if (File.Exists(full))
            {
                lock (_gate)
                    _authorized.Add(full);
            }
        }
        catch
        {
            // 路径非法时忽略
        }
    }

    public void Revoke(string path)
    {
        try
        {
            lock (_gate)
                _authorized.Remove(Path.GetFullPath(path));
        }
        catch
        {
            // ignore
        }
    }

    public void RevokeAll()
    {
        lock (_gate)
            _authorized.Clear();
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        try
        {
            if (_core is null || !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri))
                return;
            if (!string.Equals(uri.Host, FileHost, StringComparison.OrdinalIgnoreCase))
                return;

            if (string.Equals(e.Request.Method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                e.Response = _environment.CreateWebResourceResponse(null, 204, "No Content", CorsHeaders);
                return;
            }

            string? path = GetQueryValue(uri.Query, "path");
            if (string.IsNullOrWhiteSpace(path))
            {
                Respond(e, 400, "Bad Request", null, null, 0);
                return;
            }

            string full = Path.GetFullPath(path);
            bool allowed;
            lock (_gate)
                allowed = _authorized.Contains(full);
            if (!allowed || !File.Exists(full))
            {
                Respond(e, 403, "Forbidden", null, null, 0);
                return;
            }

            FileStream stream = new(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long length = stream.Length;
            string contentType = GuessContentType(full);
            // 没有 Range 头时 GetHeader 会抛 COMException（0x80070490），不能直接取。
            string? range = null;
            try
            {
                range = e.Request.Headers.GetHeader("Range");
            }
            catch
            {
                // 无 Range 头
            }
            bool ranged = TryParseRange(range, length, out long start, out long end);

            if (ranged)
            {
                stream.Seek(start, SeekOrigin.Begin);
                long count = end - start + 1;
                string headers =
                    CorsHeaders +
                    $"Content-Type: {contentType}\r\n" +
                    $"Accept-Ranges: bytes\r\n" +
                    $"Content-Length: {count}\r\n" +
                    $"Content-Range: bytes {start}-{end}/{length}\r\n" +
                    "Cache-Control: no-store\r\n";
                // WebView2 会读取整个传入的 Stream，不认 Content-Length；
                // 必须用限长包装流，否则 206 的 body 仍然是整个文件。
                e.Response = _environment.CreateWebResourceResponse(
                    new RangeReadStream(stream, count), 206, "Partial Content", headers);
                return;
            }

            string fullHeaders =
                CorsHeaders +
                $"Content-Type: {contentType}\r\n" +
                $"Accept-Ranges: bytes\r\n" +
                $"Content-Length: {length}\r\n" +
                "Cache-Control: no-store\r\n";
            e.Response = _environment.CreateWebResourceResponse(stream, 200, "OK", fullHeaders);
        }
        catch
        {
            // 读盘失败时返回空响应，不能把异常抛回 WebView2 消息循环
            try
            {
                Respond(e, 404, "Not Found", null, null, 0);
            }
            catch
            {
                // ignore
            }
        }
    }

    private void Respond(
        CoreWebView2WebResourceRequestedEventArgs e,
        int status,
        string reason,
        Stream? content,
        string? contentType,
        long length)
    {
        string headers = CorsHeaders
            + (contentType is null ? "" : $"Content-Type: {contentType}\r\nContent-Length: {length}\r\n");
        e.Response = _environment.CreateWebResourceResponse(content, status, reason, headers);
    }

    private static string? GetQueryValue(string query, string key)
    {
        foreach (string part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int index = part.IndexOf('=');
            string name = index < 0 ? part : part[..index];
            if (!string.Equals(Uri.UnescapeDataString(name), key, StringComparison.OrdinalIgnoreCase))
                continue;
            return index < 0 ? "" : Uri.UnescapeDataString(part[(index + 1)..]);
        }
        return null;
    }

    private static bool TryParseRange(string? header, long length, out long start, out long end)
    {
        start = 0;
        end = length - 1;
        if (length <= 0 || string.IsNullOrWhiteSpace(header)
            || !header.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            return false;

        string spec = header["bytes=".Length..].Split(',')[0].Trim();
        int dash = spec.IndexOf('-');
        if (dash < 0) return false;

        string startText = spec[..dash];
        string endText = spec[(dash + 1)..];

        if (startText.Length == 0)
        {
            if (!long.TryParse(endText, out long suffix) || suffix <= 0) return false;
            start = Math.Max(0, length - suffix);
            end = length - 1;
            return true;
        }

        if (!long.TryParse(startText, out start) || start < 0 || start >= length) return false;
        if (endText.Length > 0)
        {
            if (!long.TryParse(endText, out end)) return false;
        }
        else
        {
            end = length - 1;
        }

        if (end >= length) end = length - 1;
        return start <= end;
    }

    private static string GuessContentType(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" or ".htm" => "text/html; charset=utf-8",
            ".js" or ".mjs" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            ".txt" or ".log" => "text/plain; charset=utf-8",
            ".md" => "text/markdown; charset=utf-8",
            ".xml" => "application/xml; charset=utf-8",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            ".ico" => "image/x-icon",
            ".svg" => "image/svg+xml",
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            ".ttf" => "font/ttf",
            ".otf" => "font/otf",
            ".pdf" => "application/pdf",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".ogg" => "audio/ogg",
            ".flac" => "audio/flac",
            ".zip" => "application/zip",
            _ => "application/octet-stream",
        };

    public void Dispose()
    {
        if (_core is not null)
        {
            try
            {
                _core.WebResourceRequested -= OnWebResourceRequested;
                _core.RemoveWebResourceRequestedFilter(FileOrigin + "/*", CoreWebView2WebResourceContext.All);
            }
            catch
            {
                // 进程退出路径，忽略
            }
            _core = null;
        }
    }

    /// <summary>把底层文件流限制在 [start, start+length)，供 206 响应使用。</summary>
    private sealed class RangeReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _length;
        private long _read;

        public RangeReadStream(Stream inner, long length)
        {
            _inner = inner;
            _length = length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _length;

        public override long Position
        {
            get => _read;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long remaining = _length - _read;
            if (remaining <= 0)
                return 0;
            int read = _inner.Read(buffer, offset, (int)Math.Min(count, remaining));
            _read += read;
            return read;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            long remaining = _length - _read;
            if (remaining <= 0)
                return ValueTask.FromResult(0);
            return ReadAsyncCore(buffer, remaining, cancellationToken);
        }

        private async ValueTask<int> ReadAsyncCore(
            Memory<byte> buffer,
            long remaining,
            CancellationToken cancellationToken)
        {
            int read = await _inner.ReadAsync(
                buffer[..(int)Math.Min(buffer.Length, remaining)],
                cancellationToken).ConfigureAwait(false);
            _read += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
