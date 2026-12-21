using System.Text.Json;

namespace KotoList.Sync;

/// <summary>
/// JSON のオブジェクトを、キーの大文字・小文字を区別せずに読む（同期の形式 2.7、2.8）。
/// 値が null のキーは、無いものとして扱う。元の <see cref="JsonDocument"/> を破棄する前に読み終えること。
/// かんたんルーレットの <c>SyncJsonObject</c> を元にした。
/// </summary>
internal sealed class SyncJsonObject
{
    private readonly Dictionary<string, JsonElement> values;

    private SyncJsonObject(Dictionary<string, JsonElement> values)
    {
        this.values = values;
    }

    /// <summary>
    /// JSON の値がオブジェクトなら、読み取り用のオブジェクトを作る。
    /// 大文字・小文字だけが違うキーが 2 つあれば、先のものを使う。
    /// </summary>
    /// <returns>オブジェクトでなければ null。</returns>
    public static SyncJsonObject? From(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            values.TryAdd(property.Name.ToLowerInvariant(), property.Value);
        }

        return new SyncJsonObject(values);
    }

    /// <summary>文字列の値。文字列でなければ null。</summary>
    public string? GetString(string key) =>
        TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>数の値を、小さいほうの整数に丸めて返す。数でなければ null（真偽値は数として読まない）。</summary>
    public double? GetFlooredNumber(string key)
    {
        if (!TryGetValue(key, out var value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetDouble(out var number)
            || !double.IsFinite(number))
        {
            return null;
        }

        return Math.Floor(number);
    }

    /// <summary>真偽値。真偽値でなければ null（数の 1 などは真偽値として読まない）。</summary>
    public bool? GetBoolean(string key)
    {
        if (!TryGetValue(key, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    /// <summary>オブジェクトの値。オブジェクトでなければ null。</summary>
    public SyncJsonObject? GetObject(string key) =>
        TryGetValue(key, out var value) ? From(value) : null;

    /// <summary>配列の要素。配列でなければ空。</summary>
    public IEnumerable<JsonElement> GetArray(string key) =>
        TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];

    /// <summary>UUID の値。無い・null なら null。</summary>
    /// <exception cref="SyncFormatException">文字列だが UUID として読めない場合。</exception>
    public Guid? GetOptionalGuid(string key)
    {
        var text = GetString(key);
        if (text is null)
        {
            return null;
        }

        return SyncFormat.TryParseGuid(text.Trim(), out var id)
            ? id
            : throw Invalid($"{key} が UUID として読めない");
    }

    /// <summary>必ずある UUID の値。</summary>
    /// <exception cref="SyncFormatException">無い、または読めない場合。</exception>
    public Guid GetRequiredGuid(string key) =>
        GetOptionalGuid(key) ?? throw Invalid($"{key} が無い");

    /// <summary>日時の値。無い・null なら null。</summary>
    /// <exception cref="SyncFormatException">文字列だが日時として読めない場合。</exception>
    public DateTimeOffset? GetOptionalTime(string key)
    {
        var text = GetString(key);
        if (text is null)
        {
            return null;
        }

        return SyncTimestamp.TryParse(text, out var time)
            ? time
            : throw Invalid($"{key} が日時として読めない");
    }

    /// <summary>必ずある日時の値。</summary>
    /// <exception cref="SyncFormatException">無い、または読めない場合。</exception>
    public DateTimeOffset GetRequiredTime(string key) =>
        GetOptionalTime(key) ?? throw Invalid($"{key} が無い");

    /// <summary>日時の値。無い・読めないときは null（ファイルを読めないものにはしない値に使う）。</summary>
    public DateTimeOffset? GetLenientTime(string key) =>
        SyncTimestamp.TryParse(GetString(key), out var time) ? time : null;

    /// <summary>日付（<c>yyyy-MM-dd</c>）の値。無い・読めないときは null。</summary>
    public DateOnly? GetLenientDate(string key) =>
        SyncTimestamp.TryParseDate(GetString(key), out var date) ? date : null;

    private static SyncFormatException Invalid(string message) =>
        new(SyncReadErrorKind.InvalidFormat, message);

    private bool TryGetValue(string key, out JsonElement value) =>
        values.TryGetValue(key.ToLowerInvariant(), out value) && value.ValueKind != JsonValueKind.Null;
}
