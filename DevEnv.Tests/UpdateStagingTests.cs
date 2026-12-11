using System.IO.Compression;
using DevEnv.Core;
using DevEnv.Core.Updates;

namespace DevEnv.Tests;

/// <summary>更新载荷暂存：解压、完成标记与复用判定。</summary>
public sealed class UpdateStagingTests : IDisposable
{
    private readonly string _root;

    public UpdateStagingTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "devenv-staging-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // 临时目录清理失败不影响测试结果。
        }
    }

    [Fact]
    public void Prepare_ExtractsPayloadAndMarksItReady()
    {
        string versionDirectory = CreateVersionDirectory("1.4.1");
        string zipPath = CreateZip(versionDirectory, includeExecutable: true);

        string staged = UpdateStaging.Prepare(zipPath, versionDirectory);

        Assert.Equal(Path.Combine(versionDirectory, "staging"), staged);
        Assert.True(File.Exists(Path.Combine(staged, HostIdentity.ExecutableFileName)));
        Assert.True(File.Exists(Path.Combine(versionDirectory, ".prepared")));
        Assert.Equal(staged, UpdateStaging.FindPrepared(versionDirectory));
    }

    [Fact]
    public void Prepare_ReusesAlreadyPreparedPayload()
    {
        string versionDirectory = CreateVersionDirectory("1.4.1");
        string zipPath = CreateZip(versionDirectory, includeExecutable: true);
        string first = UpdateStaging.Prepare(zipPath, versionDirectory);
        string executable = Path.Combine(first, HostIdentity.ExecutableFileName);
        DateTime firstStamp = File.GetLastWriteTimeUtc(executable);

        Thread.Sleep(50);
        string second = UpdateStaging.Prepare(zipPath, versionDirectory);

        Assert.Equal(first, second);
        Assert.Equal(firstStamp, File.GetLastWriteTimeUtc(executable));
    }

    [Fact]
    public void Prepare_RejectsPayloadWithoutExecutableAndRemovesHalfWork()
    {
        string versionDirectory = CreateVersionDirectory("1.4.1");
        string zipPath = CreateZip(versionDirectory, includeExecutable: false);

        Assert.Throws<InvalidDataException>(() => UpdateStaging.Prepare(zipPath, versionDirectory));
        Assert.False(Directory.Exists(Path.Combine(versionDirectory, "staging")));
        Assert.Null(UpdateStaging.FindPrepared(versionDirectory));
    }

    [Fact]
    public void FindPrepared_IgnoresInterruptedExtraction()
    {
        string versionDirectory = CreateVersionDirectory("1.4.1");
        string staging = Path.Combine(versionDirectory, "staging");
        Directory.CreateDirectory(staging);
        File.WriteAllText(Path.Combine(staging, HostIdentity.ExecutableFileName), "partial");

        // 没有完成标记：进程在解压途中断开，不能当作可用载荷。
        Assert.Null(UpdateStaging.FindPrepared(versionDirectory));
    }

    [Fact]
    public void FindPrepared_AcceptsExecutableInSubdirectory()
    {
        string versionDirectory = CreateVersionDirectory("1.4.1");
        string staging = Path.Combine(versionDirectory, "staging");
        string nested = Path.Combine(staging, "app");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, HostIdentity.ExecutableFileName), "exe");
        File.WriteAllText(Path.Combine(versionDirectory, ".prepared"), "ok");

        Assert.Equal(nested, UpdateStaging.FindPrepared(versionDirectory));
    }

    [Fact]
    public void PayloadPath_IsStableInsideVersionDirectory()
    {
        string versionDirectory = Path.Combine(_root, "1.4.1");

        Assert.Equal(
            Path.Combine(versionDirectory, "payload.zip"),
            UpdateStaging.PayloadPath(versionDirectory));
    }

    private string CreateVersionDirectory(string version)
    {
        string directory = Path.Combine(_root, version);
        Directory.CreateDirectory(directory);
        return directory;
    }

    private string CreateZip(string directory, bool includeExecutable)
    {
        string zipPath = Path.Combine(directory, "payload.zip");
        using ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);

        if (includeExecutable)
        {
            ZipArchiveEntry exe = archive.CreateEntry(HostIdentity.ExecutableFileName);
            using StreamWriter exeWriter = new(exe.Open());
            exeWriter.Write("fake exe");
        }

        ZipArchiveEntry notice = archive.CreateEntry("NOTICE");
        using StreamWriter noticeWriter = new(notice.Open());
        noticeWriter.Write("notice");
        return zipPath;
    }
}
