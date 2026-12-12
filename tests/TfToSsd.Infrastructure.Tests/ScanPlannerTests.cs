using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Tests;

/// <summary>ScanPlanner 扫描策略测试。</summary>
public sealed class ScanPlannerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "TfToSsd-tests",
        Guid.NewGuid().ToString("N"));

    /// <summary>创建测试根目录。</summary>
    public ScanPlannerTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void Plan_SortsRelativePathsIgnoringCase()
    {
        WriteFile("b.txt", "b");
        WriteFile("a.txt", "a");
        WriteFile(Path.Combine("sub", "c.txt"), "c");

        var result = new ScanPlanner().Plan(_root, CancellationToken.None);

        Assert.Empty(result.Issues);
        Assert.Equal(
            new[] { "a.txt", "b.txt", Path.Combine("sub", "c.txt") },
            result.Files.Select(file => file.RelativePath).ToArray());
    }

    [Fact]
    public void Plan_IncludesHiddenFiles()
    {
        var path = WriteFile("hidden.txt", "x");
        File.SetAttributes(path, FileAttributes.Hidden);

        try
        {
            var result = new ScanPlanner().Plan(_root, CancellationToken.None);

            Assert.Contains(result.Files, file => file.RelativePath == "hidden.txt");
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public void Plan_MissingRoot_Throws()
    {
        Directory.Delete(_root, recursive: true);

        Assert.ThrowsAny<IOException>(() => new ScanPlanner().Plan(_root, CancellationToken.None));
    }

    [Fact]
    public void Plan_ReparsePoint_IsSkippedAndReported()
    {
        var target = Path.Combine(_root, "target");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "inside.txt"), "x");
        var link = Path.Combine(_root, "link");

        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 当前环境不允许创建符号链接时跳过该断言。
            return;
        }

        var result = new ScanPlanner().Plan(_root, CancellationToken.None);

        Assert.Contains(result.Issues, issue => issue.ErrorCode == "TFS-SCAN-001");
        Assert.DoesNotContain(
            result.Files,
            file => file.RelativePath.StartsWith("link", StringComparison.OrdinalIgnoreCase));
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

    private string WriteFile(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, content);
        return path;
    }
}
