using System.Globalization;
using KotoList.Core.Models;

namespace KotoList.Core.Tests.Domain;

/// <summary>
/// <see cref="AppDisplayLanguage"/> のテスト。選べる言語、選択肢の位置、画面の文字に使う言語の決め方を検証する。
/// </summary>
public class AppDisplayLanguageTests
{
    [Theory]
    [InlineData("ja-JP", "ja-JP")]
    [InlineData("JA-jp", "ja-JP")]
    [InlineData(" en-us ", "en-US")]
    [InlineData("fr-FR", null)]
    [InlineData("ja", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalize_選べる言語だけを返す(string? language, string? expected) =>
        AppDisplayLanguage.Normalize(language).ShouldBe(expected);

    [Theory]
    [InlineData(null, 0)]
    [InlineData("ja-JP", 1)]
    [InlineData("en-US", 2)]
    public void IndexOf_言語と位置を行き来できる(string? language, int index)
    {
        AppDisplayLanguage.IndexOf(language).ShouldBe(index);
        AppDisplayLanguage.At(index).ShouldBe(language);
    }

    [Fact]
    public void IndexOf_選べない値はWindowsに合わせる()
    {
        AppDisplayLanguage.IndexOf("fr-FR").ShouldBe(0);
        AppDisplayLanguage.At(-1).ShouldBeNull();
        AppDisplayLanguage.At(AppDisplayLanguage.Choices.Count).ShouldBeNull();
    }

    [Theory]
    [InlineData("en-US", "ja-JP")]
    [InlineData("ja-JP", "en-US")]
    [InlineData("ja-JP", "de-DE")]
    public void ResourceLanguage_選んだ言語を使う(string chosen, string windows) =>
        AppDisplayLanguage.ResourceLanguage(chosen, new CultureInfo(windows)).ShouldBe(chosen);

    [Theory]
    [InlineData("ja-JP", "ja-JP")]
    [InlineData("ja", "ja-JP")]
    [InlineData("en-GB", "en-US")]
    [InlineData("de-DE", "en-US")]
    public void ResourceLanguage_Windowsに合わせるときは日本語か英語(string windows, string expected) =>
        AppDisplayLanguage.ResourceLanguage(null, new CultureInfo(windows)).ShouldBe(expected);
}
