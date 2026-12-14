using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenFocusBridgePlugin
{
    /// <summary>
    /// プラグインの文字の言語。ブリッジと同じ設定（%LOCALAPPDATA%\OpenFocusBridge\settings.json の Language）を読む。
    /// 未設定なら、Windowsの表示言語が日本語なら日本語、それ以外は英語（設計.md §3「言語」）。
    /// </summary>
    internal static class PluginText
    {
        public static bool IsEnglish()
        {
            try
            {
                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "OpenFocusBridge", "settings.json");
                if (File.Exists(path))
                {
                    var m = Regex.Match(File.ReadAllText(path), "\"Language\"\\s*:\\s*\"(ja|en)\"");
                    if (m.Success) return m.Groups[1].Value == "en";
                }
            }
            catch (Exception) { }
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ja";
        }

        public static string T(bool english, string ja, string en) => english ? en : ja;
    }
}
