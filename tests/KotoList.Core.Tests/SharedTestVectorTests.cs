using System.Text;
using System.Text.Json.Nodes;
using KotoList.Core.Abstractions;
using KotoList.Core.Backup;
using KotoList.Core.Domain;
using KotoList.Core.Models;
using KotoList.TestVectors;
using NSubstitute;

namespace KotoList.Core.Tests;

/// <summary>
/// Apple 版と共通のテストケース（TestVectors フォルダーの JSON）を、Windows 版のコードで確かめる
/// （同期の形式 6 章）。期待値は Windows 版の C# のコードで出したものなので、食い違ったときは、
/// まず期待値を出したときの Windows 版（JSON の windowsCommit）からの変更と、環境の違いを調べる。
/// JSON は手で直さず、Apple 版のリポジトリ（shared/test-vectors/）で作り直してコピーする。
/// </summary>
public class SharedTestVectorTests
{
    private const string SortKeyFile = "sort-key.json";
    private const string RecurrenceFile = "recurrence.json";
    private const string DeterministicIdFile = "deterministic-id.json";
    private const string BackupFile = "backup-format.json";

    public static TheoryData<string> SortKeyCases => VectorFiles.CaseNames(SortKeyFile);

    public static TheoryData<string> RecurrenceCases => VectorFiles.CaseNames(RecurrenceFile);

    public static TheoryData<string> DeterministicIdCases => VectorFiles.CaseNames(DeterministicIdFile);

    public static TheoryData<string> BackupCases => VectorFiles.CaseNames(BackupFile);

    // ---- sort-key.json：並び順のキー ----

    [Theory]
    [MemberData(nameof(SortKeyCases))]
    public void SortKey_共通ケース_期待どおりのキーになる(string name)
    {
        var c = VectorFiles.Case(SortKeyFile, name);

        var actual = VectorRecords.RequiredText(c, "op") switch
        {
            "between" => Run(() => SortKeyGenerator.Between(VectorRecords.Text(c, "before"), VectorRecords.Text(c, "after"))),
            "after" => Run(() => SortKeyGenerator.After(VectorRecords.Text(c, "key"))),
            "before" => Run(() => SortKeyGenerator.Before(VectorRecords.Text(c, "key"))),
            "isValid" => new JsonObject { ["result"] = SortKeyGenerator.IsValid(VectorRecords.Text(c, "key")) },
            "reorder" => Run(() => SortKeyGenerator.Reorder(
                [.. c["keys"]!.AsArray().Select(k => k?.GetValue<string>())],
                c["movedIndex"]!.GetValue<int>())),
            var op => throw new InvalidOperationException($"知らない op: {op}"),
        };

        VectorRecords.ShouldMatch(actual, c["expected"]);
    }

    // ---- recurrence.json：繰り返しの次の日付 ----

    [Theory]
    [MemberData(nameof(RecurrenceCases))]
    public void Recurrence_共通ケース_次の日付が一致する(string name)
    {
        var c = VectorFiles.Case(RecurrenceFile, name);
        var rule = VectorRecords.Recurrence(c["rule"])!;
        var current = VectorRecords.ParseDate(VectorRecords.RequiredText(c, "current"));

        var next = RecurrenceCalculator.GetNextDate(rule, current);

        VectorRecords.Date(next).ShouldBe(VectorRecords.RequiredText(c, "expected"));
    }

    // ---- deterministic-id.json：決まった ID ----

    [Theory]
    [MemberData(nameof(DeterministicIdCases))]
    public void DeterministicId_共通ケース_同じIDになる(string name)
    {
        var c = VectorFiles.Case(DeterministicIdFile, name);

        var id = VectorRecords.RequiredText(c, "kind") switch
        {
            "create" => DeterministicId.Create(VectorRecords.RequiredId(c, "namespace"), VectorRecords.RequiredText(c, "text")),
            "nextOccurrence" => DeterministicId.ForNextOccurrence(VectorRecords.RequiredId(c, "taskId")),
            "importedTask" => DeterministicId.ForImportedTask(VectorRecords.RequiredText(c, "source"), VectorRecords.RequiredText(c, "sourceId")),
            "importedList" => DeterministicId.ForImportedList(VectorRecords.RequiredText(c, "source"), VectorRecords.RequiredText(c, "sourceId")),
            var kind => throw new InvalidOperationException($"知らない kind: {kind}"),
        };

        VectorRecords.Id(id).ShouldBe(VectorRecords.RequiredText(c, "expected"));
    }

    // ---- backup-format.json：バックアップのファイルの読み書き ----

