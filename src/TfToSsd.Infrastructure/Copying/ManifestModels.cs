using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using TfToSsd.Domain.Files;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 清单中的单个文件的身份信息和复制结果
/// </summary>
/// <param name="RelativePath">文件的相对路径</param>
/// <param name="Size">文件字节数</param>
/// <param name="LastWriteTimeUtc">最后写入时间（UTC）</param>
/// <param name="SourceHash">源文件的哈希值</param>
/// <param name="TargetHash">目标文件的哈希值</param>
/// <param name="State">文件处理状态</param>
/// <param name="ErrorCode">错误代码</param>
/// <param name="ErrorMessage">错误信息</param>
internal sealed record ManifestFile(
    string RelativePath,
    long Size,
    DateTimeOffset LastWriteTimeUtc,
    string? SourceHash,
    string? TargetHash,
    FileState State,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>
/// 参与哈希计算的内容体
/// </summary>
/// <param name="SchemaVersion">清单格式版本号</param>
/// <param name="RunId">运行ID</param>
/// <param name="Mode">运行模式</param>
/// <param name="Status">运行状态</param>
/// <param name="Files">文件列表</param>
internal sealed record ManifestPayload(
    int SchemaVersion,
    string RunId,
    string Mode,
    string Status,
    IReadOnlyList<ManifestFile> Files);

/// <summary>
/// 最终落盘的清单文档
/// </summary>
/// <param name="SchemaVersion">清单格式版本号</param>
/// <param name="RunId">运行ID</param>
/// <param name="Mode">运行模式</param>
/// <param name="Status">运行状态</param>
/// <param name="ManifestHash">清单哈希值</param>
/// <param name="Signature">签名</param>
/// <param name="Files">文件列表</param>
internal sealed record ManifestDocument(
    int SchemaVersion,
    string RunId,
    string Mode,
    string Status,
    string? ManifestHash,
    string? Signature,
    IReadOnlyList<ManifestFile> Files);

/// <summary>
/// 清单的序列化和哈希编解码器
/// 约定：落盘用可读的JSON格式，哈希计算用紧凑的JSON格式
/// </summary>
internal static class ManifestCodec
{
    /// <summary>
    /// 当前支持并写入的清单 schema 版本
    /// </summary>
    internal const int CurrentSchemaVersion = 1;

    /// <summary>
    /// 落盘清单的JSON序列化选项：美化，便于人工阅读和调试
    /// </summary>
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>哈希规范化的 JSON 选项：紧凑、固定转义与枚举名；修改会影响历史清单校验。</summary>
    private static readonly JsonSerializerOptions _hashOptions = new(JsonSerializerDefaults.Web)
    {
        // 不缩进：摘要只应覆盖内容，不应被空白和换行影响。
        WriteIndented = false,
        // 显式固定转义策略，防止框架默认值变化导致同一内容算出不同字节。
        Encoder = JavaScriptEncoder.Default,
        // 枚举必须与落盘使用同一套转换，否则重算摘要会与写入时不一致。
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// 从清单文档中摘出参与哈希的内容体，丢弃 ManifestHash 与 Signature。
    /// 写入侧和校验侧都必须走这一步，保证两边哈希的输入完全一致。
    /// </summary>
    /// <param name="document">完整的清单文档。</param>
    /// <returns>不含自校验字段的内容体。</returns>
    public static ManifestPayload ToPayload(ManifestDocument document) =>
        new(document.SchemaVersion, document.RunId, document.Mode, document.Status, document.Files);

    /// <summary>
    /// 计算内容体的 SHA-256 摘要。
    /// 直接对 UTF-8 字节哈希，不经过字符串，避免编码差异导致同一内容算出不同结果。
    /// </summary>
    /// <param name="payload">参与哈希的内容体。</param>
    /// <returns>形如 "sha256:xxxx" 的摘要字符串。</returns>
    public static string ComputeHash(ManifestPayload payload)
    {
        var canonical = JsonSerializer.SerializeToUtf8Bytes(payload, _hashOptions);
        var hash = System.Security.Cryptography.SHA256.HashData(canonical);
        return "sha256:" + Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// 将完整清单文档序列化为 UTF-8 字节，供直接写入 manifest 文件使用。
    /// </summary>
    /// <param name="document">要落盘的清单文档（通常已回填 ManifestHash）。</param>
    /// <returns>UTF-8 编码的美化 JSON 字节。</returns>
    public static byte[] Serialize(ManifestDocument document) =>
        JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
}
