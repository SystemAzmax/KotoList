using System.Text.Json.Nodes;
using KotoList.Core.Models;
using KotoList.TestVectors;

namespace KotoList.Sync.Tests;

/// <summary>
/// Apple 版と共通のテストケースのうち、同期の合わせ方（TestVectors/sync-merge.json）を、
/// Windows 版の <see cref="SyncMerge"/> で確かめる（同期の形式 3 章、6 章）。期待値は Windows 版の C# のコードで出したもの。
/// 記録の updatedBy が無いものは null として渡す（端末の中のものは「この端末で変えたもの」、
/// 同期フォルダーのものは <see cref="SyncMerge"/> が空の文字列として比べる）。
/// JSON は手で直さず、Apple 版のリポジトリ（shared/test-vectors/）で作り直してコピーする。
/// </summary>
public class SyncMergeVectorTests
{
    private const string MergeFile = "sync-merge.json";

    public static TheoryData<string> MergeCases => VectorFiles.CaseNames(MergeFile);

    [Theory]
    [MemberData(nameof(MergeCases))]
    public void SyncMerge_共通ケース_期待どおりに合わせる(string name)
    {
        var c = VectorFiles.Case(MergeFile, name);

        switch (VectorRecords.RequiredText(c, "kind"))
        {
            case "merge":
                VectorRecords.ShouldMatch(Merge(c), c["expected"]);
                break;
            case "hasUserData":
                SyncMerge.HasUserData(Lists(c["lists"]), Tasks(c["tasks"])).ShouldBe(c["expected"]!.GetValue<bool>());
                break;
            case var kind:
                throw new InvalidOperationException($"知らない kind: {kind}");
        }
    }

    private static JsonObject Merge(JsonObject c)
    {
        var local = c["local"]!.AsObject();
        var remote = c["remote"]!.AsObject();
        var bookkeeping = c["bookkeeping"]!.AsObject();

        var result = SyncMerge.Merge(
            new SyncSnapshot(Lists(local["lists"]), Tasks(local["tasks"])),
            new SyncRemoteData(
                Lists(remote["lists"]),
                VectorRecords.IdList(remote["unreadableListIds"]),
                Tasks(remote["tasks"]),
                VectorRecords.IdList(remote["unreadableTaskIds"])),
            new SyncBookkeeping
            {
                SeenListIds = [.. VectorRecords.IdList(bookkeeping["seenListIds"])],
                SeenTaskIds = [.. VectorRecords.IdList(bookkeeping["seenTaskIds"])],
                PendingListIds = [.. VectorRecords.IdList(bookkeeping["pendingListIds"])],
                PendingTaskIds = [.. VectorRecords.IdList(bookkeeping["pendingTaskIds"])],
            },
            VectorRecords.RequiredId(c, "deviceId"),
            VectorRecords.ParseTime(VectorRecords.RequiredText(c, "now")),
            VectorRecords.Text(c, "startMode") is { } mode ? Enum.Parse<SyncStartMode>(mode, ignoreCase: true) : null,
            VectorRecords.Text(c, "pendingDecision") is { } decision ? Enum.Parse<SyncPendingDecision>(decision, ignoreCase: true) : null);

        return new JsonObject
        {
            ["listsToApply"] = VectorRecords.ToJson(result.ListsToApply),
            ["tasksToApply"] = VectorRecords.ToJson(result.TasksToApply),
            ["listsToPurge"] = VectorRecords.Ids(result.ListsToPurge),
            ["tasksToPurge"] = VectorRecords.Ids(result.TasksToPurge),
            ["listWrites"] = VectorRecords.ToJson(result.ListWrites),
            ["taskWrites"] = VectorRecords.ToJson(result.TaskWrites),
            ["listRemovals"] = VectorRecords.Ids(result.ListRemovals),
            ["taskRemovals"] = VectorRecords.Ids(result.TaskRemovals),
            ["bookkeeping"] = new JsonObject
            {
                ["seenListIds"] = VectorRecords.Ids(result.Bookkeeping.SeenListIds),
                ["seenTaskIds"] = VectorRecords.Ids(result.Bookkeeping.SeenTaskIds),
                ["pendingListIds"] = VectorRecords.Ids(result.Bookkeeping.PendingListIds),
                ["pendingTaskIds"] = VectorRecords.Ids(result.Bookkeeping.PendingTaskIds),
            },
            ["pending"] = result.Pending is { } p
                ? new JsonObject
                {
                    ["listCount"] = p.ListCount,
                    ["taskCount"] = p.TaskCount,
                    ["groups"] = new JsonArray([.. p.Groups.Select(g => (JsonNode)new JsonObject
                    {
                        ["listName"] = g.ListName,
                        ["isListPending"] = g.IsListPending,
                        ["taskCount"] = g.TaskCount,
                    })]),
                }
                : null,
            ["changesLocalData"] = result.ChangesLocalData,
        };
    }

    private static List<TaskList> Lists(JsonNode? node) => [.. node!.AsArray().Select(l => VectorRecords.List(l!))];

    private static List<SyncTaskRecord> Tasks(JsonNode? node) => [.. node!.AsArray().Select(t => VectorRecords.Task(t!))];
}
