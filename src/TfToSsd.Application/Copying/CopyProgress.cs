namespace TfToSsd.Application.Copying;

/// <summary>
/// 复制进度快照
/// </summary>
/// <param name="TotalFiles">总文件数</param>
/// <param name="CopiedFiles">已复制文件数</param>
/// <param name="SkippedFiles">已跳过文件数</param>
/// <param name="FailedFiles">失败文件数</param>
/// <param name="BytesCopied">已复制的有效字节数</param>
/// <param name="CurrentFile">当前文件相对路径</param>
public sealed record CopyProgress(
    int TotalFiles,
    int CopiedFiles,
    int SkippedFiles,
    int FailedFiles,
    long BytesCopied,
    string? CurrentFile);
