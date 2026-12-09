using TfToSsd.Domain.Common;

namespace TfToSsd.Domain.Jobs;

/// <summary>
/// 一个源到目标归档单元
/// </summary>
public sealed class CopyUnit
{
    /// <summary>
    /// 单元 ID
    /// </summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>
    /// 源根目录
    /// </summary>
    public string SourceRoot { get; }

    /// <summary>
    /// 目标根目录
    /// </summary>
    public string TargetRoot { get; }

    /// <summary>
    /// 归档相对路径
    /// </summary>
    public string ArchivePath { get; }

    /// <summary>
    /// 创建归档单元
    /// </summary>
    /// <param name="sourceRoot">源根目录</param>
    /// <param name="targetRoot">目标根目录</param>
    /// <param name="archivePath">归档相对路径</param>
    public CopyUnit(string sourceRoot, string targetRoot, string archivePath)
    {
        SourceRoot = sourceRoot;
        TargetRoot = targetRoot;
        ArchivePath = archivePath;
    }

    /// <summary>
    /// 单元状态
    /// </summary>
    public UnitState State { get; private set; } = UnitState.Pending;

    /// <summary>
    /// 开始执行
    /// </summary>
    /// <returns>状态迁移结果</returns>
    public Result Start()
    {
        if (State != UnitState.Pending)
        {
            return Result.Failure(new Error(
                "TFS-UNIT-001",
                $"单元 {Id} 只能从 Pending 开始，当前为 {State}。"));
        }

        State = UnitState.Running;
        return Result.Success();
    }

    /// <summary>
    /// 结束单元
    /// </summary>
    /// <param name="failedFiles">失败文件数</param>
    /// <param name="cancelled">是否取消</param>
    /// <returns>状态迁移结果</returns>
    public Result Finish(int failedFiles, bool cancelled)
    {
        if (State != UnitState.Running)
        {
            return Result.Failure(new Error(
                "TFS-UNIT-002",
                $"单元 {Id} 不在运行状态，当前为 {State}。"));
        }

        // 取消优先于失败：UnitState 只能表达单一终态，失败明细由调用方保留在结果与清单中
        State = (cancelled, failedFiles > 0) switch
        {
            (true, _) => UnitState.Cancelled,
            (false, true) => UnitState.Partial,
            _ => UnitState.Completed
        };

        return Result.Success();
    }

}
