namespace TfToSsd.Domain.Jobs;

/// <summary>
/// 任务生命周期状态
/// </summary>
public enum JobState
{
    /// <summary>
    /// 已创建，尚未开始
    /// </summary>
    Pending = 0,

    /// <summary>
    /// 正在复制
    /// </summary>
    Running = 1,

    /// <summary>
    /// 全部成功
    /// </summary>
    Completed = 2,

    /// <summary>
    /// 结束但存在失败/部分成功
    /// </summary>
    CompletedWithErrors = 3,

    /// <summary>
    /// 失败
    /// </summary>
    Failed = 4,

    /// <summary>
    /// 与取消
    /// </summary>
    Cancelled = 5
}
