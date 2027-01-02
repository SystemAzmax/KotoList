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
    [InlineData("C0", "D")]
    [InlineData("", "D")]
    [InlineData(null, "D")]
    public void Reorder_前のキーの形式が正しくなければすべて付け直す(string? before, string after)
    {
        var result = SortKeyGenerator.Reorder([before, "Z", after], 1);

        result.ShouldBe(["V", "W", "X"]);
    }

    [Theory]
    [InlineData("B,C,Z,C,D,E", 2, "B,C,CG,CV,D,E")] // 前後が同じ。後ろの 1 件だけを、次の D との間に入れる
    [InlineData("B,C,Z,C,C,C,D", 2, "B,C,C8,CG,CV,Cl,D")]
    [InlineData("B,C,C,Z,C,D", 3, "B,C,C,CG,CV,D")] // 前にある重複は変えない
    [InlineData("B,C,Z,C", 2, "B,C,D,E")] // 後ろに何も無い
    [InlineData("D,Z,C,F", 1, "D,DV,E,F")] // 逆順
    [InlineData("B,Z,C0,D", 1, "B,BV,C,D")] // 後ろの形式が正しくない
    [InlineData("Z,,D", 0, "B,C,D")]
    public void Reorder_前後の間に入れられなければ_続く項目だけを付け直す(string shown, int movedIndex, string expected)
    {
        string[] keys = shown.Split(',');

        var result = SortKeyGenerator.Reorder(keys, movedIndex);

        string.Join(",", result).ShouldBe(expected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reorder_同じキーがたくさんあっても_付け直したキーは順番どおりで短い(bool hasFollowing)
    {
        var keys = Enumerable.Repeat("A", 400).ToList();
        if (hasFollowing)
        {
            keys.Add("B");
        }

        const int movedIndex = 50;
        var result = SortKeyGenerator.Reorder(keys, movedIndex);

        result.Take(movedIndex).ShouldAllBe(k => k == "A"); // 前にあるものは変えない
        var changed = result.Skip(movedIndex - 1).ToList();
        changed.ShouldBeUnique();
        changed.ShouldBe(changed.Order(StringComparer.Ordinal).ToList());
        result.ShouldAllBe(k => SortKeyGenerator.IsValid(k) && k.Length <= 20);
    }

    [Fact]
    public void Reorder_乱数で並べ替えても_動かした所の順番が合い_変えないキーと重ならない()
    {
        var random = new Random(20270103);
        for (var n = 0; n < 5000; n++)
        {
            // 重複、逆順、形式が正しくないものを混ぜる
            var keys = Enumerable.Range(0, random.Next(2, 9))
                .Select(_ => random.Next(12) == 0 ? "A0" : SortKeyGenerator.Digits[random.Next(10, 16)].ToString() + (random.Next(3) == 0 ? "V" : ""))
                .ToList();
            var movedIndex = random.Next(keys.Count);

            var result = SortKeyGenerator.Reorder(keys, movedIndex);

            var moved = result[movedIndex];
            var shown = string.Join(",", keys) + " @" + movedIndex + " → " + string.Join(",", result);
            result.Count(k => k == moved).ShouldBe(1, shown);
            (movedIndex == 0 || IsOrdered(result[movedIndex - 1], moved)).ShouldBeTrue(shown);
            (movedIndex == keys.Count - 1 || IsOrdered(moved, result[movedIndex + 1])).ShouldBeTrue(shown);
            for (var i = 0; i < keys.Count; i++)
            {
                if (i != movedIndex && result[i] != keys[i])
                {
                    result.Count(k => k == result[i]).ShouldBe(1, shown); // 付け直したものも重ならない
                }
            }
        }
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
