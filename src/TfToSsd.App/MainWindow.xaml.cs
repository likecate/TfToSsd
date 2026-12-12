using Microsoft.Win32;
using System.IO;
using System.Text;
using System.Windows;
using TfToSsd.Application.Copying;

namespace TfToSsd.App;

/// <summary>S0 最小复制入口窗口。</summary>
public partial class MainWindow : Window
{
    private readonly CopyJobRunner _runner;
    private CancellationTokenSource? _cancellation;

    /// <summary>创建主窗口。</summary>
    /// <param name="runner">复制任务编排器，由组合根注入。</param>
    public MainWindow(CopyJobRunner runner)
    {
        _runner = runner;
        InitializeComponent();
    }

    private void BrowseSource_Click(object sender, RoutedEventArgs e)
    {
        SourceBox.Text = PickFolder(SourceBox.Text);
    }

    private void BrowseTarget_Click(object sender, RoutedEventArgs e)
    {
        TargetBox.Text = PickFolder(TargetBox.Text);
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_cancellation is not null)
        {
            return;
        }

        var source = SourceBox.Text.Trim();
        var target = TargetBox.Text.Trim();
        if (source.Length == 0 || target.Length == 0)
        {
            ResultBox.Text = "请填写源目录和目标目录。";
            return;
        }

        var mode = ModeBox.SelectedIndex == 1 ? IntegrityMode.Turbo : IntegrityMode.Safe;
        _cancellation = new CancellationTokenSource();
        SetRunning(true);
        ResultBox.Clear();
        CopyProgressBar.Value = 0;
        StatusText.Text = "正在扫描并复制…";

        var progress = new Progress<CopyProgress>(UpdateProgress);

        try
        {
            var result = await _runner.RunAsync(
                new CopyRequest(source, target, mode),
                progress,
                _cancellation.Token);

            ReportResult(result);
        }
        catch (Exception exception)
        {
            ResultBox.Text = "复制失败：" + exception.Message;
            StatusText.Text = "失败";
        }
        finally
        {
            _cancellation.Dispose();
            _cancellation = null;
            SetRunning(false);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        _cancellation?.Cancel();
        CancelButton.IsEnabled = false;
        StatusText.Text = "正在取消…";
    }

    private void UpdateProgress(CopyProgress progress)
    {
        CopyProgressBar.Maximum = Math.Max(1, progress.TotalFiles);
        CopyProgressBar.Value = progress.CopiedFiles + progress.FailedFiles;
        StatusText.Text =
            $"已复制 {progress.CopiedFiles}/{progress.TotalFiles}，失败 {progress.FailedFiles}，{FormatBytes(progress.BytesCopied)}";
    }

    private void ReportResult(CopyResult result)
    {
        CopyProgressBar.Maximum = Math.Max(1, result.TotalFiles);
        CopyProgressBar.Value = result.CopiedFiles + result.FailedFiles;
        StatusText.Text = result.Cancelled
            ? "已取消"
            : result.Success ? "复制完成（全部校验通过）" : "复制完成，但存在失败文件";

        var text = new StringBuilder();
        text.AppendLine($"总文件数：{result.TotalFiles}");
        text.AppendLine($"成功：{result.CopiedFiles}");
        text.AppendLine($"失败：{result.FailedFiles}");
        text.AppendLine($"字节数：{FormatBytes(result.BytesCopied)}");
        text.AppendLine($"清单：{result.ManifestPath ?? "未生成"}");

        foreach (var failure in result.Failures)
        {
            text.AppendLine($"[{failure.ErrorCode}] {failure.RelativePath}：{failure.Message}");
        }

        ResultBox.Text = text.ToString();
    }

    private void SetRunning(bool running)
    {
        StartButton.IsEnabled = !running;
        CancelButton.IsEnabled = running;
        SourceBox.IsEnabled = !running;
        TargetBox.IsEnabled = !running;
        ModeBox.IsEnabled = !running;
        BrowseSourceButton.IsEnabled = !running;
        BrowseTargetButton.IsEnabled = !running;
    }

    private static string PickFolder(string current)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择目录"
        };

        if (Directory.Exists(current))
        {
            dialog.InitialDirectory = current;
        }

        return dialog.ShowDialog() == true ? dialog.FolderName : current;
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024d:F1} KiB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024d * 1024):F1} MiB",
        _ => $"{bytes / (1024d * 1024 * 1024):F2} GiB"
    };
}
