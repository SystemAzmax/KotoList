using KotoList.Core.Domain;

namespace KotoList.Core.Tests.Domain;

public sealed class InputTextTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData(" \r\n ", "")]
    [InlineData(" 買い物 \u3000", "買い物")]
    [InlineData("一行目\n二行目", "一行目 二行目")]
    [InlineData("一行目\r\n二行目\r", "一行目 二行目")]
    public void SingleLine_改行は空白にし_前後の空白を除く(string? text, string expected) =>
        InputText.SingleLine(text).ShouldBe(expected);

    [Theory]
    [InlineData(null, "")]
    [InlineData(" \r\n ", "")]
    [InlineData(" 字下げ\r", " 字下げ\n")]
    [InlineData("a\r\nb\rc\nd", "a\nb\nc\nd")]
    public void Note_改行を_LF_にそろえ_空白だけなら空にする(string? text, string expected) =>
        InputText.Note(text).ShouldBe(expected);
}
