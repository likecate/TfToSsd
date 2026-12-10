using TfToSsd.Domain.Common;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 源/目标路径安全校验
/// </summary>
internal static class PathGuard
{
    /// <summary>
    /// 解析并校验源/目标根目录
    /// </summary>
    /// <param name="sourceRoot">源根目录</param>
    /// <param name="targetRoot">目标根目录</param>
    /// <param name="resolvedSource">解析后的源根目录</param>
    /// <param name="resolvedTarget">解析后的目标根目录</param>
    /// <param name="error">错误信息</param>
    /// <returns>解析是否成功</returns>
    public static bool TryResolveRoots(
        string sourceRoot,
        string targetRoot,
        out string resolvedSource,
        out string resolvedTarget,
        out Error? error)
    {
        resolvedSource = string.Empty;
        resolvedTarget = string.Empty;
        error = null;

        if (string.IsNullOrWhiteSpace(sourceRoot))
        {
            error = new Error("TFS-PATH-001", "源根目录不能为空");
            return false;
        }

        if (string.IsNullOrWhiteSpace(targetRoot))
        {
            error = new Error("TFS-PATH-002", "目标根目录不能为空");
            return false;
        }

        try
        {
            resolvedSource = Path.GetFullPath(sourceRoot);
            resolvedTarget = Path.GetFullPath(targetRoot); 
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = new Error("TFS-PATH-003", $"源目录或目标目录不是合法路径。");
            return false;
        }

        if (!Directory.Exists(resolvedSource))
        {
            error = new Error("TFS-IO-001", $"源目录不存在：{resolvedSource}");
            return false;
        }

        if (IsSameOrNested(resolvedSource, resolvedTarget))
        {
            error = new Error("TFS-PATH-004", $"源目录和目标目录不能相同或嵌套。源目录：{resolvedSource}，目标目录：{resolvedTarget}");
            return false;
        }

        return true;
    }

    /// <summary>
    /// 解析相对路径为安全的绝对路径，防止越界访问
    /// </summary>
    /// <param name="root">根目录</param>
    /// <param name="relativePath">相对路径</param>
    /// <returns>安全的绝对路径</returns>
    public static string ResolveSafePath(string root, string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"TFS-PATH-005: {fullPath} 不在根目录 {root} 下");
        }

        return fullPath;
    }

    // 入参必须是 Path.GetFullPath() 解析后的路径；这里只裁掉末尾分隔符后做边界比较
    private static bool IsSameOrNested(string sourceRoot, string targetRoot)
    {
        var source = sourceRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var target = targetRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;

        return string.Equals(source, target, Comparison)
            || IsAncestor(source, target, Comparison)
            || IsAncestor(target, source, Comparison);
    }

    // 判断 outer 是否是 inner 的父目录
    private static bool IsAncestor(string outer, string inner, StringComparison comparison) =>
        outer.Length < inner.Length
        && inner[outer.Length] == Path.DirectorySeparatorChar
        && string.Compare(outer, 0, inner, 0, outer.Length, comparison) == 0;
}
