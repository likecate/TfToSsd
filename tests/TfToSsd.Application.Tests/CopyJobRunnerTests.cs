using TfToSsd.Application.Copying;

namespace TfToSsd.Application.Tests;

/// <summary>
/// CopyJobRunner 编排测试
/// </summary>
public sealed class CopyJobRunnerTests
{
    [Fact]
    public async Task RunAsync_ForwardRequestAndReturnsEngineResult()
    {
        // Arrange
        var expected = new CopyResult(
            2,
            2,
            2,
            0,
            1024,
            false,
            @"D:target\.TfToSsd\runs\1\manifest.json",
            Array.Empty<CopyFailure>());
        var engine = new FakeCopyEngine(_ => expected);
        var runner = new CopyJobRunner(engine);
        var request = new CopyRequest(@"C:\source", @"D:\target", IntegrityMode.Safe);

        // Act
        var result = await runner.RunAsync(request, progress: null, CancellationToken.None);

        // Assert
        Assert.Same(expected, result);
        Assert.Same(request, engine.LastRequest);
        Assert.False(engine.LastToken.IsCancellationRequested);
        Assert.True(result.Success);
    }

    [Fact]
    public async Task RunAsync_FailureResult_IsReturnedAsIs()
    {
        var failure = new CopyFailure("a.txt", "TFS-IO-004", "目标文件已存在，拒绝覆盖。");
        var expected = new CopyResult(1, 0, 0, 1, 0, false, null, new[] { failure });
        var runner = new CopyJobRunner(new FakeCopyEngine(_ => expected));

        var result = await runner.RunAsync(
            new CopyRequest(@"C:\source", @"D:\target"),
            progress: null,
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.True(result.HasErrors);
        Assert.Same(failure, Assert.Single(result.Failures));
    }

    [Fact]
    public async Task RunAsync_CancelledResult_IsReturnedAsIs()
    {
        var expected = new CopyResult(3, 1, 0, 0, 512, true, null, Array.Empty<CopyFailure>());
        var runner = new CopyJobRunner(new FakeCopyEngine(_ => expected));

        var result = await runner.RunAsync(
            new CopyRequest(@"C:\source", @"D:\target"),
            progress: null,
            CancellationToken.None);

        Assert.True(result.Cancelled);
        Assert.True(result.HasErrors);
        Assert.False(result.Success);
    }

    [Fact]
    public async Task RunAsync_PassesCancellationTokenToEngine()
    {
        using var cancellation = new CancellationTokenSource();
        var engine = new FakeCopyEngine(_ => new CopyResult(
            0, 0, 0, 0, 0, true, null, Array.Empty<CopyFailure>()));
        var runner = new CopyJobRunner(engine);

        await runner.RunAsync(
            new CopyRequest(@"C:\source", @"D:\target"),
            progress: null,
            cancellation.Token);

        Assert.Equal(cancellation.Token, engine.LastToken);
    }

    private sealed class FakeCopyEngine : ICopyEngine
    {
        private readonly Func<CopyRequest, CopyResult> _resultFactory;

        public FakeCopyEngine(Func<CopyRequest, CopyResult> resultFactory)
        {
            _resultFactory = resultFactory;
        }

        public CopyRequest? LastRequest { get; private set; }

        public CancellationToken LastToken { get; private set; }

        public Task<CopyResult> CopyAsync(
            CopyRequest request,
            IProgress<CopyProgress>? progress,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastToken = cancellationToken;
            return Task.FromResult(_resultFactory(request));
        }
    }
}
