using TfToSsd.Domain.Files;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 清单写入：自校验哈希 + 原子写
/// </summary>
internal static class ManifestWriter
{
    /// <summary>
    /// 汇总本次运行的文件结果，生成带自校验哈希的清单，并以"临时文件 + 改名"的方式原子落盘。
    /// 目标文件已存在时拒绝覆盖，抛出 <see cref="ManifestExistsException"/>。
    /// </summary>
    /// <param name="path">清单最终路径；其所在目录不存在时会自动创建。</param>
    /// <param name="runId">本次运行的唯一标识</param>
    /// <param name="mode">运行模式</param>
    /// <param name="status">本次运行的整体结果状态。</param>
    /// <param name="files">领域层的文件记录，将映射为清单条目。</param>
    /// <param name="cancellationToken">取消令牌，仅作用于临时文件的写入阶段。</param>
    public static async Task WriteAsync(
        string path,
        string runId,
        string mode,
        string status,
        IReadOnlyList<FileRecord> files,
        CancellationToken cancellationToken)
    {
        // 领域模型 → 序列化模型：隔离两层，避免 DTO 演进污染业务对象。
        var manifestFiles = files.Select(file => new ManifestFile(
            file.RelativePath,
            file.Size,
            file.LastWriteTimeUtc,
            file.SourceHash,
            file.TargetHash,
            file.State,
            file.ErrorCode,
            file.ErrorMessage)).ToList();

        // 构造参与哈希的内容体；版本号固定为 1，作为清单格式的演进锚点。
        var payload = new ManifestPayload(
            ManifestCodec.CurrentSchemaVersion,
            runId,
            mode,
            status,
            manifestFiles);

        // 先算内容体摘要，再回填进文档，避免"哈希包含自身"的自引用问题。
        var hash = ManifestCodec.ComputeHash(payload);

        // 从 payload 逐字段复制，保证"被哈希的内容"和"被写入的内容"完全一致。
        var document = new ManifestDocument(
            payload.SchemaVersion,
            payload.RunId,
            payload.Mode,
            payload.Status,
            hash,
            Signature: null,
            payload.Files);

        // 落盘用美化格式；哈希用的是另一套紧凑配置，两者互不影响。
        var bytes = ManifestCodec.Serialize(document);

        // 目录可能为空（path 是纯文件名），此时跳过创建，交给当前目录。
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // 临时文件与目标同目录，保证后续 Move 是同卷 rename（原子）；
        // 文件名带 GUID，避免并发写同一目标时互相覆盖临时文件。
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            // 先把完整内容写进临时文件；此时目标路径仍不可见，读者不会读到半截文件。
            await File.WriteAllBytesAsync(temporaryPath, bytes, cancellationToken).ConfigureAwait(false);

            try
            {
                File.Move(temporaryPath, path);
            }
            catch (IOException exception) when (File.Exists(path))
            {
                throw new ManifestExistsException(
                    "TFS-MANIFEST-002: 清单已存在，拒绝覆盖历史。",
                    exception);
            }
        }
        catch
        {
            // 任何失败都尝试清理临时文件
            TryDelete(temporaryPath);
            throw;
        }
    }

    /// <summary>
    /// 尽力删除文件；清理属于收尾动作，失败不应掩盖原始异常。
    /// </summary>
    /// <param name="path">待删除的文件路径。</param>
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // 清理失败不改变原始错误结论。
        }
        catch (UnauthorizedAccessException)
        {
            // 清理失败不改变原始错误结论。
        }
    }
}

/// <summary>清单目标已存在，拒绝覆盖历史。</summary>
internal sealed class ManifestExistsException : IOException
{
    public ManifestExistsException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
