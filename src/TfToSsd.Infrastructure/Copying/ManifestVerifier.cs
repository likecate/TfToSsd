using System.Text.Json;
using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 清单离线复核工具
/// </summary>
public static class ManifestVerifier
{
    /// <summary>
    /// 校验清单自哈希
    /// </summary>
    /// <param name="manifestPath">清单路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>清单存在、格式合法、schema 版本受支持且哈希一致时返回 true。</returns>
    /// <exception cref="IOException">读取清单时发生 I/O 错误。</exception>
    /// <exception cref="UnauthorizedAccessException">没有读取清单的权限。</exception>
    public static async Task<bool> VerifyAsync(string manifestPath, CancellationToken cancellationToken = default)
    {
        // 没有清单不算错误，是离线复核场景下的一种正常结论。
        if (!File.Exists(manifestPath))
        {
            return false;
        }

        // 只读打开并允许并发读，同时阻止写入和删除，保证校验期间文件内容不会被改动。
        await using var stream = new FileStream(
            manifestPath,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan
            });

        ManifestDocument? document;
        try
        {
            document = await JsonSerializer.DeserializeAsync<ManifestDocument>(
                stream,
                ManifestCodec.JsonOptions,
                cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            // 格式损坏、空文件或截断一律视为不可信，不向调用方抛出解析异常。
            return false;
        }

        if (document is null
            || document.SchemaVersion != ManifestCodec.CurrentSchemaVersion
            || document.ManifestHash is null)
        {
            return false;
        }

        var payload = ManifestCodec.ToPayload(document);
        var expected = ManifestCodec.ComputeHash(payload);
        return string.Equals(expected, document.ManifestHash, StringComparison.Ordinal);
    }
}
