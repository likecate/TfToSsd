using System.Text;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 计划复制的文件
/// </summary>
internal sealed record PlannedFile(
    string FullPath,
    string RelativePath,
    long Size,
    DateTimeOffset LastWriteTimeUtc);

/// <summary>
/// 扫描期间发现的问题
/// </summary>
/// <param name="RelativePath">相对路径</param>
/// <param name="ErrorCode">错误码</param>
/// <param name="Message">消息</param>
internal sealed record ScanIssue(
    string RelativePath,
    string ErrorCode,
    string Message);

/// <summary>
/// 扫描结果：可复制文件与扫描问题
/// </summary>
/// <param name="Files">可复制文件列表</param>
/// <param name="Issues">扫描问题列表</param>
internal sealed record ScanResult(
    IReadOnlyList<PlannedFile> Files,
    IReadOnlyList<ScanIssue> Issues);

/// <summary>
/// 扫描源目录并生成复制计划
/// </summary>
internal sealed class ScanPlanner
{
    private static readonly EnumerationOptions _options = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = false,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// 扫描源目录；调用方必须传入已由 PathGuard 校验的完整路径。
    /// </summary>
    /// <param name="sourceRoot">源根目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>扫描结果</returns>
    public ScanResult Plan(string sourceRoot, CancellationToken cancellationToken)
    {
        var files = new List<PlannedFile>();  // 收集所有待处理文件，最终按相对路径排序后返回
        var issues = new List<ScanIssue>();  // 搜集扫描过程中的所有问题 
        var pending = new Stack<DirectoryInfo>();
        var rootDirectory = new DirectoryInfo(sourceRoot);
        var rootPath = rootDirectory.FullName;
        pending.Push(rootDirectory);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            var isRoot = string.Equals(
                directory.FullName,
                rootPath,
                StringComparison.OrdinalIgnoreCase);

            try
            {
                foreach (var entry in directory.EnumerateFileSystemInfos("*", _options))  // 只枚举当前层，"*"同时返回文件和子目录
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            AddIssue(
                                issues,
                                rootPath,
                                entry.FullName,
                                "TFS-SCAN-001",
                                "已跳过重解析点（符号链接/联接/挂载点）");

                            continue;  // 关键：不把该目录入栈，从源头阻断递归进入链接目标
                        }
                        if (entry is DirectoryInfo subdirectory)  // 普通子目录：不读元数据，只安排后续扫描
                        {
                            pending.Push(subdirectory);  // 入栈而非递归调用，避免深目录树导致栈溢出
                            continue;  // 目录不进 files 清单
                        }

                        var file = (FileInfo)entry;
                        files.Add(new PlannedFile(
                            file.FullName,
                            Path.GetRelativePath(rootPath, file.FullName),
                            file.Length,
                            new DateTimeOffset(file.LastWriteTimeUtc)));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        AddIssue(
                            issues,
                            rootPath,
                            entry.FullName,
                            "TFS-IO-002",
                            $"扫描条目失败：{ex.Message}");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (isRoot)  // 根目录读不了
                {
                    throw;  // 重抛后`FileCopyEngine` 的扫描 catch 会把它映射为`TF2-IO-002`
                }

                AddIssue(
                    issues,
                    rootPath,
                    directory.FullName,
                    "TFS-IO-002",
                    $"扫描目录失败：{ex.Message}");
            }
        }

        files.Sort((left, right) =>  // 排序保证同一份源目录每次产生相同顺序，供日志比对/增量判断
        {
            var comparison = StringComparer.OrdinalIgnoreCase.Compare(  // 主序：不区分大小写，符合 windows 文件系统语义
                left.RelativePath,
                right.RelativePath );
            return comparison != 0
                ? comparison
                :StringComparer.Ordinal.Compare(  // 次序：区分大小写兜底
                    left.RelativePath,
                    right.RelativePath);
        });

        return new ScanResult(files, issues);           
    }

    private static void AddIssue(
        ICollection<ScanIssue> issues,
        string rootPath,
        string fullPath,
        string errorCode,
        string message)
    {
        issues.Add(new ScanIssue(
            Path.GetRelativePath(rootPath, fullPath),
            errorCode,
            message));
    }
}
