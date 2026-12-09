namespace TfToSsd.Domain.Files;

/// <summary>
/// 单文件生命周期状态
/// </summary>
public enum FileState
{
    /// <summary>
    /// 已计划
    /// </summary>
    Planned = 0,

    /// <summary>
    /// 已写入暂存
    /// </summary>
    Staged = 1,

    /// <summary>
    /// 已提交到最终路径
    /// </summary>
    Committed = 2,

    /// <summary>
    /// 安全模式回读校验通过
    /// </summary>
    Verified = 3,

    /// <summary>
    /// 已跳过
    /// </summary>
    Skipped = 4,

    /// <summary>
    /// 失败
    /// </summary>
    Failed = 5
}
