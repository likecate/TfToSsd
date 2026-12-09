namespace TfToSsd.Application.Copying;

/// <summary>
/// 单文件失败信息
/// </summary>
/// <param name="RelativePath">相对路径</param>
/// <param name="ErrorCode">错误码</param>
/// <param name="Message">用户可读消息</param>
public sealed record CopyFailure(string RelativePath, string ErrorCode, string Message);
