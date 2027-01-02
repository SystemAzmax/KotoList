using KotoList.Core.Domain;

namespace KotoList.Core.Tests.Domain;

public class SortKeyGeneratorTests
{
    [Fact]
    public void Between_両方null_中央の1文字を返す()
    {
        SortKeyGenerator.Between(null, null).ShouldBe("V");
    }

    [Theory]
    [InlineData("V", "W")]
    [InlineData("y", "z")]
    [InlineData("z", "zV")]
    [InlineData("zz", "zzV")]
    [InlineData("V12", "W")]
    public void After_後ろに入るキーを返す(string key, string expected)
    {
        var result = SortKeyGenerator.After(key);

        result.ShouldBe(expected);
        IsOrdered(key, result).ShouldBeTrue();
    }

    [Theory]
    [InlineData("V", "U")]
    [InlineData("2", "1")]
    [InlineData("1", "0V")]
    [InlineData("1V", "1U")]
    [InlineData("01", "00V")]
    public void Before_前に入るキーを返す(string key, string expected)
    {
        var result = SortKeyGenerator.Before(key);

        result.ShouldBe(expected);
        IsOrdered(result, key).ShouldBeTrue();
    }

    [Theory]
    [InlineData("A", "C")]
    [InlineData("A", "B")]
    [InlineData("V", "VV")]
    [InlineData("V1", "W")]
    [InlineData("0V", "1")]
    [InlineData("Az", "B")]
    [InlineData("a", "a1")]
    public void Between_2つのキーの間のキーを返す(string before, string after)
    {
        var result = SortKeyGenerator.Between(before, after);

        IsOrdered(before, result).ShouldBeTrue();
        IsOrdered(result, after).ShouldBeTrue();
        SortKeyGenerator.IsValid(result).ShouldBeTrue();
    }

    [Theory]
    [InlineData("B", "A")]
    [InlineData("A", "A")]
    public void Between_順序が逆か同じなら例外(string before, string after)
    {
        Should.Throw<ArgumentException>(() => SortKeyGenerator.Between(before, after));
    }

    [Theory]
    [InlineData("")]
    [InlineData("A0")]
    [InlineData("A-")]
    [InlineData("あ")]
    public void 形式が正しくないキーは例外(string key)
    {
        Should.Throw<ArgumentException>(() => SortKeyGenerator.Between(key, null));
    }

    [Fact]
    public void 末尾への追加を繰り返しても順序が保たれキーが短い()
    {
        var keys = new List<string> { SortKeyGenerator.First() };
        for (var i = 0; i < 1000; i++)
        {
            keys.Add(SortKeyGenerator.Between(keys[^1], null));
        }

        keys.ShouldBe(keys.Order(StringComparer.Ordinal).ToList());
        keys.Distinct().Count().ShouldBe(keys.Count);
        keys.Max(k => k.Length).ShouldBeLessThanOrEqualTo(40);
    }

    [Fact]
    public void 先頭への追加を繰り返しても順序が保たれる()
    {
        var keys = new List<string> { SortKeyGenerator.First() };
        for (var i = 0; i < 1000; i++)
        {
            keys.Insert(0, SortKeyGenerator.Between(null, keys[0]));
        }

        keys.ShouldBe(keys.Order(StringComparer.Ordinal).ToList());
        keys.Distinct().Count().ShouldBe(keys.Count);
        keys.ShouldAllBe(k => SortKeyGenerator.IsValid(k));
    }

    [Fact]
    public void 同じ位置への挿入を繰り返しても順序が保たれる()
    {
        // 常に先頭 2 つの間に入れる（最もキーが伸びやすい使い方）
        var keys = new List<string> { "A", "B" };
        for (var i = 0; i < 200; i++)
        {
            keys.Insert(1, SortKeyGenerator.Between(keys[0], keys[1]));
        }

        keys.ShouldBe(keys.Order(StringComparer.Ordinal).ToList());
        keys.Distinct().Count().ShouldBe(keys.Count);
        keys.ShouldAllBe(k => SortKeyGenerator.IsValid(k));
    }

