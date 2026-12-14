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
        Title = Lang.T("OpenFocusの場所", "OpenFocus location");
        PathLabel.Text = Lang.T("OpenFocus.exe の場所：", "Location of OpenFocus.exe:");
        BrowseButton.Content = Lang.T("参照...", "Browse...");
        ResetButton.Content = Lang.T("既定に戻す", "Reset to default");
        CancelButton.Content = Lang.T("キャンセル", "Cancel");
        PathText.Text = currentPath;
    }

    /// <summary>OKで閉じたときの場所。</summary>
    public string SelectedPath => PathText.Text.Trim().Trim('"');

    private void OnPathChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        bool exists = File.Exists(SelectedPath);
        StatusText.Text = exists ? Lang.T("見つかりました", "Found") : Lang.T("このパスにファイルがありません", "No file at this path");
        StatusText.Foreground = exists ? Brushes.SeaGreen : new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B));
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var picked = Browse(this, SelectedPath);
        if (picked != null) PathText.Text = picked;
    }

    /// <summary>OpenFocus.exe を選ぶファイルの画面。選ばなければ null。</summary>
    public static string? Browse(Window owner, string? currentPath)
    {
        var dlg = new OpenFileDialog
        {
            Title = Lang.T("OpenFocus.exe を選択", "Select OpenFocus.exe"),
            Filter = "OpenFocus.exe|OpenFocus.exe|" + Lang.T("実行ファイル", "Programs") + " (*.exe)|*.exe",
        };
        try
        {
            var dir = Path.GetDirectoryName(currentPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
            else if (Directory.Exists(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)))
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        }
        catch (ArgumentException) { }
        return dlg.ShowDialog(owner) == true ? dlg.FileName : null;
    }

    private void OnReset(object sender, RoutedEventArgs e) => PathText.Text = AppSettings.DefaultOpenFocusPath;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (SelectedPath.Length == 0) { PathText.Text = AppSettings.DefaultOpenFocusPath; return; }
        DialogResult = true;
    }
}
