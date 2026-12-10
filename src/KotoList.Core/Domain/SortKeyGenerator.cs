namespace KotoList.Core.Domain;

/// <summary>
/// 並び順のキー（文字列）を作る（設計書 5.3。LexoRank 方式）。
/// </summary>
/// <remarks>
/// <para>
/// キーは 0-9A-Za-z の 62 進数の小数（「0.」を省いた小数部）とみなし、文字列の序数比較
/// （<see cref="string.CompareOrdinal(string, string)"/>）で並べる。
/// 2 つのキーの間には必ず別のキーを作れるので、項目を移動しても、移動した 1 件だけを更新すればよい。
/// </para>
/// <para>
/// 末尾が最小の文字（'0'）のキーは作らない。末尾が '0' だと、その直前に入るキーを作れなくなるため。
/// </para>
/// </remarks>
public static class SortKeyGenerator
{
    /// <summary>キーに使う文字（序数比較の昇順）。</summary>
    public const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private const int Base = 62;
    private const int MidDigit = Base / 2;

    /// <summary>
    /// <paramref name="before"/> と <paramref name="after"/> の間に入るキーを作る。
    /// </summary>
    /// <param name="before">直前の項目のキー。先頭に入れるときは null。</param>
    /// <param name="after">直後の項目のキー。末尾に入れるときは null。</param>
    /// <exception cref="ArgumentException">キーの形式が正しくないか、<paramref name="before"/> が <paramref name="after"/> より前にない。</exception>
    public static string Between(string? before, string? after)
    {
        if (before is not null)
        {
            Validate(before, nameof(before));
        }

        if (after is not null)
        {
            Validate(after, nameof(after));
        }

        if (before is not null && after is not null && string.CompareOrdinal(before, after) >= 0)
        {
            throw new ArgumentException($"'{before}' は '{after}' より前のキーでなければなりません。", nameof(before));
        }

        return (before, after) switch
        {
            (null, null) => Digits[MidDigit].ToString(),
            (_, null) => After(before),
            (null, _) => Before(after),
            _ => Midpoint(before, after),
        };
    }

    /// <summary>最初の項目のキー。</summary>
    public static string First() => Between(null, null);

    /// <summary>
    /// <paramref name="key"/> の後ろに入るキーを作る（末尾への追加）。
    /// 末尾への追加を繰り返してもキーが長くなりにくいよう、中間ではなく 1 つ大きい値にする。
    /// </summary>
    public static string After(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return Digits[MidDigit].ToString();
        }

        Validate(key, nameof(key));

        var digit = IndexOf(key[0]);
        return digit < Base - 1
            ? Digits[digit + 1].ToString()
            : key[0] + After(key[1..]);
    }

    /// <summary>
    /// <paramref name="key"/> の前に入るキーを作る（先頭への追加）。
    /// 先頭への追加を繰り返してもキーが長くなりにくいよう、中間ではなく 1 つ小さい値にする。
    /// </summary>
    public static string Before(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return Digits[MidDigit].ToString();
        }

        Validate(key, nameof(key));
        return BeforeCore(key);
    }

    /// <summary>キーとして正しい形式か（空でない、使える文字だけ、末尾が '0' でない）。</summary>
    public static bool IsValid(string? key) =>
        !string.IsNullOrEmpty(key)
        && key[^1] != Digits[0]
        && key.All(c => IndexOf(c) >= 0);

    private static string BeforeCore(string key)
    {
        var digit = IndexOf(key[0]);
        if (digit >= 2)
        {
            return Digits[digit - 1].ToString();
        }

        if (key.Length == 1)
        {
            // key は "1"（末尾が '0' のキーは無い）。"0V" は "1" より前で、末尾も '0' でない
            return Digits[0].ToString() + Digits[MidDigit];
        }

        return key[0] + BeforeCore(key[1..]);
    }

    /// <summary>
    /// a &lt; b の 2 つのキーの中間を作る。a は空文字（キーの最小値）でもよい。b が null なら上限なし。
    /// （David Greenspan の fractional indexing の midpoint と同じ考え方）
    /// </summary>
    private static string Midpoint(string a, string? b)
    {
        if (b is not null)
        {
            // 共通の接頭辞を除いてから中間を求める（a の足りない桁は '0' とみなす）
            var n = 0;
            while (n < b.Length && (n < a.Length ? a[n] : Digits[0]) == b[n])
            {
                n++;
            }

            if (n > 0)
            {
                return b[..n] + Midpoint(n < a.Length ? a[n..] : "", b[n..]);
            }
        }

        var digitA = a.Length > 0 ? IndexOf(a[0]) : 0;
        var digitB = b is not null ? IndexOf(b[0]) : Base;

        if (digitB - digitA > 1)
        {
            // 間に 1 文字で表せる値がある
            return Digits[(digitA + digitB + 1) / 2].ToString();
        }

        // 1 桁目が隣り合っている
        if (b is not null && b.Length > 1)
        {
            return b[..1];
        }

        return Digits[digitA] + Midpoint(a.Length > 0 ? a[1..] : "", null);
    }

    private static int IndexOf(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'A' and <= 'Z' => c - 'A' + 10,
        >= 'a' and <= 'z' => c - 'a' + 36,
        _ => -1,
    };

    private static void Validate(string key, string paramName)
    {
        if (!IsValid(key))
        {
            throw new ArgumentException($"並び順のキー '{key}' の形式が正しくありません。", paramName);
        }
    }
}
