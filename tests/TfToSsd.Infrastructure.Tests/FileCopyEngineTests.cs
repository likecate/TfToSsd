using System.Text;
using System.Text.Json;
using TfToSsd.Application.Copying;
using TfToSsd.Domain.Files;
using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Tests;

/// <summary>真实临时目录上的复制闭环测试。</summary>
public sealed class FileCopyEngineTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "TfToSsd-tests",
        Guid.NewGuid().ToString("N"));

    /// <summary>创建测试目录。</summary>
    public FileCopyEngineTests()
    {
        Directory.CreateDirectory(SourceRoot);
        Directory.CreateDirectory(TargetRoot);
    }

    private string SourceRoot => Path.Combine(_root, "source");

    private string TargetRoot => Path.Combine(_root, "target");

    [Fact]
    public async Task SafeMode_CopiesFilesAndWritesVerifiableManifest()
    {
        WriteFile(SourceRoot, "a.txt", "alpha");
        WriteFile(Path.Combine(SourceRoot, "nested"), "b.bin", new string('b', 4096));

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot),
            progress: null,
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(2, result.TotalFiles);
        Assert.Equal(2, result.CopiedFiles);
        Assert.Equal(0, result.FailedFiles);
        Assert.Equal("alpha", await File.ReadAllTextAsync(Path.Combine(TargetRoot, "a.txt")));
        Assert.Equal(
            new string('b', 4096),
            await File.ReadAllTextAsync(Path.Combine(TargetRoot, "nested", "b.bin")));

        Assert.NotNull(result.ManifestPath);
        Assert.True(await ManifestVerifier.VerifyAsync(result.ManifestPath!));

        var manifest = await ReadManifestAsync(result.ManifestPath!);
        Assert.Equal("Complete", manifest.Status);
        Assert.All(manifest.Files, file => Assert.Equal(FileState.Verified, file.State));
        Assert.All(manifest.Files, file => Assert.NotNull(file.TargetHash));

        var runDirectory = Path.GetDirectoryName(result.ManifestPath!)!;
        Assert.True(File.Exists(Path.Combine(runDirectory, "ledger.ndjson")));
    }

    [Fact]
    public async Task ExistingTarget_IsReportedAndNotOverwritten()
    {
        WriteFile(SourceRoot, "a.txt", "new-content");
        WriteFile(TargetRoot, "a.txt", "original");
        var reports = new List<CopyProgress>();

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot),
            new InlineProgress<CopyProgress>(reports.Add),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(1, result.TotalFiles);
        Assert.Equal(1, result.FailedFiles);
        Assert.Contains(result.Failures, failure => failure.ErrorCode == "TFS-IO-004");
        Assert.Equal("original", await File.ReadAllTextAsync(Path.Combine(TargetRoot, "a.txt")));

        var report = Assert.Single(reports);
        Assert.Equal(1, report.TotalFiles);
        Assert.Equal(0, report.CopiedFiles);
        Assert.Equal(1, report.FailedFiles);
        Assert.Equal("a.txt", report.CurrentFile);

        Assert.NotNull(result.ManifestPath);
        Assert.True(await ManifestVerifier.VerifyAsync(result.ManifestPath!));
        var manifest = await ReadManifestAsync(result.ManifestPath!);
        Assert.Equal("Partial", manifest.Status);
    }

    [Fact]
    public async Task TurboMode_CommitsWithoutTargetHashOrReadBack()
    {
        WriteFile(SourceRoot, "data.bin", new string('c', 2048));

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot, IntegrityMode.Turbo),
            progress: null,
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(
            new string('c', 2048),
            await File.ReadAllTextAsync(Path.Combine(TargetRoot, "data.bin")));

        var manifest = await ReadManifestAsync(result.ManifestPath!);
        Assert.Equal("Complete", manifest.Status);
        Assert.All(manifest.Files, file => Assert.Equal(FileState.Committed, file.State));
        Assert.All(manifest.Files, file => Assert.Null(file.TargetHash));

        var ledgerPath = Path.Combine(
            Path.GetDirectoryName(result.ManifestPath!)!,
            "ledger.ndjson");
        var entries = await ReadLedgerAsync(ledgerPath);
        Assert.Equal(new long[] { 1, 2, 3 }, entries.Select(entry => entry.Seq));
        Assert.Equal(
            new[] { "planned", "committed", "manifest" },
            entries.Select(entry => entry.Action));
        Assert.DoesNotContain(
            entries,
            entry => string.Equals(entry.Action, "verified", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SameSourceAndTarget_IsRejected()
    {
        WriteFile(SourceRoot, "a.txt", "x");

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, SourceRoot),
            progress: null,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Failures, failure => failure.ErrorCode == "TFS-PATH-004");
    }

    [Fact]
    public async Task TargetNestedInsideSource_IsRejected()
    {
        WriteFile(SourceRoot, "a.txt", "x");
        var nestedTarget = Path.Combine(SourceRoot, "backup");

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, nestedTarget),
            progress: null,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains(result.Failures, failure => failure.ErrorCode == "TFS-PATH-004");
        Assert.False(Directory.Exists(nestedTarget));
    }

    [Fact]
    public async Task PreCancelledToken_ReturnsCancelledResult()
    {
        WriteFile(SourceRoot, "a.txt", "x");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot),
            progress: null,
            cancellation.Token);

        Assert.True(result.Cancelled);
        Assert.Equal(0, result.CopiedFiles);
        Assert.False(File.Exists(Path.Combine(TargetRoot, "a.txt")));
    }

    [Fact]
    public async Task CancellingAfterFirstFile_LeavesNoPartialAndWritesPartialManifest()
    {
        WriteFile(SourceRoot, "a.txt", "aaa");
        WriteFile(SourceRoot, "b.txt", "bbb");
        using var cancellation = new CancellationTokenSource();
        string? firstCompleted = null;
        var progress = new InlineProgress<CopyProgress>(current =>
        {
            firstCompleted ??= current.CurrentFile;
            cancellation.Cancel();
        });

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot),
            progress,
            cancellation.Token);

        Assert.True(result.Cancelled);
        Assert.Equal(1, result.CopiedFiles);
        Assert.NotNull(firstCompleted);
        var first = firstCompleted!;
        var remaining = first == "a.txt" ? "b.txt" : "a.txt";
        Assert.True(File.Exists(Path.Combine(TargetRoot, first)));
        Assert.False(File.Exists(Path.Combine(TargetRoot, remaining)));
        Assert.Empty(Directory.GetFiles(TargetRoot, "*.partial", SearchOption.AllDirectories));

        Assert.NotNull(result.ManifestPath);
        Assert.True(await ManifestVerifier.VerifyAsync(result.ManifestPath!));
        var manifest = await ReadManifestAsync(result.ManifestPath!);
        Assert.Equal("Partial", manifest.Status);
    }

    [Fact]
    public async Task EmptySource_CompletesWithManifest()
    {
        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot),
            progress: null,
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(0, result.TotalFiles);
        Assert.NotNull(result.ManifestPath);
        Assert.True(await ManifestVerifier.VerifyAsync(result.ManifestPath!));
        var manifest = await ReadManifestAsync(result.ManifestPath!);
        Assert.Equal("Complete", manifest.Status);
        Assert.Empty(manifest.Files);
    }

    [Fact]
    public async Task SourceFileChangedBeforeCopy_IsReportedAsIO006()
    {
        WriteFile(SourceRoot, "a.txt", "aaa");
        WriteFile(SourceRoot, "b.txt", "bbb");
        string? firstCompleted = null;
        string? remaining = null;
        var progress = new InlineProgress<CopyProgress>(current =>
        {
            if (firstCompleted is not null)
            {
                return;
            }

            firstCompleted = current.CurrentFile;
            remaining = firstCompleted == "a.txt" ? "b.txt" : "a.txt";
            WriteFile(SourceRoot, remaining, "x");
        });

        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot),
            progress,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.NotNull(firstCompleted);
        Assert.NotNull(remaining);
        Assert.Contains(
            result.Failures,
            failure => failure.ErrorCode == "TFS-IO-006" && failure.RelativePath == remaining);
        Assert.True(File.Exists(Path.Combine(TargetRoot, firstCompleted!)));
        Assert.False(File.Exists(Path.Combine(TargetRoot, remaining!)));

        Assert.NotNull(result.ManifestPath);
        Assert.True(await ManifestVerifier.VerifyAsync(result.ManifestPath!));
        var manifest = await ReadManifestAsync(result.ManifestPath!);
        Assert.Equal("Partial", manifest.Status);
    }

    [Fact]
    public async Task ManifestVerifier_DetectsTampering()
    {
        WriteFile(SourceRoot, "a.txt", "alpha");
        var result = await Engine().CopyAsync(
            new CopyRequest(SourceRoot, TargetRoot),
            progress: null,
            CancellationToken.None);

        var path = result.ManifestPath!;
        var document = await ReadManifestAsync(path);
        Assert.Equal("Complete", document.Status);

        await File.WriteAllBytesAsync(
            path,
            ManifestCodec.Serialize(document with { Status = "Partial" }));

        Assert.False(await ManifestVerifier.VerifyAsync(path));
    }

    /// <summary>清理测试目录。</summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // 测试清理失败不影响断言结论。
        }
        catch (UnauthorizedAccessException)
        {
            // 测试清理失败不影响断言结论。
        }
    }

    private static async Task<ManifestDocument> ReadManifestAsync(string path)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);
        var document = await JsonSerializer.DeserializeAsync<ManifestDocument>(
            stream,
            ManifestCodec.JsonOptions);
        return document ?? throw new InvalidOperationException("清单反序列化结果为空。");
    }

    private static async Task<(long Seq, string Action)[]> ReadLedgerAsync(string path)
    {
        var lines = (await File.ReadAllTextAsync(path))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        return lines.Select(line =>
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            return (
                root.GetProperty("seq").GetInt64(),
                root.GetProperty("action").GetString() ?? string.Empty);
        }).ToArray();
    }

    private static FileCopyEngine Engine() => new();

    private static void WriteFile(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;

        public InlineProgress(Action<T> handler)
        {
            _handler = handler;
        }

        public void Report(T value) => _handler(value);
    }
}
