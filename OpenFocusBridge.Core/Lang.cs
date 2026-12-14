using System.Globalization;

namespace OpenFocusBridge.Core;

/// <summary>画面の言語（日本語・英語）。文字列は呼び出し側で <see cref="T"/> に両方を渡す（設計.md §3「言語」）。</summary>
public static class Lang
{
    public const string Japanese = "ja";
    public const string English = "en";

    private static volatile string _current = Japanese;

    /// <summary>今の言語（"ja" または "en"）。</summary>
    public static string Current
    {
        get => _current;
        set => _current = value == English ? English : Japanese;
    }

    public static bool IsEnglish => _current == English;

    /// <summary>今の言語の文字列を選ぶ。</summary>
    public static string T(string ja, string en) => IsEnglish ? en : ja;

    /// <summary>設定の値が "ja"・"en" ならそれ、未設定・不明ならWindowsの表示言語から決める。</summary>
    public static string Resolve(string? setting) => setting switch
    {
        Japanese => Japanese,
        English => English,
        _ => ForCulture(CultureInfo.CurrentUICulture),
    };

    public static string ForCulture(CultureInfo culture) =>
        culture.TwoLetterISOLanguageName == "ja" ? Japanese : English;
}
