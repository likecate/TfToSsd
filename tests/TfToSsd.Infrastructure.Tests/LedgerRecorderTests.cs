using System.Text;
using System.Text.Json;
using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Tests;

/// <summary>LedgerRecorder NDJSON 契约测试。</summary>
public sealed class LedgerRecorderTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "TfToSsd-tests",
        Guid.NewGuid().ToString("N"));

    /// <summary>创建测试根目录。</summary>
    public LedgerRecorderTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task AppendAsync_WritesStrictNdjsonWithExpectedFields()
    {
        const string runId = "run-1";
        const string unitId = "unit-1";

        await using (var ledger = await LedgerRecorder.CreateAsync(
                         _root,
                         runId,
                         unitId,
                         CancellationToken.None))
        {
            await ledger.AppendAsync(
                "planned", "a.txt", 5, null, null, CancellationToken.None);
            await ledger.AppendAsync(
                "committed", "a.txt", 5, "sha256:aa", null, CancellationToken.None);
            await ledger.AppendAsync(
                "failed", "b.txt", 3, null, "TFS-IO-004", CancellationToken.None);
        }

        var bytes = await File.ReadAllBytesAsync(Path.Combine(_root, "ledger.ndjson"));
        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);

        var lines = Encoding.UTF8.GetString(bytes)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);

        using var planned = JsonDocument.Parse(lines[0]);
        var plannedRoot = planned.RootElement;
        Assert.Equal(1, plannedRoot.GetProperty("v").GetInt32());
        Assert.Equal(1, plannedRoot.GetProperty("seq").GetInt64());
        Assert.Equal(runId, plannedRoot.GetProperty("runId").GetString());
        Assert.Equal(unitId, plannedRoot.GetProperty("unitId").GetString());
        Assert.Equal("planned", plannedRoot.GetProperty("action").GetString());
        Assert.Equal("a.txt", plannedRoot.GetProperty("path").GetString());
        Assert.Equal(5, plannedRoot.GetProperty("size").GetInt64());
        Assert.Equal(JsonValueKind.Null, plannedRoot.GetProperty("hash").ValueKind);

        using var committed = JsonDocument.Parse(lines[1]);
        var committedRoot = committed.RootElement;
        Assert.Equal(2, committedRoot.GetProperty("seq").GetInt64());
        Assert.Equal("sha256:aa", committedRoot.GetProperty("hash").GetString());

        using var failed = JsonDocument.Parse(lines[2]);
        var failedRoot = failed.RootElement;
        Assert.Equal(3, failedRoot.GetProperty("seq").GetInt64());
        Assert.Equal("TFS-IO-004", failedRoot.GetProperty("errorCode").GetString());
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
