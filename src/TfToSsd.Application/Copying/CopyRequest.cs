namespace TfToSsd.Application.Copying;

/// <summary>
/// 完整性校验模式
/// </summary>
public enum IntegrityMode
{
    /// <summary>
    /// 安全模式：回答目标并比对 SHA-256
    /// </summary>
    Safe = 0,
    /// <summary>
    /// 极速模式：只做内联哈希，不回读；禁止擦除
    /// </summary>
    Turbo = 1
}

/// <summary>
/// 目标文件冲突策略
/// </summary>
public enum OverwitePolicy
{
    /// <summary>
    /// 目标已存在时,当前文件失败
    /// </summary>
    Fail = 0
}

/// <summary>
/// 复制请求
/// </summary>
/// <param name="SourceRoot">源根目录</param>
/// <param name="TargetRoot">目标根目录</param>
/// <param name="Mode">完整性模式</param>
/// <param name="OverwritePolicy">覆盖策略</param>
public sealed record CopyRequest(
    string SourceRoot,
    string TargetRoot,
    IntegrityMode Mode = IntegrityMode.Safe,
    OverwitePolicy OverwritePolicy = OverwitePolicy.Fail);

