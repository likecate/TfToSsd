using TfToSsd.Domain.Jobs;

namespace TfToSsd.Domain.Tests;

/// <summary>
/// CopyUnit 状态迁移测试
/// </summary>
public sealed class CopyUnitTests
{
    private static CopyUnit NewUnit() => new(@"D:\code\C#\2022\Demo\TfToSsd\test\source", @"D:\code\C#\2022\Demo\TfToSsd\test\target", "archive");

    [Fact]
    public void Start_FromPending_MovesToRunning()
    {
        var unit = NewUnit();

        var result = unit.Start();

        Assert.True(result.IsSuccess);
        Assert.Equal(UnitState.Running, unit.State);
    }

    [Fact]
    public void Start_WhenAlreadyRunning_ReturnsFailure()
    {
        var unit = NewUnit();
        unit.Start();

        var result = unit.Start();

        Assert.False(result.IsSuccess);
        Assert.Equal("TFS-UNIT-001", result.Error!.Code);
    }

    [Fact]
    public void Finish_WithoutFailures_MovesToCompleted()
    {
        var unit = NewUnit();
        unit.Start();

        var result = unit.Finish(failedFiles: 0, cancelled: false);

        Assert.True(result.IsSuccess);
        Assert.Equal(UnitState.Completed, unit.State);
    }

    [Fact]
    public void Finish_Cancelled_MovesToCancelled()
    {
        var unit = NewUnit();
        unit.Start();

        var result = unit.Finish(failedFiles: 1, cancelled: true);

        Assert.True(result.IsSuccess);
        Assert.Equal(UnitState.Cancelled, unit.State);
    }

    [Fact]
    public void Finish_WithFailures_MovesToPartial()
    {
        var unit = NewUnit();
        unit.Start();

        var result = unit.Finish(failedFiles: 2, cancelled: false);

        Assert.True(result.IsSuccess);
        Assert.Equal(UnitState.Partial, unit.State);
    }

    [Fact]
    public void Finish_WhenNotRunning_ReturnsFailure()
    {
        var unit = NewUnit();

        var result = unit.Finish(failedFiles: 0, cancelled: false);

        Assert.False(result.IsSuccess);
        Assert.Equal("TFS-UNIT-002", result.Error!.Code);
    }
}

