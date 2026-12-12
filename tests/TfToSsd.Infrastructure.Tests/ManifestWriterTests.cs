using TfToSsd.Domain.Files;
using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Tests;

/// <summary>ManifestWriter 原子写入与并发拒绝测试。</summary>
public sealed class ManifestWriterTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "TfToSsd-tests",
        Guid.NewGuid().ToString("N"));

    /// <summary>创建测试根目录。</summary>
    public ManifestWriterTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task WriteAsync_TwoWriters_OneSucceedsAndOtherGetsManifestExists()
    {
        var path = Path.Combine(_root, "manifest.json");

        var results = await Task.WhenAll(
            TryWriteAsync(path, "run-a"),
            TryWriteAsync(path, "run-b"));

        Assert.Equal(1, results.Count(result => result is null));
        var failure = Assert.Single(results.Where(result => result is not null));
        Assert.IsType<ManifestExistsException>(failure);

        Assert.True(File.Exists(path));
        Assert.True(await ManifestVerifier.VerifyAsync(path));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
    }

    private static async Task<Exception?> TryWriteAsync(string path, string runId)
    {
        try
        {
            await ManifestWriter.WriteAsync(
                path,
                runId,
                "Safe",
                "Complete",
                Array.Empty<FileRecord>(),
                CancellationToken.None);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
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

