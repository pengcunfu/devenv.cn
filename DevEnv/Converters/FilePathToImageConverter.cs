using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace DevEnv.Host.Converters;

/// <summary>
/// 本地图片路径 → ImageSource。图标缓存目录下的 PNG 由 <c>IconHelper</c> 落盘，
/// 这里只负责加载并冻结，避免锁住文件（否则图标刷新/删除会失败）。
///
/// 缓存按字节预算做 LRU：图标会按 <c>ConverterParameter</c> 指定的宽度解码
/// （缺省为原尺寸），同一路径不同宽度分开缓存；剪贴板大图不会无限常驻。
/// </summary>
public sealed class FilePathToImageConverter : IValueConverter
{
    /// <summary>缓存上限：解码后的像素内存预算与条目数，超出后淘汰最久未用的项。</summary>
    private const long MaxCacheBytes = 48L * 1024 * 1024;
    private const int MaxCacheEntries = 512;

    private sealed class CacheEntry
    {
        public BitmapSource? Image { get; init; }
        public long Bytes { get; init; }
        public required LinkedListNode<string> Node { get; init; }
    }

    private static readonly Dictionary<string, CacheEntry> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly LinkedList<string> Lru = new();
    private static readonly object Gate = new();
    private static long _cacheBytes;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var path = value as string;
        if (string.IsNullOrWhiteSpace(path))
            return null;

        int requestedWidth = ResolveRequestedWidth(parameter);
        string key = requestedWidth > 0 ? $"{path}|{requestedWidth}" : path;

        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached))
            {
                Touch(cached);
                return cached.Image;
            }

            BitmapSource? image = null;
            try
            {
                if (File.Exists(path))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad; // 解码进内存，不持有文件句柄

                    // PNG 头里能读到原始宽度：只在确实要缩小时设置 DecodePixelWidth，
                    // 避免把小图标反向放大、白占内存。
                    int decodeWidth = ResolveDecodeWidth(path, requestedWidth);
                    if (decodeWidth > 0)
                        bitmap.DecodePixelWidth = decodeWidth;

                    bitmap.UriSource = new Uri(path);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    image = bitmap;
                }
            }
            catch
            {
                image = null;
            }

            Add(key, image);
            return image;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    /// <summary>图标刷新后调用：同一路径的所有解码尺寸都失效。</summary>
    public static void Invalidate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        lock (Gate)
        {
            string prefix = path + "|";
            var keys = Cache.Keys
                .Where(key => key.Equals(path, StringComparison.OrdinalIgnoreCase)
                              || key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var key in keys)
                Remove(key);
        }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            Cache.Clear();
            Lru.Clear();
            _cacheBytes = 0;
        }
    }

    private static void Add(string key, BitmapSource? image)
    {
        if (Cache.ContainsKey(key))
            Remove(key);

        long bytes = image is null
            ? 0
            : (long)image.PixelWidth * image.PixelHeight * 4;

        var node = Lru.AddFirst(key);
        Cache[key] = new CacheEntry { Image = image, Bytes = bytes, Node = node };
        _cacheBytes += bytes;

        while ((_cacheBytes > MaxCacheBytes || Cache.Count > MaxCacheEntries)
               && Lru.Last is { } last
               && Cache.Count > 1)
        {
            Remove(last.Value);
        }
    }

    private static void Touch(CacheEntry entry)
    {
        if (entry.Node.List is null || ReferenceEquals(entry.Node.List.First, entry.Node))
            return;
        Lru.Remove(entry.Node);
        Lru.AddFirst(entry.Node);
    }

    private static void Remove(string key)
    {
        if (!Cache.Remove(key, out var entry))
            return;
        if (entry.Node.List is not null)
            Lru.Remove(entry.Node);
        _cacheBytes -= entry.Bytes;
    }

    private static int ResolveRequestedWidth(object? parameter) => parameter switch
    {
        int width => ClampWidth(width),
        string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var width)
            => ClampWidth(width),
        _ => 0,
    };

    private static int ClampWidth(int width) => width <= 0 ? 0 : Math.Clamp(width, 16, 4096);

    /// <summary>只有 PNG 缓存图标需要按显示尺寸解码；其它文件（如剪贴板图片）保持原尺寸。</summary>
    private static int ResolveDecodeWidth(string path, int requestedWidth)
    {
        if (requestedWidth <= 0)
            return 0;
        if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
            return 0;

        int? naturalWidth = TryReadPngWidth(path);
        return naturalWidth is int natural
            ? Math.Min(natural, requestedWidth)
            : requestedWidth;
    }

    private static int? TryReadPngWidth(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[24];
            if (stream.Read(header) < header.Length)
                return null;

            ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
            if (!header[..8].SequenceEqual(signature))
                return null;

            int width = BinaryPrimitives.ReadInt32BigEndian(header.Slice(16, 4));
            return width > 0 ? width : null;
        }
        catch
        {
            return null;
        }
    }
}
