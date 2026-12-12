using System.IO;
using System.Windows;
using System.Windows.Threading;
using TfToSsd.Application.Copying;
using TfToSsd.Infrastructure.Copying;

namespace TfToSsd.App;

/// <summary>
/// S0 应用入口与组合根
/// </summary>
public partial class App : System.Windows.Application
{
    private static readonly object _crashLogLock = new();
    private bool _handlingUiException;

    /// <inheritdoc />
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterGlobalExceptionHandlers();

        try
        {
            var runner = new CopyJobRunner(new FileCopyEngine());
            var window = new MainWindow(runner);
            MainWindow = window;
            window.Show();
        }
        catch (Exception exception)
        {
            var logPath = TryWriteCrashLog("应用启动失败", exception);
            MessageBox.Show(
                $"应用启动失败，已退出。{Environment.NewLine}{Environment.NewLine}{exception.Message}"
                + (logPath is null ? string.Empty : $"{Environment.NewLine}{Environment.NewLine}详细信息：{logPath}"),
                "TFTOSSD",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void RegisterGlobalExceptionHandlers()
    {
        Dispatcher.UnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs args)
    {
        // 标记为已处理，避免单个 UI 异常导致整个进程退出。
        args.Handled = true;

        // 弹窗期间再次触发异常时不再递归弹窗。
        if (_handlingUiException)
        {
            return;
        }

        _handlingUiException = true;
        try
        {
            var logPath = TryWriteCrashLog("未处理的 UI 线程异常", args.Exception);
            MessageBox.Show(
                $"发生未处理的错误：{args.Exception.Message}"
                + (logPath is null ? string.Empty : $"{Environment.NewLine}{Environment.NewLine}详细信息：{logPath}"),
                "TFTOSSD",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _handlingUiException = false;
        }
    }

    private static void OnDomainUnhandledException(object? sender, UnhandledExceptionEventArgs args)
    {
        var context = args.IsTerminating ? "未处理的 AppDomain 异常（进程即将终止）" : "未处理的 AppDomain 异常";
        TryWriteCrashLog(context, args.ExceptionObject);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args)
    {
        TryWriteCrashLog("未观察的任务异常", args.Exception);
        args.SetObserved();
    }

    /// <summary>把异常追加写入崩溃日志；返回日志路径，写入失败时返回 null。</summary>
    private static string? TryWriteCrashLog(string context, object? detail)
    {
        try
        {
            lock (_crashLogLock)
            {
                var directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TFTOSSD",
                    "logs");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "crash.log");
                File.AppendAllText(
                    path,
                    $"{DateTimeOffset.Now:O} [pid {Environment.ProcessId}] {context}{Environment.NewLine}{detail}{Environment.NewLine}{Environment.NewLine}");
                return path;
            }
        }
        catch
        {
            // 日志写入失败不得影响异常处理本身。
            return null;
        }
    }
}

