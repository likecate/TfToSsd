namespace TfToSsd.Contracts.Elevation;

/// <summary>提权助手协议常量。</summary>
public static class ElevationProtocol
{
    /// <summary>当前协议版本；不兼容变更必须递增。</summary>
    public const int Version = 1;

    /// <summary>单次请求允许的最大字节数。</summary>
    public const int MaxRequestBytes = 64 * 1024;
}

/// <summary>提权操作白名单。</summary>
public enum ElevationOperation
{
    /// <summary>安全弹出卷。</summary>
    EjectVolume = 1,

    /// <summary>快速格式化卷（首版不做安全覆写）。</summary>
    FormatVolume = 2
}

/// <summary>提权请求。</summary>
/// <param name="ProtocolVersion">协议版本，必须等于 <see cref="ElevationProtocol.Version"/>。</param>
/// <param name="RequestId">请求唯一标识，用于幂等与审计关联。</param>
/// <param name="Operation">白名单操作。</param>
/// <param name="TargetIdentity">目标卷/设备身份（卷 GUID 或设备序列号）。</param>
/// <param name="Nonce">一次性随机串，用于防重放。</param>
/// <param name="CallerExecutablePath">调用方可执行文件完整路径。</param>
/// <param name="CallerFileHash">调用方可执行文件 SHA-256；用于调用方校验。</param>
/// <param name="IssuedAtUtc">请求签发时间（UTC）。</param>
public sealed record ElevationRequest(
    int ProtocolVersion,
    string RequestId,
    ElevationOperation Operation,
    string TargetIdentity,
    string Nonce,
    string CallerExecutablePath,
    string? CallerFileHash,
    DateTimeOffset IssuedAtUtc);

/// <summary>提权响应。</summary>
/// <param name="ProtocolVersion">协议版本。</param>
/// <param name="RequestId">对应请求 ID。</param>
/// <param name="Accepted">是否执行成功。</param>
/// <param name="ErrorCode">失败错误码；成功时为 null。</param>
/// <param name="Message">用户可读说明。</param>
public sealed record ElevationResponse(
    int ProtocolVersion,
    string RequestId,
    bool Accepted,
    string? ErrorCode,
    string? Message);
