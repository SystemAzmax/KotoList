using System.Globalization;
using KotoList.Core.Services;

namespace KotoList.Core.Tests.Services;

/// <summary>
/// <see cref="AppDisplayName"/> のテスト。
/// 表示言語に合わせて、日本語名と英語名を切り替えることを検証します。
/// </summary>
public class AppDisplayNameTests
{
    /// <summary>
    /// 表示言語が日本語の場合は日本語名、それ以外の場合は英語名を返すことを検証します。
    /// </summary>
    [Theory]
    [InlineData("ja-JP", "ことリスト")]
    [InlineData("ja", "ことリスト")]
    [InlineData("en-US", "KotoList")]
    [InlineData("en-GB", "KotoList")]
    [InlineData("zh-CN", "KotoList")]
    [InlineData("de-DE", "KotoList")]
    [InlineData("", "KotoList")]
    public void Get_表示言語_日本語なら日本語名でそれ以外は英語名を返す(string cultureName, string expected)
    {
        var name = AppDisplayName.Get(new CultureInfo(cultureName));

        name.ShouldBe(expected);
    }

    /// <summary>
    /// 現在の表示言語に合ったアプリ名を返すことを検証します。
    /// </summary>
    [Fact]
    public void GetCurrent_表示言語が日本語の場合_日本語名を返す()
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ja-JP");

        try
        {
            AppDisplayName.GetCurrent().ShouldBe("ことリスト");
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }
}
