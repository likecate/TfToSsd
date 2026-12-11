namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 暂存文件到最终路径的原子提交
/// </summary>
internal static class CommintCoordinator
{
    /// <summary>确认目标不存在并创建父目录。</summary>
    public static void PrepareDestination(string destination)
    {
        if (File.Exists(destination))
        {
            throw new IOException("TFS-IO-004: 目标文件已存在，拒绝覆盖。");
        }

        var directory = Path.GetDirectoryName(destination);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }
    }

    /// <summary>同卷原子改名。</summary>
    public static void Commit(string partialPath, string destination)
    {
        if (File.Exists(destination))
        {
            throw new IOException("TFS-IO-004: 目标文件已存在，拒绝覆盖。");
        }

        File.Move(partialPath, destination);
    }
}
