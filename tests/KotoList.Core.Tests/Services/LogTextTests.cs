using KotoList.Core.Services;

namespace KotoList.Core.Tests.Services;

public class LogTextTests
{
    [Fact]
    public void HideUserProfile_大文字と小文字を区別せずに_利用者のフォルダーを隠す()
    {
        LogText.HideUserProfile(@"'C:\Users\Taro\a.json' と 'c:\users\taro\b' を開けません。", @"C:\Users\Taro")
            .ShouldBe(@"'%USERPROFILE%\a.json' と '%USERPROFILE%\b' を開けません。");
    }

    [Fact]
    public void HideUserProfile_フォルダーが分からなければ何もしない()
    {
        LogText.HideUserProfile("abc", "").ShouldBe("abc");
    }
}
