namespace TfToSsd.Application.Copying;

/// <summary>
/// 复制引擎端口
/// </summary>
public interface ICopyEngine
{
    /// <summary>
    /// 执行一次复制
    /// </summary>
    /// <param name="request">复制请求</param>
    /// <param name="progress">进度报告器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>复制结果</returns>
    Task<CopyResult> CopyAsync(
        CopyRequest request,
        IProgress<CopyProgress>? progress,
        CancellationToken cancellationToken);
}
