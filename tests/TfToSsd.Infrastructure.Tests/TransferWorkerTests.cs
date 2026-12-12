using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Tests;

/// <summary>TransferWorker 源文件一致性测试。</summary>
public sealed class TransferWorkerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "TfToSsd-tests",
        Guid.NewGuid().ToString("N"));

    /// <summary>创建测试根目录。</summary>
    public TransferWorkerTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task CopyAndHashAsync_SourceSizeChanged_ThrowsSourceChangedException()
    {
        var source = Path.Combine(_root, "source.bin");
        await File.WriteAllBytesAsync(source, new byte[5]);
        var info = new FileInfo(source);
        var planned = new PlannedFile(
            source,
            "source.bin",
            10,
            new DateTimeOffset(info.LastWriteTimeUtc));
        var partial = Path.Combine(_root, "source.bin.partial");

        await Assert.ThrowsAsync<SourceChangedException>(() =>
            TransferWorker.CopyAndHashAsync(planned, partial, CancellationToken.None));

        Assert.False(File.Exists(partial));
    }

    [Fact]
    public async Task CopyAndHashAsync_ShortRead_ThrowsSourceChangedExceptionAndTruncatesPartial()
    {
        var partial = Path.Combine(_root, "short.bin.partial");
        using var input = new MemoryStream(new byte[] { 1, 2, 3 });

        await Assert.ThrowsAsync<SourceChangedException>(() =>
            TransferWorker.CopyAndHashAsync(input, 5, partial, CancellationToken.None));

        Assert.True(File.Exists(partial));
        Assert.Equal(0, new FileInfo(partial).Length);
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
}
