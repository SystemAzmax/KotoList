using System.Globalization;

namespace KotoList.Core.Models;

/// <summary>
/// 表示の言語の値を扱う（StoreReleaseKit の「外観と表示の言語」。設計書 2.3.2）。UI に依存しない。
/// </summary>
/// <remarks>
/// 選べるのは、アプリが持っている言語（日本語と英語）と「Windows の設定に合わせる」（<c>null</c>）だけ。
/// その PC だけの設定で、端末の間では同期しない。
/// </remarks>
public static class AppDisplayLanguage
{
    /// <summary>日本語の言語タグ。</summary>
    public const string Japanese = "ja-JP";

    /// <summary>英語の言語タグ。</summary>
    public const string English = "en-US";

    /// <summary>選択肢に出す日本語の名前。どちらの言語の画面でも、この名前で出す（訳さない）。</summary>
    public const string JapaneseName = "日本語";

    /// <summary>選択肢に出す英語の名前。どちらの言語の画面でも、この名前で出す（訳さない）。</summary>
    public const string EnglishName = "English";

    /// <summary>選べる言語（選択肢の並び順）。<c>null</c> は Windows の設定に合わせる。</summary>
    public static IReadOnlyList<string?> Choices { get; } = [null, Japanese, English];

    /// <summary>
    /// 選べる言語なら、その言語タグにそろえる。それ以外（<c>null</c> を含む）は <c>null</c>（Windows に合わせる）。
    /// </summary>
    public static string? Normalize(string? language) =>
        Choices.FirstOrDefault(choice =>
            choice is not null && string.Equals(choice, language?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>選択肢での位置（ComboBox の SelectedIndex 用）。選べない言語は 0（Windows に合わせる）。</summary>
    public static int IndexOf(string? language)
    {
        var normalized = Normalize(language);
        for (var i = 0; i < Choices.Count; i++)
        {
            if (Choices[i] == normalized)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>選択肢の位置から言語タグを返す。範囲の外と Windows に合わせるときは <c>null</c>。</summary>
    public static string? At(int index) => index >= 0 && index < Choices.Count ? Choices[index] : null;

    /// <summary>
    /// 画面の文字に使う言語を決める。選んだ言語があればその言語。
    /// 無ければ、Windows の表示言語が日本語なら日本語、それ以外は英語。
    /// </summary>
    public static string ResourceLanguage(string? chosen, CultureInfo windowsCulture)
    {
        ArgumentNullException.ThrowIfNull(windowsCulture);
        return Normalize(chosen)
            ?? (windowsCulture.TwoLetterISOLanguageName == "ja" ? Japanese : English);
    }
}
