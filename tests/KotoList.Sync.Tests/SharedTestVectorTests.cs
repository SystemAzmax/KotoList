using System.Text;
using System.Text.Json.Nodes;
using KotoList.TestVectors;

namespace KotoList.Sync.Tests;

/// <summary>
/// Apple 版と共通のテストケースのうち、同期のファイルの読み書き（TestVectors/sync-format.json）を、
/// Windows 版のコードで確かめる（同期の形式 2 章、6 章）。期待値は Windows 版の C# のコードで出したもの。
/// JSON は手で直さず、Apple 版のリポジトリ（shared/test-vectors/）で作り直してコピーする。
/// </summary>
public class SharedTestVectorTests
{
    private const string FormatFile = "sync-format.json";

    public static TheoryData<string> FormatCases => VectorFiles.CaseNames(FormatFile);

    /// <summary>
    /// decode はファイルの中身を読んだ記録か読めない理由を、encode は書いたファイルの中身そのもの（バイト列。改行は LF）を、
    /// fileName・parseTime・parseDate は読んだ値（読めなければ null）を比べる。
    /// </summary>
    [Theory]
    [MemberData(nameof(FormatCases))]
    public void SyncFormat_共通ケース_期待どおりに読み書きする(string name)
    {
        var c = VectorFiles.Case(FormatFile, name);
        var expected = c["expected"];

        switch (VectorRecords.RequiredText(c, "kind"))
        {
            case "decodeFolder":
                VectorRecords.ShouldMatch(Decode(() => new JsonObject { ["formatVersion"] = SyncFormat.DecodeFolderInfo(Input(c)) }), expected);
                break;
            case "decodeList":
                VectorRecords.ShouldMatch(Decode(() => VectorRecords.ToJson(SyncFormat.DecodeList(Input(c)))), expected);
                break;
            case "decodeTask":
                VectorRecords.ShouldMatch(Decode(() => VectorRecords.ToJson(SyncFormat.DecodeTask(Input(c)))), expected);
                break;
            case "encodeFolder":
                Text(SyncFormat.EncodeFolderInfo()).ShouldBe(expected!.GetValue<string>());
                break;
            case "encodeList":
                Text(SyncFormat.EncodeList(VectorRecords.List(c["input"]!), VectorRecords.RequiredId(c, "deviceId")))
                    .ShouldBe(expected!.GetValue<string>());
                break;
            case "encodeTask":
                Text(SyncFormat.EncodeTask(VectorRecords.Task(c["input"]!), VectorRecords.RequiredId(c, "deviceId")))
                    .ShouldBe(expected!.GetValue<string>());
                break;
            case "fileName":
                var id = SyncFormat.IdFromFileName(VectorRecords.RequiredText(c, "input"));
                (id is { } found ? VectorRecords.Id(found) : null).ShouldBe(expected?.GetValue<string>());
                break;
            case "parseTime":
                (SyncTimestamp.TryParse(VectorRecords.RequiredText(c, "input"), out var time) ? SyncTimestamp.Format(time) : null)
                    .ShouldBe(expected?.GetValue<string>());
                break;
            case "parseDate":
                (SyncTimestamp.TryParseDate(VectorRecords.RequiredText(c, "input"), out var date) ? SyncTimestamp.FormatDate(date) : null)
                    .ShouldBe(expected?.GetValue<string>());
                break;
            case var kind:
                throw new InvalidOperationException($"知らない kind: {kind}");
        }
    }

    /// <summary>ケースの input を UTF-8 のバイト列にする。bom が true なら先頭に BOM を付ける。</summary>
    private static byte[] Input(JsonObject c)
    {
        var bytes = Encoding.UTF8.GetBytes(VectorRecords.RequiredText(c, "input"));
        return VectorRecords.Flag(c, "bom") ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes;
    }

    /// <summary>書いたバイト列を文字列にする（BOM があれば文字列に残るので、期待値と比べて分かる）。</summary>
    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    /// <summary>読んだ記録を result に入れる。読めなければ、理由を error に入れる。</summary>
    private static JsonObject Decode(Func<JsonObject> read)
    {
        try
        {
            return new JsonObject { ["result"] = read() };
        }
        catch (SyncFormatException ex)
        {
            return new JsonObject { ["error"] = VectorRecords.Camel(ex.Kind.ToString()) };
        }
    }
}
