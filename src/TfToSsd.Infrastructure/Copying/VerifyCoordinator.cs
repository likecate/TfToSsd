using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>安全模式回读校验。</summary>
internal static class VerifyCoordinator
{
    /// <summary>回读暂存文件并计算 SHA-256。</summary>
    public static Task<string> HashAsync(string path, CancellationToken cancellationToken) =>
        TransferWorker.HashFileAsync(path, cancellationToken);

    /// <summary>比较源/目标哈希。</summary>
    public static bool Matches(string sourceHash, string targetHash) =>
        string.Equals(sourceHash, targetHash, StringComparison.Ordinal);
}
