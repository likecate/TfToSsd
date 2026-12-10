using TfToSsd.Domain.Jobs;

namespace TfToSsd.Application.Copying;

/// <summary>
/// 任务编排：创建任务、调用复制引擎、汇总状态
/// </summary>
public sealed class CopyJobRunner
{
    private readonly ICopyEngine _engine;

    /// <summary>
    /// 创建编排器
    /// </summary>
    /// <param name="engine">复制引擎端口</param>
    public CopyJobRunner(ICopyEngine engine)
    {
        _engine = engine;
    }

    /// <summary>
    /// 执行复制任务
    /// </summary>
    /// <param name="request">复制请求</param>
    /// <param name="progress">进度回调；可为null</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>复制结果</returns>
    public async Task<CopyResult> RunAsync(
        CopyRequest request,
        IProgress<CopyProgress>? progress,
        CancellationToken cancellationToken)
    {
        var unit = new CopyUnit(request.SourceRoot, request.TargetRoot, "archive");
        var jobResult = CopyJob.Create(new[] { unit });
        if(!jobResult.IsSuccess || jobResult.Value is null)
        {
            return new CopyResult(
                0,
                0,
                0,
                1,
                0,
                false,
                null,
                new[] { new CopyFailure(".", "TFS-JOB-001", jobResult.Error?.Message ?? "任务创建失败。") });
        }

        var job = jobResult.Value;
        _ = job.Start();
        _ = unit.Start();

        var result = await _engine.CopyAsync(request, progress, cancellationToken).ConfigureAwait(false);  // .ConfigureAwait(false) 的意思是：别捕获，完成后随便找个线程池线程继续就行。
        _ = unit.Finish(result.FailedFiles, result.Cancelled);
        _ = job.Complete(result.HasErrors);
        return result;
    }
}
