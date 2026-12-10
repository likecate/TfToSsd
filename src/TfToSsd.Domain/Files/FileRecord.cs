namespace TfToSsd.Domain.Files;

/// <summary>
/// 单个文件的复制结果记录
/// </summary>
/// <param name="RelativePath">相对源根目录的路径</param>
/// <param name="Size">文件字节数</param>
/// <param name="LastWriteTimeUtc">源文件最后写入时间（UTC）</param>
/// <param name="SourceHash">源文件 SHA-256 哈希值；失败时为 null</param>
/// <param name="TargetHash">目标回读 SHA-256 哈希值；极速模式为 null</param>
/// <param name="State">文件状态</param>
/// <param name="ErrorCode">失败错误码；成功时为 null</param>
/// <param name="ErrorMessage">失败消息；成功时为 null</param>
public sealed record FileRecord(
    string RelativePath,
    long Size,
    DateTimeOffset LastWriteTimeUtc,
    string? SourceHash,
    string? TargetHash,
    FileState State,
    string? ErrorCode = null,
    string? ErrorMessage = null);
