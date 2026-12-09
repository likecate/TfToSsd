using TfToSsd.Domain.Common;
using TfToSsd.Domain.Jobs;

namespace TfToSsd.Domain.Tests;

/// <summary>
/// CopyJob 状态迁移测试
/// </summary>
public sealed class CopyJobTests
{
    private static CopyUnit NewUnit() => new(@"D:\code\C#\2022\Demo\TfToSsd\test\source", @"D:\code\C#\2022\Demo\TfToSsd\test\target", "archive");

    [Fact]
    public void Create_WithoutUnits_ReturnFailure()
    {
        var result = CopyJob.Create(Array.Empty<CopyUnit>());

        Assert.False(result.IsSuccess);
        Assert.Equal("TFS-JOB-001", result.Error!.Code);
    }

    [Fact]
    public void Start_FromPending_MovesToRunning()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;

        var result = job.Start();

        Assert.True(result.IsSuccess);
        Assert.Equal(JobState.Running, job.State);
    }

    [Fact]
    public void Start_WhenAlreadyRunning_ReturnsFailure()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;
        job.Start();

        var result = job.Start();

        Assert.False(result.IsSuccess);
        Assert.Equal("TFS-JOB-002", result.Error!.Code);
    }

    [Fact]
    public void Complete_WithoutFailures_MovesToCompleted()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;
        job.Start();

        var result = job.Complete(hasFailures: false);

        Assert.True(result.IsSuccess);
        Assert.Equal(JobState.Completed, job.State);
    }

    [Fact]
    public void Complete_WithFailures_MovesToCompletedWithErrors()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;
        job.Start();

        var result = job.Complete(hasFailures: true);

        Assert.True(result.IsSuccess);
        Assert.Equal(JobState.CompletedWithErrors, job.State);
    }

    [Fact]
    public void Complete_WhenRunning_ReturnsFailure()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;

        var result = job.Complete(hasFailures: false);

        Assert.False(result.IsSuccess);
        Assert.Equal("TFS-JOB-003", result.Error!.Code);
    }

    [Fact]
    public void MarkFailed_FromRunning_SetsFailedAndError()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;
        job.Start();
        var error = new Error("TFS-JOB-500", "不可恢复错误");

        var result = job.MarkFailed(error);

        Assert.True(result.IsSuccess);
        Assert.Equal(JobState.Failed, job.State);
        Assert.Same(error, job.LastError);
    }

    [Fact]
    public void MarkFailed_AfterCompleted_ReturnFailure()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;
        job.Start();
        job.Complete(hasFailures: false);

        var result = job.MarkFailed(new Error("TFS-JOB-500", "不可恢复错误"));

        Assert.False(result.IsSuccess);
        Assert.Equal("TFS-JOB-004", result.Error!.Code);
    }

    [Fact]
    public void Cancel_FromPending_MovesToCancelled()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;

        var result = job.Cancel();

        Assert.True(result.IsSuccess);
        Assert.Equal(JobState.Cancelled, job.State);
    }

    [Fact]
    public void Cancle_AfterCompleted_ReturnFailure()
    {
        var job = CopyJob.Create(new[] { NewUnit() }).Value!;
        job.Start();
        job.Complete(hasFailures: false);

        var result = job.Cancel();

        Assert.False(result.IsSuccess);
        Assert.Equal("TFS-JOB-005", result.Error!.Code);
    }
}
