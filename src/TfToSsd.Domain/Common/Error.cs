namespace TfToSsd.Domain.Common;

/// <summary>
/// 统一错误信息
/// </summary>
/// <param name="Code">错误码，例如 <c>TFS-IO-004</c></param>
/// <param name="Message">用户可读消息</param>
public sealed record Error(string Code, string Message);
