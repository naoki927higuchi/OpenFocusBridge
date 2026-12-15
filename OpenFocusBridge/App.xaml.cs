using System.Windows;
using System.Windows.Threading;
using OpenFocusBridge.Core;

namespace OpenFocusBridge;

public partial class App : Application
{
    private SingleInstance? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Lang.Current = Lang.Resolve(AppSettings.Load().Language);

        // 残った古いタスク・結果ファイルを消す（設計.md §5「ログと一時ファイルの整理」）。起動を遅らせないよう別スレッドで。
        _ = Task.Run(() =>
        {
            try { TempFiles.DeleteOld(TempFiles.C1WorkFolder, TempFiles.MaxAge, DateTime.UtcNow); } catch (Exception) { }
        });

        // Capture Oneプラグインから「--c1-task <タスクファイル>」で起動された場合。
        // 1回の呼び出しで全ファイルを受け取るので、単一インスタンスの集約は使わない。
        if (e.Args.Length >= 2 && e.Args[0] == C1TaskFile.ArgName)
        {
            C1TaskFile.Task task;
            try { task = C1TaskFile.ReadTask(e.Args[1]); }
            catch (Exception ex)
            {
                MessageBox.Show(Lang.T("Capture Oneからのタスクを読めませんでした。", "Could not read the task from Capture One.") + Environment.NewLine + ex.Message,
                    "OpenFocusBridge", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(2);
                return;
            }
            var c1Win = new MainWindow(task);
            MainWindow = c1Win;
            c1Win.AddFiles(task.Files);
            c1Win.Show();
            // プラグインホストから起動されると背面に出ることがあるため、一度だけ最前面にして前に出す。
            c1Win.Topmost = true;
            c1Win.Activate();
            c1Win.Topmost = false;
            return;
        }

        var paths = InputFiles.ToFullPaths(e.Args, Environment.CurrentDirectory);

        _instance = new SingleInstance();
        if (!_instance.IsPrimary)
        {
            // 二次インスタンス：一次へ渡して終了する。渡せなければ自分で一覧を開く。
            if (paths.Count == 0 || _instance.SendToPrimary(paths))
            {
                _instance.Dispose();
                _instance = null;
                Shutdown();
                return;
            }
        }

        var win = new MainWindow();
        MainWindow = win;
        if (_instance.IsPrimary)
        {
            _instance.FilesReceived += received => Dispatcher.BeginInvoke(() => win.AddFiles(received));
            _instance.StartServer();
        }
        win.AddFiles(paths);
        win.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(Lang.T("予期しないエラーが発生しました。", "An unexpected error occurred.") + Environment.NewLine + Environment.NewLine + e.Exception.Message,
            "OpenFocusBridge", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
