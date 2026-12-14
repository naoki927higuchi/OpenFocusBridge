using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using PhaseOne.Plugin;

namespace OpenFocusBridgePlugin
{
    /// <summary>
    /// Capture One の編集プラグイン。選択したバリアントをCapture Oneに16bit TIFFで書き出させ、
    /// そのパス一覧をブリッジEXE（OpenFocusBridge.exe）へタスクファイルで渡して終了を待ち、
    /// ブリッジが返した画像をCapture Oneに取り込ませる。画面と合成はブリッジ側が受け持つ。
    /// ログは Console.Out → %LOCALAPPDATA%\CaptureOne\Logs\Plugins\<manifestのid>.log
    /// </summary>
    public class OpenFocusBridgePlugin : IEditingPlugin, IVariantProcessing
    {
        private const string StackActionId = "OpenFocusBridge.Stack";

        private static PluginAction StackAction() => new PluginAction(
            PluginText.T(PluginText.IsEnglish(), "OpenFocusで深度合成（OpenFocusBridge）", "Focus stack with OpenFocus (OpenFocusBridge)"), StackActionId)
        {
            Image = MenuIcon.Value,
        };

        /// <summary>メニューのアイコン：プラグインと同じフォルダーの icon.png。読めなければ null（アイコンなし）。</summary>
        private static readonly Lazy<BitmapSource> MenuIcon = new Lazy<BitmapSource>(() =>
        {
            try
            {
                var path = Path.Combine(Path.GetDirectoryName(typeof(OpenFocusBridgePlugin).Assembly.Location) ?? "", "icon.png");
                if (!File.Exists(path)) return null;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;   // ファイルを開いたままにしない
                image.DecodePixelWidth = 32;
                image.UriSource = new Uri(path);
                image.EndInit();
                image.Freeze();                                 // ほかのスレッドからも使えるように
                return image;
            }
            catch (Exception ex)
            {
                Console.Out.WriteLine("Menu icon: " + ex.Message);
                return null;
            }
        });

        #region IEditingPlugin

        public IEnumerable<PluginAction> GetEditingActions(IDictionary<string, int> argInfo)
        {
            int total = argInfo?.Values.Sum() ?? 0;
            Console.Out.WriteLine($"GetEditingActions: {total} files ({string.Join(", ", argInfo?.Select(kv => kv.Key + ":" + kv.Value) ?? new string[0])})");
            // 深度合成は2枚以上で意味がある。
            return total >= 2 ? new[] { StackAction() } : new PluginAction[0];
        }

        public IEnumerable<FileHandlingPluginTask> GetTasks(PluginAction argPluginAction, IEnumerable<string> argFiles)
        {
            // 全ファイルを1つのタスクにまとめる（ブリッジの画面は1回だけ出す）。
            return new[] { new FileHandlingPluginTask(Guid.NewGuid(), argPluginAction, argFiles.ToList()) };
        }

