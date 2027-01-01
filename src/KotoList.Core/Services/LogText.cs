namespace KotoList.Core.Services;

/// <summary>ログに書く文の整え方。</summary>
public static class LogText
{
    private const string Placeholder = "%USERPROFILE%";

    /// <summary>
    /// 利用者のフォルダーのパス（<c>C:\Users\名前</c>）を <c>%USERPROFILE%</c> に置き換える。
    /// 例外の文にはファイルのパスが入ることがあり、そこに利用者の名前が含まれるため。
    /// </summary>
    /// <param name="text">ログに書く文。</param>
    /// <param name="userProfilePath">利用者のフォルダーのパス。空なら何もしない。</param>
    public static string HideUserProfile(string text, string userProfilePath)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.IsNullOrEmpty(userProfilePath)
            ? text
            : text.Replace(userProfilePath, Placeholder, StringComparison.OrdinalIgnoreCase);
    }
}
