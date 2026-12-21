using System.Text;
using KotoList.Core.Models;
using static KotoList.Sync.Tests.SyncTestData;

namespace KotoList.Sync.Tests;

/// <summary>同期フォルダーの読み書き（<see cref="SyncFolder"/>）。一時フォルダーを使う。</summary>
public sealed class SyncFolderTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "KotoList.Sync.Tests", Guid.NewGuid().ToString("N"));
    private readonly SyncFolder folder;

    public SyncFolderTests()
    {
        folder = new SyncFolder(root);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string ListsDirectory => Path.Combine(root, SyncFormat.ListsDirectoryName);

    private string TasksDirectory => Path.Combine(root, SyncFormat.TasksDirectoryName);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PrepareAsync_formatjsonが無ければ作り_あれば確かめる()
    {
        await folder.PrepareAsync(Ct);

        File.ReadAllBytes(Path.Combine(root, SyncFormat.FormatFileName)).ShouldBe(SyncFormat.EncodeFolderInfo());
        await folder.PrepareAsync(Ct);
    }

    [Theory]
    [InlineData("""{ "app": "AppRoulette", "formatVersion": 1 }""", SyncReadErrorKind.NotKotoListFolder)]
    [InlineData("""{ "app": "KotoList", "formatVersion": 2 }""", SyncReadErrorKind.NewerFormatVersion)]
    public async Task PrepareAsync_使えないフォルダーは断り_上書きしない(string json, SyncReadErrorKind kind)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, SyncFormat.FormatFileName);
        File.WriteAllText(path, json);

        (await Should.ThrowAsync<SyncFormatException>(() => folder.PrepareAsync(Ct))).Kind.ShouldBe(kind);
        File.ReadAllText(path).ShouldBe(json);
    }

    [Fact]
    public async Task 書いたリストとタスクを読める()
    {
        var list = List(Id(1), T1);
        var task = Item(Id(101), Id(1), T2);

        await folder.WriteListAsync(list, Me, Ct);
        await folder.WriteTaskAsync(task, Me, Ct);
        var read = await folder.ReadAsync(Ct);

        read.Lists[Id(1)].UpdatedBy.ShouldBe(Me);
        read.Tasks[Id(101)].Task.UpdatedAt.ShouldBe(T2);
        read.UnreadableCount.ShouldBe(0);
    }

    [Fact]
    public async Task 決まった名前に合わないファイルは読まずに飛ばし_読めないファイルはIDを分ける()
    {
        await folder.WriteTaskAsync(Item(Id(101), Id(1), T2), Me, Ct);
        Directory.CreateDirectory(TasksDirectory);
        File.WriteAllText(Path.Combine(TasksDirectory, SyncFormat.IdText(Id(101)) + "-MYPC.json"), "conflict");
        File.WriteAllText(Path.Combine(TasksDirectory, ".tmp-file.json.tmp"), "temporary");
        File.WriteAllText(Path.Combine(TasksDirectory, SyncFormat.FileName(Id(102))), "not json");

        // 中の ID がファイル名と違うものも読めないものとする
        File.WriteAllBytes(
            Path.Combine(TasksDirectory, SyncFormat.FileName(Id(103))),
            SyncFormat.EncodeTask(Item(Id(104), Id(1), T2), Me));

        var read = await folder.ReadAsync(Ct);

        read.Tasks.Keys.ShouldBe([Id(101)]);
        read.UnreadableTaskIds.ShouldBe([Id(102), Id(103)], ignoreOrder: true);
        read.AllTaskIds.Count.ShouldBe(3);
    }

    [Fact]
    public async Task 新しい版のファイルは読めないファイルとして分ける()
    {
        Directory.CreateDirectory(ListsDirectory);
        File.WriteAllText(
            Path.Combine(ListsDirectory, SyncFormat.FileName(Id(1))),
            """{ "formatVersion": 2, "id": "00000000-0000-4000-8000-000000000001", "updatedAt": "2026-12-01T00:00:00.000Z" }""");

        var read = await folder.ReadAsync(Ct);

        read.Lists.ShouldBeEmpty();
        read.UnreadableListIds.ShouldBe([Id(1)]);
    }

    [Fact]
    public async Task 大文字と小文字だけが違う名前のファイルは_新しいほうを読み_その名前で書き換える()
    {
        Directory.CreateDirectory(ListsDirectory);
        var upperName = SyncFormat.IdText(Id(1)).ToUpperInvariant() + ".json";
        File.WriteAllBytes(Path.Combine(ListsDirectory, upperName), SyncFormat.EncodeList(List(Id(1), T2, name: "新しい"), Other));

        var read = await folder.ReadAsync(Ct);
        read.Lists[Id(1)].Name.ShouldBe("新しい");

        await folder.WriteListAsync(List(Id(1), T3, name: "書き換えた"), Me, Ct);
        var names = Directory.GetFiles(ListsDirectory).Select(Path.GetFileName).ToList();
        names.ShouldContain(upperName);
        Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(ListsDirectory, upperName))).ShouldContain("書き換えた");
    }

    [Fact]
    public void IsNewer_大文字と小文字だけが違う2つのファイルの新しいほうを決める()
    {
        SyncMerge.IsNewer(List(Id(1), T2, Other), List(Id(1), T1, Other)).ShouldBeTrue();
        SyncMerge.IsNewer(List(Id(1), T1, Other, deleted: true), List(Id(1), T1, Other)).ShouldBeTrue();
        SyncMerge.IsNewer(List(Id(1), T1, Bigger), List(Id(1), T1, Other)).ShouldBeTrue();
        SyncMerge.IsNewer(List(Id(1), T1, Other), List(Id(1), T1, Other)).ShouldBeFalse();
    }

    [Fact]
    public async Task 消すと読めなくなり_無いファイルを消してもエラーにしない()
    {
        await folder.WriteListAsync(List(Id(1), T1, deleted: true), Me, Ct);
        await folder.ReadAsync(Ct);

        await folder.RemoveListAsync(Id(1), Ct);
        await folder.RemoveTaskAsync(Id(101), Ct);

        (await folder.ReadAsync(Ct)).Lists.ShouldBeEmpty();
    }
}
