namespace TfToSsd.Application.Copying;

/// <summary>
/// 复制结果
/// </summary>
/// <param name="TotalFiles">总文件数</param>
/// <param name="CopiedFiles">成功复制文件数</param>
/// <param name="SkippedFiles">跳过文件数</param>
/// <param name="FailedFiles">失败文件数</param>
/// <param name="BytesCopied">有效复制字节数</param>
/// <param name="Cancelled">是否取消</param>
/// <param name="ManifestPath">清单路径；未写清单时为 null</param>
/// <param name="Failures">失败列表</param>
public sealed record CopyResult(
    int TotalFiles,
    int CopiedFiles,
    int SkippedFiles,
    int FailedFiles,
    long BytesCopied,
    bool Cancelled,
    string? ManifestPath,
    IReadOnlyList<CopyFailure> Failures)
{
    /// <summary>
    /// 是否无错误完成
    /// </summary>
    public bool Success => !Cancelled && FailedFiles == 0;

    /// <summary>
    /// 是否有错误（失败或取消）
    /// </summary>
    public bool HasErrors => Cancelled || FailedFiles > 0;
}
