using TfToSsd.Application.Copying;
using TfToSsd.Domain.Common;
using TfToSsd.Domain.Files;

namespace TfToSsd.Infrastructure.Copying;

/// <summary>
/// 基于真实文件系统的复制引擎
/// </summary>
public sealed class FileCopyEngine : ICopyEngine
{
    private readonly ScanPlanner _planner = new();

    /// <inheritdoc />
    /// <remarks>
    /// 单个文件失败不会中断整体复制（"能拷多少拷多少"）；取消会中断循环,
    /// 但仍会写出一份状态为 Partial 的清单，保证中途退出也有可追溯产物。
    /// </remarks>
    public async Task<CopyResult> CopyAsync(
        CopyRequest request,
        IProgress<CopyProgress>? progress,
        CancellationToken cancellationToken)
    {
        // 阶段 0：解析并校验源/目标根目录，失败时连扫描都不做
        if (!PathGuard.TryResolveRoots(
                request.SourceRoot,
                request.TargetRoot,
                out var sourceRoot,
                out var targetRoot,
                out var rootError))
        {
            return Invalid(rootError!);
        }

        // 阶段 1：一次性扫描源目录，得到待复制文件列表与扫描期问题
        ScanResult scan;
        try
        {
            scan = _planner.Plan(sourceRoot, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(files: 0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Invalid(new Error("TFS-IO-002", "扫描源目录失败，请检查权限或设备状态。"));
        }

        var files = scan.Files;

        // 每次运行使用独立的 runId，账本、清单、暂存目录都按它隔离，互不干扰
        var runId = Guid.NewGuid().ToString("N");
        var unitId = Guid.NewGuid().ToString("N");

        // 运行目录放账本与清单，暂存目录放.partial；
        // 两者都在目标盘上，保证后续提交是同卷 rename（原子）
        var runDirectory = Path.Combine(targetRoot, ".TfToSsd", "runs", runId);
        var stagingDirectory = Path.Combine(targetRoot, ".TfToSsd", "staging", runId);

        // 阶段 2：创建目录。失败通常意味着目标盘无权限或空间不足
        try
        {
            Directory.CreateDirectory(runDirectory);
            Directory.CreateDirectory(stagingDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Invalid(new Error("TFS-IO-003", "创建目标暂存目录失败，请检查目标盘权限或空间。"));
        }

        // 阶段 3：创建账本。之后的每一步操作都会追加记录，用于崩溃后还原进度
        LedgerRecorder ledger;
        try
        {
            ledger = await LedgerRecorder.CreateAsync(runDirectory, runId, unitId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(files.Count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Invalid(new Error("TFS-IO-007", "创建账本失败，请检查目标盘权限或空间。"));
        }

        // 用 await using 包住账本，确保所有分支退出时都会关闭写入器
        await using (ledger)
        {
            var failures = new List<CopyFailure>();
            var records = new List<FileRecord>(files.Count + scan.Issues.Count);
            var copied = 0;
            long bytesCopied = 0;
            var cancelled = false;

            // 阶段 4：先把扫描阶段发现的问题落进结果和账本。
            // 这些文件没有进入复制流程，但同样要留痕，否则"扫到了但没拷"就成了黑盒
            foreach (var issue in scan.Issues)
            {
                failures.Add(new CopyFailure(issue.RelativePath, issue.ErrorCode, issue.Message));
                records.Add(new FileRecord(
                    issue.RelativePath,
                    0,
                    DateTimeOffset.MinValue,
                    null,
                    null,
                    FileState.Failed,
                    issue.ErrorCode,
                    issue.Message));

                // 这里用 None：扫描期问题必须记账成功，不应被取消令牌打断
                await ledger.AppendAsync(
                        "failed",
                        issue.RelativePath,
                        0,
                        null,
                        issue.ErrorCode,
                        CancellationToken.None)
                    .ConfigureAwait(false);
            }

            // 阶段 5：逐个复制。两处取消检查：循环开头一次、单文件返回后一次，
            // 保证在文件之间及时响应取消，又不会打断正在进行的单个文件。
            foreach (var file in files)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                try
                {
                    // 单文件返回 true=已提交成功，false=已作为失败记录（失败信息已写入 records/failures/账本）。
                    // 取消以异常形式抛出，由下面的 catch 统一转成 cancelled
                    var succeeded = await CopyOneAsync(
                            file,
                            request,
                            stagingDirectory,
                            targetRoot,
                            ledger,
                            records,
                            failures,
                            cancellationToken)
                        .ConfigureAwait(false);

                    if (succeeded)
                    {
                        copied++;
                        bytesCopied += file.Size;
                    }

                    // 无论成败都报告一次：让 UI 能看到失败数变化和当前处理到哪个文件。
                    progress?.Report(new CopyProgress(
                        files.Count,
                        copied,
                        0,
                        failures.Count,
                        bytesCopied,
                        file.RelativePath));
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    break;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }
            }

            // 阶段 6：定状态。只要有取消或任一失败，就是 Partial
            var status = cancelled || failures.Count > 0 ? "Partial" : "Complete";

            // 阶段 7：写清单。清单在所有文件处理完之后才写，所以中途取消也能拿到完整清单
            var manifestPath = Path.Combine(runDirectory, "manifest.json");
            try
            {
                await ManifestWriter.WriteAsync(
                        manifestPath,
                        runId,
                        request.Mode.ToString(),
                        status,
                        records,
                        CancellationToken.None)
                    .ConfigureAwait(false);
                await ledger.AppendAsync("manifest", ".", 0, null, null, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (ManifestExistsException exception)
            {
                // 清单已存在属于"拒绝覆盖历史"的业务错误，单独用 002 区分
                failures.Add(new CopyFailure(".", "TFS-MANIFEST-002", $"写清单失败：{exception.Message}"));
                manifestPath = string.Empty;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // 其余写入失败统一为 001；失败后清空路径，避免返回一个并不存在的清单地址
                failures.Add(new CopyFailure(".", "TFS-MANIFEST-001", $"写清单失败：{exception.Message}"));
                manifestPath = string.Empty;
            }

            // 阶段 8：汇总结果。清单写失败时 manifestPath 为 null，调用方据此判断清单是否可用
            return new CopyResult(
                files.Count,
                copied,
                0,
                failures.Count,
                bytesCopied,
                cancelled,
                string.IsNullOrEmpty(manifestPath) ? null : manifestPath,
                failures);
        }
    }

    /// <summary>
    /// 处理单个文件：记账 → 校验路径与目标 → 写入暂存 → 终态复核 → 可选回读校验 → 原子提交。
    /// </summary>
    /// <param name="file">扫描阶段生成的待复制文件描述。</param>
    /// <param name="request">复制请求，提供完整性模式等参数。</param>
    /// <param name="stagingDirectory">本次运行的暂存根目录。</param>
    /// <param name="targetRoot">目标根目录，用于解析安全路径。</param>
    /// <param name="ledger">运行账本，记录每个阶段的动作。</param>
    /// <param name="records">清单记录集合，成功/失败都会追加。</param>
    /// <param name="failures">失败明细集合。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>
    /// true 表示文件已原子提交到目标；false 表示该文件被记为失败（原因已写入 records、failures 与账本）。
    /// 取消不通过返回值表达，而是抛出 <see cref="OperationCanceledException"/> 交给调用方统一处理。
    /// </returns>
    private static async Task<bool> CopyOneAsync(
        PlannedFile file,
        CopyRequest request,
        string stagingDirectory,
        string targetRoot,
        LedgerRecorder ledger,
        ICollection<FileRecord> records,
        ICollection<CopyFailure> failures,
        CancellationToken cancellationToken)
    {
        // 跟踪尚未提交的暂存文件；提交成功后置 null，表示所有权已转移给目标文件
        string? partialPath = null;

        try
        {
            // 先记 "planned"：即使后续崩溃，也能从账本看出这个文件曾被计划处理
            await ledger.AppendAsync("planned", file.RelativePath, file.Size, null, null, cancellationToken)
                .ConfigureAwait(false);

            // 解析目标路径，防止 ".." 之类的相对路径逃逸出目标根
            var destination = PathGuard.ResolveSafePath(targetRoot, file.RelativePath);
            if (File.Exists(destination))
            {
                AddFailure(
                    records,
                    failures,
                    file,
                    "TFS-IO-004",
                    "目标文件已存在，拒绝覆盖。");

                await ledger.AppendAsync(
                        "failed",
                        file.RelativePath,
                        file.Size,
                        null,
                        "TFS-IO-004",
                        CancellationToken.None)
                    .ConfigureAwait(false);
                return false;
            }

            // 暂存路径保持在 staging 内部，目标目录里不会出现写了一半的文件
            partialPath = Path.Combine(stagingDirectory, file.RelativePath + ".partial");
            var partialDirectory = Path.GetDirectoryName(partialPath);
            if (partialDirectory is not null)
            {
                Directory.CreateDirectory(partialDirectory);
            }

            // 复制并计算源内容哈希。长度/短读的校验由 TransferWorker 负责
            var sourceHash = await TransferWorker.CopyAndHashAsync(file, partialPath, cancellationToken)
                .ConfigureAwait(false);

            // 复制后终态复核：
            // 1. TransferWorker 负责读取阶段（打开时核对长度、读满后检测短读）；
            // 2. 这里覆盖"读完但源文件被等长改写"这类短读发现不了的变化——
            //    Safe 模式下哈希相等只证明"写入 == 读到"，不能替代这一步
            var current = new FileInfo(file.FullPath);
            if (!current.Exists
                || current.Length != file.Size
                || current.LastWriteTimeUtc != file.LastWriteTimeUtc.UtcDateTime)
            {
                TryDelete(partialPath);
                AddFailure(
                    records,
                    failures,
                    file,
                    "TFS-IO-006",
                    "复制过程中源文件发生变化，已放弃该文件。");

                await ledger.AppendAsync(
                        "failed",
                        file.RelativePath,
                        file.Size,
                        sourceHash,
                        "TFS-IO-006",
                        CancellationToken.None)
                    .ConfigureAwait(false);
                return false;
            }

            // Safe 模式：回读暂存文件重新算哈希，与源哈希比对；Turbo 模式跳过，换取速度。
            string? targetHash = null;
            if (request.Mode == IntegrityMode.Safe)
            {
                targetHash = await VerifyCoordinator.HashAsync(partialPath, cancellationToken).ConfigureAwait(false);
                if (!VerifyCoordinator.Matches(sourceHash, targetHash))
                {
                    TryDelete(partialPath);
                    AddFailure(
                        records,
                        failures,
                        file,
                        "TFS-VERIFY-001",
                        "目标回读哈希与源哈希不一致。");

                    await ledger.AppendAsync(
                            "failed",
                            file.RelativePath,
                            file.Size,
                            sourceHash,
                            "TFS-VERIFY-001",
                            CancellationToken.None)
                        .ConfigureAwait(false);
                    return false;
                }
            }

            // 原子提交：把暂存文件改名到目标位置
            CommitCoordinator.PrepareDestination(destination);
            CommitCoordinator.Commit(partialPath, destination);

            // 所有权已转移：置 null 后，下面 catch 里的清理逻辑不会误删刚提交成功的正式文件
            partialPath = null;

            // 只有回读过目标哈希才算 Verified，否则只是 Committed
            var state = targetHash is null ? FileState.Committed : FileState.Verified;
            records.Add(new FileRecord(
                file.RelativePath,
                file.Size,
                file.LastWriteTimeUtc,
                sourceHash,
                targetHash,
                state));

            await ledger.AppendAsync(
                    "committed",
                    file.RelativePath,
                    file.Size,
                    sourceHash,
                    null,
                    CancellationToken.None)
                .ConfigureAwait(false);

            if (targetHash is not null)
            {
                await ledger.AppendAsync(
                        "verified",
                        file.RelativePath,
                        file.Size,
                        targetHash,
                        null,
                        CancellationToken.None)
                    .ConfigureAwait(false);
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            // 取消是可恢复的中断：清掉暂存文件后原样抛出，由外层统一标记 cancelled
            if (partialPath is not null)
            {
                TryDelete(partialPath);
            }

            throw;
        }
        catch (SourceChangedException exception)
        {
            // TransferWorker 内部也能检测到源文件变化，这里作为第二条路径兜底，统一归到 TFS-IO-006
            if (partialPath is not null)
            {
                TryDelete(partialPath);
            }

            AddFailure(
                records,
                failures,
                file,
                "TFS-IO-006",
                $"复制过程中源文件发生变化：{exception.Message}");

            await ledger.AppendAsync(
                    "failed",
                    file.RelativePath,
                    file.Size,
                    null,
                    "TFS-IO-006",
                    CancellationToken.None)
                .ConfigureAwait(false);
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // 其余 IO 类失败统一为 TFS-IO-005，保留原始异常信息便于排查
            if (partialPath is not null)
            {
                TryDelete(partialPath);
            }

            AddFailure(
                records,
                failures,
                file,
                "TFS-IO-005",
                $"文件复制失败：{exception.Message}");

            await ledger.AppendAsync(
                    "failed",
                    file.RelativePath,
                    file.Size,
                    null,
                    "TFS-IO-005",
                    CancellationToken.None)
                .ConfigureAwait(false);
            return false;
        }
    }

    /// <summary>
    /// 同时向失败明细和清单记录追加一条失败项，保证两处视图始终一致。
    /// </summary>
    private static void AddFailure(
        ICollection<FileRecord> records,
        ICollection<CopyFailure> failures,
        PlannedFile file,
        string errorCode,
        string message)
    {
        failures.Add(new CopyFailure(file.RelativePath, errorCode, message));
        records.Add(new FileRecord(
            file.RelativePath,
            file.Size,
            file.LastWriteTimeUtc,
            null,
            null,
            FileState.Failed,
            errorCode,
            message));
    }

    /// <summary>
    /// 尽力删除暂存文件；清理属于收尾动作，失败不应掩盖原始异常。
    /// </summary>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 清理失败不改变原始失败结论。
        }
        catch (UnauthorizedAccessException)
        {
            // 清理失败不改变原始失败结论。
        }
    }

    /// <summary>
    /// 构造"运行前即失败"的结果：没有文件被处理，失败项固定为一条 "." 记录。
    /// </summary>
    private static CopyResult Invalid(Error error) =>
        new(0, 0, 0, 1, 0, false, null, new[] { new CopyFailure(".", error.Code, error.Message) });

    /// <summary>
    /// 构造"取消"结果：账本和清单可能尚未建立，因此失败列表为空、清单路径为 null。
    /// </summary>
    private static CopyResult Cancelled(int files) =>
        new(files, 0, 0, 0, 0, true, null, Array.Empty<CopyFailure>());
}
