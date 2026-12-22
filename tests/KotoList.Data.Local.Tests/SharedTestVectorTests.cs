using System.Text.Json.Nodes;
using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.Core.Services;
using KotoList.Data.Local.Repositories;
using KotoList.TestVectors;
using NSubstitute;

namespace KotoList.Data.Local.Tests;

/// <summary>
/// Apple 版と共通のテストケース（TestVectors フォルダーの JSON）のうち、データベースを使うもの（完了と次の回、スマートリスト）を、
/// Windows 版のコードで確かめる（同期の形式 6 章）。期待値は Windows 版の C# のコードで出したもの。
/// JSON は手で直さず、Apple 版のリポジトリ（shared/test-vectors/）で作り直してコピーする。
/// </summary>
public class SharedTestVectorTests
{
    private const string NextOccurrenceFile = "next-occurrence.json";
    private const string SmartListFile = "smart-lists.json";

    /// <summary>スマートリストと、期待値のキー。</summary>
    private static readonly (string Key, SmartListKind Kind)[] SmartLists =
    [
        ("myDay", SmartListKind.MyDay),
        ("important", SmartListKind.Important),
        ("planned", SmartListKind.Planned),
        ("all", SmartListKind.All),
        ("completed", SmartListKind.Completed),
    ];

    public static TheoryData<string> NextOccurrenceCases => VectorFiles.CaseNames(NextOccurrenceFile);

    public static TheoryData<string> SmartListCases => VectorFiles.CaseNames(SmartListFile);

    // ---- next-occurrence.json：完了と繰り返しの次の回 ----

    [Theory]
    [MemberData(nameof(NextOccurrenceCases))]
    public async Task NextOccurrence_共通ケース_完了にしたタスクと次の回が一致する(string name)
    {
        var c = VectorFiles.Case(NextOccurrenceFile, name);
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        await using var db = await TestDatabase.CreateAsync(clock);
        var sync = await SeedAsync(db, c);
        clock.UtcNow = VectorRecords.ParseTime(VectorRecords.RequiredText(c, "now"));
        clock.Today = VectorRecords.ParseDate(VectorRecords.RequiredText(c, "today"));
        var service = new TaskService(
            new TaskListRepository(db, clock),
            new TaskItemRepository(db, clock),
            new TaskStepRepository(db, clock),
            Substitute.For<IReminderScheduler>(),
            clock);
        var completeId = VectorRecords.RequiredId(c, "completeTaskId");

        var next = await service.SetCompletedAsync(completeId, true, VectorRecords.Flag(c, "staysInPlace"), ct);

        var after = (await sync.ReadAllAsync(ct)).Tasks.ToDictionary(r => r.Task.Id);
        var actual = new JsonObject
        {
            ["completed"] = VectorRecords.ToJson(after[completeId]),
            ["next"] = next is null ? null : VectorRecords.ToJson(after[next.Id].Task, after[next.Id].Steps, withStepIds: false),
        };
        VectorRecords.ShouldMatch(actual, c["expected"]);
    }

    // ---- smart-lists.json：スマートリストとリストの一覧 ----

    [Theory]
    [MemberData(nameof(SmartListCases))]
    public async Task SmartLists_共通ケース_出すタスクと順が一致する(string name)
    {
        var c = VectorFiles.Case(SmartListFile, name);
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        await using var db = await TestDatabase.CreateAsync(clock);
        await SeedAsync(db, c);
        clock.Today = VectorRecords.ParseDate(VectorRecords.RequiredText(c, "today"));
        var items = new TaskItemRepository(db, clock);

        var actual = new JsonObject();
        foreach (var (key, kind) in SmartLists)
        {
            actual[key] = Split(await items.GetSmartListAsync(kind, clock.Today, ct), keepInPlace: kind != SmartListKind.Completed);
        }

        var byList = new JsonObject();
        foreach (var listId in c["lists"]!.AsArray().Select(l => VectorRecords.RequiredId(l!.AsObject(), "id")))
        {
            byList[VectorRecords.Id(listId)] = Split(await items.GetByListAsync(listId, ct), keepInPlace: true);
        }

        actual["lists"] = byList;
        VectorRecords.ShouldMatch(actual, c["expected"]);
    }

    /// <summary>
    /// ケースの lists・tasks を、端末の中に値のまま入れる（同期で受け取ったものと同じ入れ方）。
    /// 入れたあとで読み直し、ケースと同じ中身になったことも確かめる。
    /// </summary>
    private static async Task<SyncRepository> SeedAsync(TestDatabase db, JsonObject c)
    {
        var ct = TestContext.Current.CancellationToken;
        var sync = new SyncRepository(db);
        await sync.ApplyAsync(
            [.. c["lists"]!.AsArray().Select(l => VectorRecords.List(l!))],
            [.. c["tasks"]!.AsArray().Select(t => VectorRecords.Task(t!))],
            ct);

        var seeded = await sync.ReadAllAsync(ct);
        VectorRecords.ShouldMatch(VectorRecords.ToJson(seeded.Lists), c["lists"]);
        VectorRecords.ShouldMatch(VectorRecords.ToJson(seeded.Tasks), c["tasks"]);
        return sync;
    }

    /// <summary>
    /// 読んだタスクを、上の段（未完了と、その場に残している完了済み）と完了済みの段に分ける
    /// （MainViewModel.ReloadTasksAsync と同じ分け方。スマートリストの「完了済み」では、その場に残しているものも完了済みの段）。
    /// </summary>
    private static JsonObject Split(IReadOnlyList<TaskItem> loaded, bool keepInPlace)
    {
        var active = new List<Guid>();
        var completed = new List<Guid>();
        foreach (var item in loaded)
        {
            var stays = item.IsCompleted && keepInPlace && item.StaysInPlace;
            (item.IsCompleted && !stays ? completed : active).Add(item.Id);
        }

        return new JsonObject { ["active"] = VectorRecords.IdsInOrder(active), ["completed"] = VectorRecords.IdsInOrder(completed) };
    }
}
