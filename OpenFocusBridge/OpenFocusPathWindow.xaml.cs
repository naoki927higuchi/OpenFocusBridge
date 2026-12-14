using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using OpenFocusBridge.Core;

namespace OpenFocusBridge;

/// <summary>［設定］→［OpenFocusの場所...］。OpenFocus.exe の場所を選ぶ。</summary>
public partial class OpenFocusPathWindow : Window
{
    public OpenFocusPathWindow(string currentPath)
    {
        InitializeComponent();
        PathText.Text = currentPath;
    }

    /// <summary>OKで閉じたときの場所。</summary>
    public string SelectedPath => PathText.Text.Trim().Trim('"');

    private void OnPathChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        bool exists = File.Exists(SelectedPath);
        StatusText.Text = exists ? "見つかりました" : "このパスにファイルがありません";
        StatusText.Foreground = exists ? Brushes.SeaGreen : new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B));
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "OpenFocus.exe を選択",
            Filter = "OpenFocus.exe|OpenFocus.exe|実行ファイル (*.exe)|*.exe",
        };
        try
        {
            var dir = Path.GetDirectoryName(SelectedPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
        }
        catch (ArgumentException) { }
        if (dlg.ShowDialog(this) == true) PathText.Text = dlg.FileName;
    }

    private void OnReset(object sender, RoutedEventArgs e) => PathText.Text = AppSettings.DefaultOpenFocusPath;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (SelectedPath.Length == 0) { PathText.Text = AppSettings.DefaultOpenFocusPath; return; }
        DialogResult = true;
    }
}