    [Fact]
    public void ランダムな位置への挿入でも順序が保たれる()
    {
        var random = new Random(12345);
        var keys = new List<string> { SortKeyGenerator.First() };
        for (var i = 0; i < 2000; i++)
        {
            var index = random.Next(keys.Count + 1);
            var before = index > 0 ? keys[index - 1] : null;
            var after = index < keys.Count ? keys[index] : null;
            keys.Insert(index, SortKeyGenerator.Between(before, after));
        }

        keys.ShouldBe(keys.Order(StringComparer.Ordinal).ToList());
        keys.Distinct().Count().ShouldBe(keys.Count);
        keys.ShouldAllBe(k => SortKeyGenerator.IsValid(k));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Reorder_動かした項目のキーだけを前後の間の値にする(int movedIndex)
    {
        // 並べ替えたあとの順番。動かした項目のキーは、元の位置のキー（順番どおりでない）
        var keys = new List<string?> { "B", "D", "F" };
        keys.Insert(movedIndex, "Z");

        var result = SortKeyGenerator.Reorder(keys, movedIndex);

        result.Count.ShouldBe(4);
        result.Where((_, i) => i != movedIndex).ShouldBe(["B", "D", "F"]);
        result.ShouldBe(result.Order(StringComparer.Ordinal).ToList());
        SortKeyGenerator.IsValid(result[movedIndex]).ShouldBeTrue();
    }

    [Fact]
    public void Reorder_末尾に動かしたら最後のキーの後ろにする()
    {
        var result = SortKeyGenerator.Reorder(["B", "D", "A"], 2);

        result.ShouldBe(["B", "D", "E"]);
    }

    [Fact]
    public void Reorder_1件だけなら中央のキーにする()
    {
        SortKeyGenerator.Reorder(["X"], 0).ShouldBe(["V"]);
    }

    [Theory]
    [InlineData("C", "C")]
    [InlineData("D", "C")]
    [InlineData("C0", "D")]
    [InlineData("", "D")]
    [InlineData(null, "D")]
    public void Reorder_前後のキーから作れなければすべて付け直す(string? before, string after)
    {
        var result = SortKeyGenerator.Reorder([before, "Z", after], 1);

        result.ShouldBe(["V", "W", "X"]);
    }

    [Fact]
    public void Reorder_付け直したキーも順番どおりで正しい形式()
    {
        var keys = Enumerable.Repeat<string?>("A", 100).ToList();

        var result = SortKeyGenerator.Reorder(keys, 50);

        result.ShouldBe(result.Order(StringComparer.Ordinal).ToList());
        result.Distinct().Count().ShouldBe(100);
        result.ShouldAllBe(k => SortKeyGenerator.IsValid(k));
    }

    [Theory]
    [InlineData("X,W,V", 2)] // 末尾に動かすと、W の次の X が、前にあるものと重なる
    [InlineData("X,W,V,Y", 2)] // W と Y の間の X が重なる
    [InlineData("WV,X,W,V", 3)] // 1 回避けても、まだ重なる
    public void Reorder_画面の並びが古くても_ほかのキーと重ならない(string shown, int movedIndex)
    {
        string[] keys = shown.Split(',');

        var result = SortKeyGenerator.Reorder(keys, movedIndex);

        result.ShouldBeUnique();
        IsOrdered(keys[movedIndex - 1], result[movedIndex]).ShouldBeTrue();
        SortKeyGenerator.IsValid(result[movedIndex]).ShouldBeTrue();
        result.Where((_, i) => i != movedIndex).ShouldBe(keys.Where((_, i) => i != movedIndex)); // ほかは変えない
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Reorder_位置が範囲外なら例外(int movedIndex)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => SortKeyGenerator.Reorder(["A", "B"], movedIndex));
    }

    private static bool IsOrdered(string a, string b) => string.CompareOrdinal(a, b) < 0;
}
