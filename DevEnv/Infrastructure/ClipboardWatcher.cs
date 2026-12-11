using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfClipboard = System.Windows.Clipboard;

namespace DevEnv.Host.Infrastructure;

/// <summary>一次剪贴板捕获：文本直接给字符串，图片给 PNG 字节（由上层决定落库）。</summary>
public sealed record ClipboardCapture(string Kind, string? Text, byte[]? PngBytes)
{
    /// <summary>去重签名：文本用内容，图片用 PNG 字节的哈希（比尺寸指纹可靠得多）。</summary>
    public string Signature { get; init; } = string.Empty;
}

/// <summary>
/// 剪贴板监听：优先用 <c>WM_CLIPBOARDUPDATE</c> 事件，避免 400ms 定时轮询常驻占用 UI 线程。
/// 事件路径失败时回退到原来的 400ms 轮询；事件路径成功时仍保留 2 秒兜底轮询，
/// 防止极少数窗口消息丢失导致漏记。重复内容按签名丢弃。
/// </summary>
internal sealed class ClipboardWatcher : IDisposable
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _fallbackTimer;
    private readonly HwndSource? _messageWindow;
    private readonly HwndSource? _listeningWindow;

    private string? _lastSignature;
    private bool _pollScheduled;
    private bool _encodingImage;
    private bool _imagePollPending;
    private bool _disposed;

    /// <summary>捕获到新内容时触发（已在 UI 线程）。</summary>
    public event Action<ClipboardCapture>? Captured;

    /// <param name="host">
    /// 复用的消息窗口（宿主的全局热键 HwndSource）。传 null 时自建消息窗口。
    /// 复用可以少创建一个 HwndSource，启动更快。
    /// </param>
    public ClipboardWatcher(HwndSource? host = null)
    {
        if (host is not null)
        {
            _listeningWindow = host;
        }
        else
        {
            _messageWindow = CreateMessageWindow();
            _listeningWindow = _messageWindow;
        }

        bool listening = _listeningWindow is not null
                         && AddClipboardFormatListener(_listeningWindow.Handle);

        if (listening)
        {
            _listeningWindow!.AddHook(WndProc);
        }
        else
        {
            if (_messageWindow is not null)
            {
                _messageWindow.Dispose();
                _messageWindow = null;
            }
            _listeningWindow = null;
        }

        // 事件驱动时用 2 秒兜底；注册失败时保留原来的 400ms 节奏。
        _fallbackTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = listening
                ? TimeSpan.FromSeconds(2)
                : TimeSpan.FromMilliseconds(400),
        };
        _fallbackTimer.Tick += OnFallbackTick;
        _fallbackTimer.Start();

        // 与旧实现一致：启动后先读一次当前剪贴板。
        SchedulePoll();
    }

    private static HwndSource? CreateMessageWindow()
    {
        try
        {
            return new HwndSource(new HwndSourceParameters("DevEnvClipboardListener")
            {
                ParentWindow = HwndMessage,
                WindowStyle = 0,
                Width = 0,
                Height = 0,
            });
        }
        catch
        {
            return null;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE)
            SchedulePoll();
        return IntPtr.Zero;
    }

    private void OnFallbackTick(object? sender, EventArgs e) => SchedulePoll();

    /// <summary>
    /// 合并同一轮里的多条剪贴板通知，并让出一次消息循环，等剪贴板所有者完成渲染。
    /// </summary>
    private void SchedulePoll()
    {
        if (_disposed || _pollScheduled)
            return;

        _pollScheduled = true;
        _dispatcher.BeginInvoke(
            new Action(() =>
            {
                _pollScheduled = false;
                if (!_disposed)
                    Poll();
            }),
            DispatcherPriority.Background);
    }

    private void Poll()
    {
        try
        {
            if (WpfClipboard.ContainsText())
            {
                var text = WpfClipboard.GetText();
                if (string.IsNullOrWhiteSpace(text))
                    return;
                var signature = "text:" + text;
                if (signature == _lastSignature)
                    return;
                _lastSignature = signature;
                Captured?.Invoke(new ClipboardCapture("text", text, null) { Signature = signature });
                return;
            }

            if (WpfClipboard.ContainsImage())
            {
                if (_encodingImage)
                {
                    // 上一张图还在后台编码：记下来，编码结束后再读一次最新剪贴板。
                    _imagePollPending = true;
                    return;
                }

                var source = WpfClipboard.GetImage();
                if (source is null)
                    return;

                try
                {
                    source.Freeze(); // 冻结后可以安全地交给后台线程编码
                }
                catch
                {
                    return;
                }

                _encodingImage = true;
                _ = Task.Run(() => EncodeImageInBackground(source));
            }
        }
        catch
        {
            // 剪贴板被其它进程占用：下一轮重试
        }
    }

    /// <summary>
    /// PNG 编码（大图可能几十毫秒到数百毫秒）放到线程池，避免阻塞 UI 线程；
    /// 编码完成后再回到 UI 线程做去重与分发，保持 <see cref="Captured"/> 的线程约定。
    /// </summary>
    private void EncodeImageInBackground(BitmapSource source)
    {
        byte[]? png = null;
        try
        {
            png = EncodePng(source);
        }
        catch
        {
            // 忽略，下面统一收尾
        }

        _dispatcher.BeginInvoke(
            new Action(() =>
            {
                _encodingImage = false;
                if (_disposed)
                    return;

                try
                {
                    if (png is { Length: > 0 })
                    {
                        var signature = "img:" + Convert.ToHexString(SHA256.HashData(png));
                        if (signature != _lastSignature)
                        {
                            _lastSignature = signature;
                            Captured?.Invoke(new ClipboardCapture("image", null, png) { Signature = signature });
                        }
                    }
                }
                finally
                {
                    if (_imagePollPending)
                    {
                        _imagePollPending = false;
                        SchedulePoll();
                    }
                }
            }),
            DispatcherPriority.Background);
    }

    private static byte[]? EncodePng(BitmapSource? source)
    {
        if (source is null)
            return null;
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _fallbackTimer.Stop();
        _fallbackTimer.Tick -= OnFallbackTick;

        if (_listeningWindow is not null)
        {
            RemoveClipboardFormatListener(_listeningWindow.Handle);
            _listeningWindow.RemoveHook(WndProc);
        }

        _messageWindow?.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
}
