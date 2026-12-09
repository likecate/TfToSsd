namespace TfToSsd.Domain.Jobs;

/// <summary>
/// 单元生命周期状态
/// </summary>
public enum UnitState
{
    /// <summary>
    /// 待执行
    /// </summary>
    Pending = 0,

    /// <summary>
    /// 执行中
    /// </summary>
    Running = 1,

    /// <summary>
    /// 全部成功
    /// </summary>
    Completed = 2,

    /// <summary>
    /// 部分成功
    /// </summary>
    Partial = 3,

    /// <summary>
    /// 失败
    /// </summary>
    Failed = 4,

    /// <summary>
    /// 已取消
    /// </summary>
    Cancelled = 5
}
