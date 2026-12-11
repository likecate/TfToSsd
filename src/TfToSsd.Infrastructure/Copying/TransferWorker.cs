using System.Buffers;
using System.Security.Cryptography;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 单文件读取、暂存写入与内联哈希
/// </summary>
internal static class TransferWorker
{
    private const int _bufferSize = 1024 * 1024;  // 1 MB

    /// <summary>
    /// 复制源文件到暂存并计算 SHA-256
    /// </summary>
    /// <param name="file">源文件</param>
    /// <param name="partialPath">暂存路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public static async Task<string> CopyAndHashAsync(
        PlannedFile file,
        string partialPath,
        CancellationToken cancellationToken)
    {
        EnsureSourceUnchanged(file);

        await using var input = new FileStream(
           file.FullPath,
           new FileStreamOptions
           {
               Mode = FileMode.Open,
               Access = FileAccess.Read,
               Share = FileShare.Read,
               Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
               BufferSize = _bufferSize
           });

        return await CopyAndHashAsync(input, file.Size, partialPath, cancellationToken)
            .ConfigureAwait(false);
    }

    internal static async Task<string> CopyAndHashAsync(
        Stream input,
        long expectedSize,
        string partialPath,
        CancellationToken cancellationToken)
    {
        await using var output = new FileStream(
            partialPath,
            new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = _bufferSize
            });

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(_bufferSize);
        long total = 0;

        try
        {
            output.SetLength(expectedSize);

            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(0, _bufferSize), cancellationToken)
                       .ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                total += read;
            }

            if (total != expectedSize)
            {
                throw new SourceChangedException(
                    $"复制不完整：预期 {expectedSize} 字节，实际 {total} 字节。");
            }

            // 同步 fsync：.NET 没有异步版本，属有意为之。
            output.Flush(flushToDisk: true);
            return ToHashString(hash.GetHashAndReset());
        }
        catch
        {
            TryTruncate(output);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 计算文件的 SHA-256 哈希值
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>SHA-256 哈希值</returns>
    public static async Task<string> HashFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = _bufferSize
            });

        using var sha = SHA256.Create();
        var bytes = await sha.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
        return ToHashString(bytes);
    }

    /// <summary>
    /// 统一哈希字符串格式
    /// </summary>
    /// <param name="bytes">哈希字节数组</param>
    /// <returns>格式化后的哈希字符串</returns>
    public static string ToHashString(byte[] bytes) =>
        "sha256:" + Convert.ToHexString(bytes).ToLowerInvariant();

    private static void EnsureSourceUnchanged(PlannedFile file)
    {
        var info = new FileInfo(file.FullPath);

        try
        {
            if (info.Length != file.Size)
            {
                throw new SourceChangedException(
                    $"源文件大小已变化：预期 {file.Size} 字节，实际 {info.Length} 字节。");
            }

            if (info.LastWriteTimeUtc != file.LastWriteTimeUtc.UtcDateTime)
            {
                throw new SourceChangedException(
                    $"源文件修改时间已变化：预期 {file.LastWriteTimeUtc:O}，实际 {info.LastWriteTimeUtc:O}。");
            }
        }
        catch (FileNotFoundException)
        {
            throw new SourceChangedException($"源文件不存在：{file.FullPath}");
        }
        catch (DirectoryNotFoundException)
        {
            throw new SourceChangedException($"源文件所在目录不存在：{file.FullPath}");
        }
    }

    private static void TryTruncate(FileStream output)
    {
        try
        {
            output.SetLength(0);
        }
        catch (IOException)
        {
            // 清理失败不改变原始异常结论。
        }
        catch (UnauthorizedAccessException)
        {
            // 清理失败不改变原始异常结论。
        }
        catch (NotSupportedException)
        {
            // 清理失败不改变原始异常结论。
        }
    }
}

/// <summary>源文件在扫描后发生变化。</summary>
internal sealed class SourceChangedException : IOException
{
    public SourceChangedException(string message)
        : base(message)
    {
    }
}
