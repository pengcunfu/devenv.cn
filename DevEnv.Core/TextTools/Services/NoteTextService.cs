using System.Text;
using DevEnv.Core.SigXor;

namespace DevEnv.Core.TextTools.Services;

/// <summary>WxNote 的文本读写：编码 / 换行符检测与按指定编码保存。</summary>
public sealed record NoteTextDocument(
    bool Ok,
    string? Error,
    string Text,
    string EncodingName,
    string LineEnding,
    long Size,
    string Name,
    string Directory);

public static class NoteTextService
{
    public const long MaxBytes = 64L * 1024 * 1024;

    static NoteTextService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static IReadOnlyList<string> EncodingNames =>
        EncodingService.Options.Select(option => option.Name).ToList();

    public static NoteTextDocument Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
                return Empty(path, "文件不存在");
            if (info.Length > MaxBytes)
                return Empty(path, "文件超过 64 MB，暂不支持打开");

            byte[] bytes = File.ReadAllBytes(path);
            Encoding encoding = EncodingService.Detect(bytes);
            string text = encoding.GetString(bytes);
            if (text.Length > 0 && text[0] == '﻿')
                text = text[1..];

            (string Name, Encoding Encoding, bool WriteBom) option = MatchOption(encoding, bytes);
            string lineEnding = DetectLineEnding(text);
            string normalized = NormalizeToLf(text);

            return new NoteTextDocument(
                true, null, normalized, option.Name, lineEnding,
                bytes.Length, info.Name, info.DirectoryName ?? "");
        }
        catch (Exception ex)
        {
            return Empty(path, ex.Message);
        }
    }

    public static (bool Ok, string Error) Write(
        string path, string text, string encodingName, string lineEnding)
    {
        try
        {
            string eol = lineEnding switch
            {
                "LF" => "\n",
                "CR" => "\r",
                _ => "\r\n",
            };
            string converted = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Replace("\n", eol, StringComparison.Ordinal);

            (string Name, Encoding Encoding, bool WriteBom) option =
                EncodingService.Options.FirstOrDefault(item =>
                    string.Equals(item.Name, encodingName, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(option.Name))
                option = EncodingService.Options[0];

            byte[] bytes;
            try
            {
                bytes = EncodingService.EncodeWithBom(converted, option.Encoding, option.WriteBom);
            }
            catch (EncoderFallbackException)
            {
                return (false, $"当前编码（{option.Name}）无法表示文本中的某些字符，请改用 UTF-8");
            }

            string full = Path.GetFullPath(path);
            string? directory = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(directory))
                System.IO.Directory.CreateDirectory(directory);
            string temporary = full + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(temporary, bytes);
            try
            {
                File.Move(temporary, full, overwrite: true);
            }
            catch
            {
                try { File.Delete(temporary); } catch { /* ignore */ }
                throw;
            }
            return (true, "已保存");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static (string Name, Encoding Encoding, bool WriteBom) MatchOption(
        Encoding detected, byte[] bytes)
    {
        bool hasBom = detected.GetPreamble().Length > 0
            && bytes.AsSpan().StartsWith(detected.GetPreamble());
        var option = EncodingService.Options.FirstOrDefault(item =>
            item.Encoding.CodePage == detected.CodePage && item.WriteBom == hasBom);
        if (string.IsNullOrEmpty(option.Name))
        {
            option = EncodingService.Options.FirstOrDefault(
                item => item.Encoding.CodePage == detected.CodePage);
        }
        if (string.IsNullOrEmpty(option.Name))
            option = EncodingService.Options[0];
        return option;
    }

    private static string DetectLineEnding(string text)
    {
        int crlf = 0;
        int lf = 0;
        int cr = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    crlf++;
                    i++;
                }
                else
                {
                    cr++;
                }
            }
            else if (ch == '\n')
            {
                lf++;
            }
        }
        if (crlf >= lf && crlf >= cr && crlf > 0)
            return "CRLF";
        if (lf >= cr && lf > 0)
            return "LF";
        if (cr > 0)
            return "CR";
        return "CRLF";
    }

    private static string NormalizeToLf(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static NoteTextDocument Empty(string path, string error)
    {
        string name = "";
        string directory = "";
        try
        {
            name = Path.GetFileName(path);
            directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
        }
        catch
        {
            // ignore
        }
        return new NoteTextDocument(false, error, "", "UTF-8", "CRLF", 0, name, directory);
    }
}
