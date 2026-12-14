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
        MessageBox.Show("予期しないエラーが発生しました。" + Environment.NewLine + Environment.NewLine + e.Exception.Message,
            "OpenFocusBridge", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