        public PluginActionImageResult StartEditingTask(FileHandlingPluginTask argTask, ReportProgress argProgress)
        {
            var files = argTask.Files.ToList();
            var env = argTask.Environment ?? new Dictionary<PluginTaskEnvironmentKey, string>();
            env.TryGetValue(PluginTaskEnvironmentKey.PluginTaskDestinationFolder, out var dest);
            env.TryGetValue(PluginTaskEnvironmentKey.PluginTaskTemporaryFolder, out var temp);
            env.TryGetValue(PluginTaskEnvironmentKey.PluginTaskExecutingDocumentType, out var docType);
            Console.Out.WriteLine($"StartEditingTask: {files.Count} files, dest={dest}, temp={temp}, doctype={docType}");
            foreach (var f in files.Take(5)) Console.Out.WriteLine("  file: " + f);

            bool en = PluginText.IsEnglish();
            var exe = BridgeLocator.Find(out var tried);
            if (exe == null)
                throw new PluginException(PluginText.T(en, "OpenFocusBridge.exe が見つかりません。探した場所：", "OpenFocusBridge.exe was not found. Searched: ") + tried);

            var work = Path.Combine(Path.GetTempPath(), "OpenFocusBridge");
            Directory.CreateDirectory(work);
            var id = argTask.Identifier.ToString("N");
            var taskPath = Path.Combine(work, "c1-" + id + ".task");
            var resultPath = Path.Combine(work, "c1-" + id + ".result");
            try
            {
                TaskFiles.WriteTask(taskPath, dest ?? "", resultPath, docType ?? "", files);
                var psi = new ProcessStartInfo(exe, "--c1-task \"" + taskPath + "\"")
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                };
                Console.Out.WriteLine("Start: " + exe);
                using (var p = Process.Start(psi))
                {
                    if (p == null) throw new PluginException(PluginText.T(en, "OpenFocusBridge を起動できませんでした。", "Could not start OpenFocusBridge."));
                    while (!p.WaitForExit(300))
                    {
                        if (argProgress != null && argProgress(0, 1, PluginText.T(en, "OpenFocusBridge の画面で操作してください", "Continue in the OpenFocusBridge window")))
                        {
                            Console.Out.WriteLine("Cancelled from Capture One");
                            try { p.Kill(); } catch (Exception) { }
                            throw new PluginOperationCancelled();
                        }
                    }
                    Console.Out.WriteLine("Bridge exited: " + p.ExitCode);
                    if (!File.Exists(resultPath))
                        throw new PluginException(PluginText.T(en,
                            "OpenFocusBridge が結果を返さずに終了しました（終了コード " + p.ExitCode + "）。",
                            "OpenFocusBridge exited without returning a result (exit code " + p.ExitCode + ")."));
                }

                var result = TaskFiles.ReadResult(resultPath);
                Console.Out.WriteLine($"Result: {result.Status} {result.Message} images={result.Images.Count}");
                if (result.Status == TaskFiles.StatusCancelled) throw new PluginOperationCancelled();
                if (result.Status != TaskFiles.StatusOk)
                    throw new PluginException(string.IsNullOrEmpty(result.Message) ? PluginText.T(en, "OpenFocusBridge でエラーが発生しました。", "An error occurred in OpenFocusBridge.") : result.Message);
                argProgress?.Invoke(1, 1, PluginText.T(en, "完了", "Done"));
                return new PluginActionImageResult(result.Images.Where(File.Exists).ToArray());
            }
            finally
            {
                TryDelete(taskPath);
                TryDelete(resultPath);
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
        }

        #endregion

        #region IVariantProcessing

        /// <summary>合成に渡す書き出しの既定：16bit TIFF・無圧縮・拡大縮小なし。</summary>
        public IDictionary<string, object> GetProcessingSettingsForAction(PluginAction argAction)
        {
            return new Dictionary<string, object>
            {
                [ProcessSettings.COSupportedFileFormatsKey] = new[] { ProcessSettings.COProcessFileFormat.COProcessFileFormatTIFF },
                [ProcessSettings.COProcessFileFormatKey] = ProcessSettings.COProcessFileFormat.COProcessFileFormatTIFF,
                [ProcessSettings.COProcessTiffBitsKey] = ProcessSettings.COProcessBits.COProcessBits16bit,
                [ProcessSettings.COProcessTiffCompressionKey] = ProcessSettings.COProcessTiffCompression.COProcessTiffCompressionNone,
                [ProcessSettings.COProcessScaleMethodKey] = ProcessSettings.COProcessScaleMethod.COProcessScaleMethodFixed,
                [ProcessSettings.COProcessFixedScaleKey] = new Dictionary<string, object> { [ProcessSettings.COProcessScaleAmountKey] = 100u },
            };
        }

        /// <summary>色空間などは利用者が選べるように、書き出し設定のタブをすべて見せる。</summary>
        public ProcessingSettingsVisibility GetProcessingSettingsVisibilityForAction(PluginAction argAction)
            => ProcessingSettingsVisibility.ShowAll;

        #endregion
    }
}