    [Theory]
    [MemberData(nameof(BackupCases))]
    public async Task Backup_共通ケース_期待どおりに読み書きする(string name)
    {
        var c = VectorFiles.Case(BackupFile, name);
        switch (VectorRecords.RequiredText(c, "kind"))
        {
            case "write":
                await WriteBackupAsync(c);
                break;
            case "read":
                await ReadBackupAsync(c);
                break;
            case var kind:
                throw new InvalidOperationException($"知らない kind: {kind}");
        }
    }

    /// <summary>
    /// 入力の中身を書き出し、ファイルの中身が期待値と同じかを確かめる。
    /// Windows 版は改行を Environment.NewLine（Windows では CRLF）で書き、期待値は Mac で出したので LF。改行をそろえてから比べる。
    /// </summary>
    private static async Task WriteBackupAsync(JsonObject c)
    {
        var input = c["input"]!.AsObject();
        var exportedAt = VectorRecords.ParseTime(VectorRecords.RequiredText(input, "exportedAt"));
        var snapshot = new BackupSnapshot(
            [.. input["lists"]!.AsArray().Select(l => VectorRecords.List(l!))],
            [.. input["tasks"]!.AsArray().Select(t => VectorRecords.Task(t!).Task)],
            [.. input["steps"]!.AsArray().Select(s => VectorRecords.Step(s!, VectorRecords.RequiredId(s!.AsObject(), "taskId"), default))]);
        var store = Substitute.For<IBackupRepository>();
        store.ReadAllAsync(Arg.Any<CancellationToken>()).Returns(snapshot);
        var clock = new TestClock(exportedAt, DateOnly.FromDateTime(exportedAt.UtcDateTime));
        var service = new BackupService(store, new PassThroughGate(), Substitute.For<IReminderScheduler>(), clock);
        using var stream = new MemoryStream();

        await service.ExportAsync(stream, TestContext.Current.CancellationToken);

        var text = Encoding.UTF8.GetString(stream.ToArray());
        text.ReplaceLineEndings("\n").ShouldBe(VectorRecords.RequiredText(c, "expected").ReplaceLineEndings("\n"));
    }

    /// <summary>入力のファイルの中身を読み、読んだ中身か、読めない理由が期待値と同じかを確かめる。</summary>
    private static async Task ReadBackupAsync(JsonObject c)
    {
        var service = new BackupService(Substitute.For<IBackupRepository>(), new PassThroughGate(), Substitute.For<IReminderScheduler>(), new TestClock());
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(VectorRecords.RequiredText(c, "input")));

        JsonObject actual;
        try
        {
            var file = await service.ReadAsync(stream, TestContext.Current.CancellationToken);
            actual = new JsonObject { ["result"] = Snapshot(file.ExportedAt, file.Snapshot) };
        }
        catch (InvalidBackupException ex)
        {
            actual = new JsonObject { ["error"] = VectorRecords.Camel(ex.Kind.ToString()) };
        }

        VectorRecords.ShouldMatch(actual, c["expected"]);
    }

    /// <summary>バックアップの中身を、記録の形にする（バックアップに無いキーを除き、ステップに taskId を足す）。</summary>
    private static JsonObject Snapshot(DateTimeOffset exportedAt, BackupSnapshot s) => new()
    {
        ["exportedAt"] = VectorRecords.Time(exportedAt),
        ["lists"] = new JsonArray([.. s.Lists.Select(l => (JsonNode)Strip(VectorRecords.ToJson(l), "updatedAt"))]),
        ["tasks"] = new JsonArray([.. s.Tasks.Select(t => (JsonNode)Strip(VectorRecords.ToJson(t), "updatedAt", "staysInPlace"))]),
        ["steps"] = new JsonArray([.. s.Steps.Select(st =>
        {
            var o = VectorRecords.ToJson(st);
            o["taskId"] = VectorRecords.Id(st.TaskId);
            return (JsonNode)o;
        })]),
    };

    private static JsonObject Strip(JsonObject o, params string[] keys)
    {
        foreach (var key in keys.Concat(["updatedBy", "isDeleted", "deletedAt"]))
        {
            o.Remove(key);
        }

        return o;
    }

    /// <summary>結果を result に入れる。ArgumentException なら error を argument にする。</summary>
    private static JsonObject Run(Func<object> action)
    {
        try
        {
            return new JsonObject
            {
                ["result"] = action() switch
                {
                    string s => s,
                    IEnumerable<string> keys => new JsonArray([.. keys.Select(k => (JsonNode)k)]),
                    var other => throw new InvalidOperationException(other.GetType().Name),
                },
            };
        }
        catch (ArgumentException)
        {
            return new JsonObject { ["error"] = "argument" };
        }
    }
}
