using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Tests;

/// <summary>ManifestVerifier 损坏与未知版本边界测试。</summary>
public sealed class ManifestVerifierTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "TfToSsd-tests",
        Guid.NewGuid().ToString("N"));

    /// <summary>创建测试根目录。</summary>
    public ManifestVerifierTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task VerifyAsync_MalformedJson_ReturnsFalse()
    {
        var path = Path.Combine(_root, "malformed.json");
        await File.WriteAllTextAsync(path, "{ \"schemaVersion\": 1, ");

        Assert.False(await ManifestVerifier.VerifyAsync(path));
    }

    [Fact]
    public async Task VerifyAsync_UnsupportedSchemaVersion_ReturnsFalse()
    {
        var payload = new ManifestPayload(
            2,
            "run-v2",
            "Safe",
            "Complete",
            Array.Empty<ManifestFile>());
        var document = new ManifestDocument(
            2,
            payload.RunId,
            payload.Mode,
            payload.Status,
            ManifestCodec.ComputeHash(payload),
            Signature: null,
            payload.Files);

        var path = Path.Combine(_root, "manifest-v2.json");
        await File.WriteAllBytesAsync(path, ManifestCodec.Serialize(document));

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
}
