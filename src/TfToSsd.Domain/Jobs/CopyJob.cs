using TfToSsd.Domain.Common;

namespace TfToSsd.Domain.Jobs;

/// <summary>
/// 复制任务聚合根
/// </summary>
public sealed class CopyJob
{
    private readonly List<CopyUnit> _units;

    private CopyJob(IEnumerable<CopyUnit> units)
    {
        _units = units.ToList();
    }

    /// <summary>
    /// 任务 ID
    /// </summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>
    /// 任务状态
    /// </summary>
    public JobState State { get; private set; } = JobState.Pending;

    /// <summary>
    /// 最近一次失败原因
    /// </summary>
    public Error? LastError { get; private set; } 

    /// <summary>
    /// 任务包含的单元
    /// </summary>
    public IReadOnlyList<CopyUnit> Units => _units;

    /// <summary>
    /// 创建任务
    /// </summary>
    /// <param name="units">至少一个单元</param>
    /// <returns>成功返回任务；无单元返回失败</returns>
    public static Result<CopyJob> Create(IEnumerable<CopyUnit> units)
    {
        var list = units.ToList();
        if (list.Count == 0)
        {
            return Result<CopyJob>.Failure(new Error("TFS-JOB-001", "任务至少需要一个单元"));
        }

        return Result<CopyJob>.Success(new CopyJob(list));
    }

    /// <summary>
    /// 开始任务
    /// </summary>
    /// <returns>状态迁移结果</returns>
    public Result Start()
    {
        if (State != JobState.Pending)
        {
            return Result.Failure(new Error(
                "TFS-JOB-002",
                $"任务 {Id} 只能从 Pending 开始，当前为 {State}。"));
        }

        State = JobState.Running;
        return Result.Success();
    }

    /// <summary>
    /// 汇总完成
    /// </summary>
    /// <param name="hasFailures">是否存在失败或部分成功</param>
    /// <returns>状态迁移结果</returns>
    public Result Complete(bool hasFailures)
    {
        if (State != JobState.Running)
        {
            return Result.Failure(new Error(
                "TFS-JOB-003",
                $"任务 {Id} 不在 Running 状态， 当前为 {State}。"));
        }

        State = hasFailures ? JobState.CompletedWithErrors : JobState.Completed;
        return Result.Success();
    }

    /// <summary>
    /// 标记任务失败
    /// </summary>
    /// <param name="error">失败原因</param>
    /// <returns>状态迁移结果；进入 Failed 本身是成功迁移</returns>
    public Result MarkFailed(Error error)
    {
        if (State is JobState.Completed or JobState.CompletedWithErrors or JobState.Cancelled)
        {
            return Result.Failure(new Error("TFS-JOB-004", "任务已结束，不能再失败。"));
        }

        State = JobState.Failed;
        LastError = error;
        return Result.Success();
    }

    /// <summary>
    /// 取消任务
    /// </summary>
    /// <returns>状态迁移结果</returns>
    public Result Cancel()
    {
        if (State is JobState.Completed or JobState.CompletedWithErrors or JobState.Failed)
        {
            return Result.Failure(new Error("TFS-JOB-005", "任务已结束，不能取消"));
        }

        State = JobState.Cancelled;
        return Result.Success();
    }
}
