using System.Text.Json;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 运行账本追加写入器；单写者
/// </summary>
internal sealed class LedgerRecorder : IAsyncDisposable
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _runId;
    private readonly string _unitId;
    private long _sequence;

    private LedgerRecorder(string runId, string unitId, StreamWriter writer)
    {
        _runId = runId;
        _unitId = unitId;
        _writer = writer;
    }

    public static async Task<LedgerRecorder> CreateAsync(
        string runDirectory,
        string runId,
        string unitId,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(runDirectory);
        var path = Path.Combine(runDirectory, "ledger.ndjson");
        var stream = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.Read,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = 16 * 1024
            });

        var writer = new StreamWriter(stream)
        {
            AutoFlush = false,
            NewLine = "\n"
        };
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return new LedgerRecorder(runId, unitId, writer);
    }

    public async Task AppendAsync(
        string action,
        string relativePath,
        long size,
        string? hash,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var record = new LedgerRecord(
                1,
                Interlocked.Increment(ref _sequence),
                DateTimeOffset.UtcNow,
                _runId,
                _unitId,
                relativePath,
                action,
                size,
                hash,
                errorCode);

            var json = JsonSerializer.Serialize(record, _jsonOptions);
            await _writer.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await _writer.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private sealed record LedgerRecord(
        int V,
        long Seq,
        DateTimeOffset Ts,
        string RunId,
        string UnitId,
        string Path,
        string Action,
        long Size,
        string? Hash,
        string? ErrorCode);
}
