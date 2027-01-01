using System.Text;
using System.Text.Json.Nodes;
using KotoList.Core.Abstractions;
using KotoList.Core.Backup;
using KotoList.Core.Models;
using NSubstitute;

namespace KotoList.Core.Tests.Backup;

public class BackupServiceTests
{
    private readonly IBackupRepository store = Substitute.For<IBackupRepository>();
    private readonly IReminderScheduler reminders = Substitute.For<IReminderScheduler>();
    private readonly PassThroughGate gate = new();
    private readonly TestClock clock = new();
    private readonly BackupService service;

    public BackupServiceTests()
    {
        service = new BackupService(store, gate, reminders, clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task 書き出して読み込むと同じ内容に戻る()
    {
        var snapshot = CreateSnapshot();
        store.ReadAllAsync(Arg.Any<CancellationToken>()).Returns(snapshot);

        using var stream = new MemoryStream();
        var exported = await service.ExportAsync(stream, Ct);
        stream.Position = 0;
        var read = await service.ReadAsync(stream, Ct);

        exported.ExportedAt.ShouldBe(clock.UtcNow);
        read.ExportedAt.ShouldBe(clock.UtcNow);
        read.ListCount.ShouldBe(2);
        read.TaskCount.ShouldBe(2);

        var list = read.Snapshot.Lists[0];
        list.Id.ShouldBe(snapshot.Lists[0].Id);
        list.Name.ShouldBe("タスク");
        list.IsDefault.ShouldBeTrue();
        list.CreatedAt.ShouldBe(snapshot.Lists[0].CreatedAt);

        var task = read.Snapshot.Tasks[0];
        var original = snapshot.Tasks[0];
        task.Id.ShouldBe(original.Id);
        task.ListId.ShouldBe(original.ListId);
        task.Title.ShouldBe("牛乳を買う");
        task.Note.ShouldBe("低脂肪");
        task.IsImportant.ShouldBeTrue();
        task.DueDate.ShouldBe(new DateOnly(2026, 12, 11));
        task.ReminderAt.ShouldBe(original.ReminderAt);
        task.Recurrence.ShouldBe(new RecurrenceRule(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday | DaysOfWeek.Friday));
        task.MyDayDate.ShouldBe(clock.Today);
        task.SortKey.ShouldBe("V");
        task.Source.ShouldBe(TaskSources.MicrosoftToDo);
        task.SourceId.ShouldBe("abc");

        read.Snapshot.Lists[1].Source.ShouldBe(TaskSources.MicrosoftToDo);
        read.Snapshot.Lists[1].SourceId.ShouldBe("list-1");
        read.Snapshot.Tasks[1].IsCompleted.ShouldBeTrue();
        read.Snapshot.Tasks[1].CompletedAt.ShouldBe(snapshot.Tasks[1].CompletedAt);
        read.Snapshot.Steps.Single().Title.ShouldBe("店を決める");
    }

    [Fact]
    public async Task 書き出したファイルは読める形式で_列挙は名前で書く()
    {
        store.ReadAllAsync(Arg.Any<CancellationToken>()).Returns(CreateSnapshot());

        using var stream = new MemoryStream();
        await service.ExportAsync(stream, Ct);
        var json = JsonNode.Parse(Encoding.UTF8.GetString(stream.ToArray()))!;

        json["format"]!.GetValue<string>().ShouldBe("kotolist-backup");
        json["version"]!.GetValue<int>().ShouldBe(1);
        json["tasks"]![0]!["recurrence"]!["frequency"]!.GetValue<string>().ShouldBe("Weekly");
        json["tasks"]![0]!["dueDate"]!.GetValue<string>().ShouldBe("2026-12-11");
    }

    [Theory]
    [InlineData("これは JSON ではない", BackupErrorKind.NotBackup)]
    [InlineData("""{"format":"other-app","version":1}""", BackupErrorKind.NotBackup)]
    [InlineData("""{"format":"kotolist-backup","version":99}""", BackupErrorKind.NewerVersion)]
    [InlineData("""{"format":"kotolist-backup","version":1,"lists":[{"id":"00000000-0000-0000-0000-000000000000","name":"A","sortKey":"V"}]}""", BackupErrorKind.Corrupted)]
    [InlineData("""{"format":"kotolist-backup","version":1,"lists":[{"id":"11111111-1111-1111-1111-111111111111","sortKey":"V"}]}""", BackupErrorKind.Corrupted)]
    [InlineData("""{"format":"kotolist-backup","version":1,"tasks":[{"id":"11111111-1111-1111-1111-111111111111","listId":"22222222-2222-2222-2222-222222222222","title":"A","sortKey":"V"}]}""", BackupErrorKind.Corrupted)]
    [InlineData("""{"format":"kotolist-backup","version":1,"lists":[{"id":"11111111-1111-1111-1111-111111111111","name":"A","sortKey":"V"},{"id":"11111111-1111-1111-1111-111111111111","name":"B","sortKey":"W"}]}""", BackupErrorKind.Corrupted)]
    public async Task 読めないファイルは理由を付けて断る(string content, BackupErrorKind expected)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        var ex = await Should.ThrowAsync<InvalidBackupException>(() => service.ReadAsync(stream, Ct));

        ex.Kind.ShouldBe(expected);
    }

    [Fact]
    public async Task 既定のリストが複数あれば最初の1つだけにする()
    {
        const string content = """
            {"format":"kotolist-backup","version":1,"lists":[
              {"id":"11111111-1111-1111-1111-111111111111","name":"A","sortKey":"V","isDefault":true},
              {"id":"22222222-2222-2222-2222-222222222222","name":"B","sortKey":"W","isDefault":true}]}
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        var read = await service.ReadAsync(stream, Ct);

        read.Snapshot.Lists.Select(l => l.IsDefault).ShouldBe([true, false]);
    }

    [Fact]
    public async Task 復元すると置き換えて_これから知らせるリマインダーだけ予約し直す()
    {
        var snapshot = CreateSnapshot();
        var file = new BackupFile(clock.UtcNow, snapshot);

        await service.RestoreAsync(file, Ct);

        await store.Received(1).ReplaceAllAsync(snapshot, Arg.Any<CancellationToken>());
        await reminders.Received(1).RescheduleAllAsync(
            Arg.Is<IEnumerable<TaskItem>>(x => x.SequenceEqual(new[] { snapshot.Tasks[0] })));
    }

    [Fact]
    public async Task 置き換えと通知の予約は_ほかの変更と重ならないようにまとめて行う()
    {
        var inside = new List<bool>();
        store.When(s => s.ReplaceAllAsync(Arg.Any<BackupSnapshot>(), Arg.Any<CancellationToken>())).Do(_ => inside.Add(gate.IsInside));
        reminders.When(r => r.RescheduleAllAsync(Arg.Any<IEnumerable<TaskItem>>())).Do(_ => inside.Add(gate.IsInside));

        await service.RestoreAsync(new BackupFile(clock.UtcNow, CreateSnapshot()), Ct);

        inside.ShouldBe([true, true]);
        gate.Count.ShouldBe(1);
    }

    private BackupSnapshot CreateSnapshot()
    {
        var defaultList = new TaskList { Name = "タスク", SortKey = "V", IsDefault = true, CreatedAt = clock.UtcNow.AddDays(-30) };
        var work = new TaskList { Name = "仕事", SortKey = "W", Emoji = "💼", Source = TaskSources.MicrosoftToDo, SourceId = "list-1" };
        var milk = new TaskItem
        {
            ListId = defaultList.Id,
            Title = "牛乳を買う",
            Note = "低脂肪",
            IsImportant = true,
            DueDate = new DateOnly(2026, 12, 11),
            ReminderAt = clock.UtcNow.AddHours(2),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday | DaysOfWeek.Friday),
            MyDayDate = clock.Today,
            SortKey = "V",
            Source = TaskSources.MicrosoftToDo,
            SourceId = "abc",
        };
        var done = new TaskItem
        {
            ListId = work.Id,
            Title = "報告書",
            IsCompleted = true,
            CompletedAt = clock.UtcNow.AddDays(-1),
            ReminderAt = clock.UtcNow.AddHours(1),
            SortKey = "V",
        };
        var step = new TaskStep { TaskId = milk.Id, Title = "店を決める", SortKey = "V" };
        return new BackupSnapshot([defaultList, work], [milk, done], [step]);
    }

    [Fact]
    public async Task ファイルに書き出す_前からあるファイルを置き換え_一時ファイルを残さない()
    {
        store.ReadAllAsync(Arg.Any<CancellationToken>()).Returns(CreateSnapshot());
        var directory = Directory.CreateTempSubdirectory("kotolist-backup-");
        try
        {
            var path = Path.Combine(directory.FullName, "backup.json");
            await File.WriteAllTextAsync(path, "前のバックアップ", Ct);

            await service.ExportToFileAsync(path, Ct);

            await using (var stream = File.OpenRead(path))
            {
                (await service.ReadAsync(stream, Ct)).TaskCount.ShouldBe(2);
            }

            directory.GetFiles().Select(f => f.Name).ShouldBe(["backup.json"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ファイルに書き出す_読み込めないデータなら失敗し_前からあるファイルは変えない()
    {
        // リストの無いタスク
        store.ReadAllAsync(Arg.Any<CancellationToken>())
            .Returns(new BackupSnapshot([], [new TaskItem { ListId = Guid.NewGuid(), Title = "A", SortKey = "V" }], []));
        var directory = Directory.CreateTempSubdirectory("kotolist-backup-");
        try
        {
            var path = Path.Combine(directory.FullName, "backup.json");
            await File.WriteAllTextAsync(path, "前のバックアップ", Ct);

            (await Should.ThrowAsync<InvalidBackupException>(() => service.ExportToFileAsync(path, Ct)))
                .Kind.ShouldBe(BackupErrorKind.Corrupted);

            (await File.ReadAllTextAsync(path, Ct)).ShouldBe("前のバックアップ");
            directory.GetFiles().Select(f => f.Name).ShouldBe(["backup.json"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
