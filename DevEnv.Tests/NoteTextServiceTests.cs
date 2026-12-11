using System.Text;
using DevEnv.Core.TextTools.Services;

namespace DevEnv.Tests;

/// <summary>WxNote 文本读写：编码 / BOM / 换行符检测与保存。</summary>
public sealed class NoteTextServiceTests
{
    private static string TempFile() =>
        Path.Combine(Path.GetTempPath(), "devenv-note-test-" + Guid.NewGuid().ToString("N") + ".txt");

    [Fact]
    public void ReadDetectsUtf8BomAndCrlf()
    {
        string path = TempFile();
        try
        {
            byte[] bom = new UTF8Encoding(true).GetPreamble();
            byte[] body = Encoding.UTF8.GetBytes("第一行\r\nsecond\r\n");
            File.WriteAllBytes(path, [.. bom, .. body]);

            NoteTextDocument document = NoteTextService.Read(path);

            Assert.True(document.Ok, document.Error);
            Assert.Equal("UTF-8 (BOM)", document.EncodingName);
            Assert.Equal("CRLF", document.LineEnding);
            Assert.Equal("第一行\nsecond\n", document.Text);
        }
        finally
        {
            try { File.Delete(path); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void WriteRoundTripsUtf16LeWithLf()
    {
        string path = TempFile();
        try
        {
            (bool ok, string error) = NoteTextService.Write(
                path, "alpha\nbeta\n", "UTF-16 LE", "LF");
            Assert.True(ok, error);

            byte[] bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length >= 2);
            Assert.Equal(0xFF, bytes[0]);
            Assert.Equal(0xFE, bytes[1]);
            string decoded = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            Assert.Equal("alpha\nbeta\n", decoded);

            NoteTextDocument document = NoteTextService.Read(path);
            Assert.True(document.Ok, document.Error);
            Assert.Equal("UTF-16 LE", document.EncodingName);
            Assert.Equal("LF", document.LineEnding);
            Assert.Equal("alpha\nbeta\n", document.Text);
        }
        finally
        {
            try { File.Delete(path); } catch { /* ignore */ }
        }
    }
}
