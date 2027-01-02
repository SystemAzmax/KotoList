namespace KotoList.Core.Domain;

/// <summary>
/// 入力した文字の、保存するときの形。保存するときと、入力が変わったかを比べるときに、同じものを使う。
/// 画面の入力欄は、表示しただけで文字を変えて返すことがある（WinUI の <c>TextBox</c> は、改行を CR に変える）ため、
/// そのまま比べると、触っていなくても編集したことになり、ほかの端末の変更を上書きする。
/// </summary>
public static class InputText
{
    /// <summary>1 行の文字（タイトル、リストの名前、ステップ）。改行は空白にし、前後の空白を除く。</summary>
    public static string SingleLine(string? text) => UnifyNewLines(text).Replace('\n', ' ').Trim();

    /// <summary>メモ。改行は LF にそろえ、空白と改行だけなら空にする。</summary>
    public static string Note(string? text) => string.IsNullOrWhiteSpace(text) ? "" : UnifyNewLines(text);

    private static string UnifyNewLines(string? text) =>
        (text ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
}
