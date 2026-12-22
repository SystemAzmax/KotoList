using System.Text;
using KotoList.Core.Models;

namespace KotoList.Sync.Tests;

public class SyncFormatTests
{
    private static readonly Guid DeviceId = Guid.Parse("9d3e0a52-71b4-4f1e-8c55-2c6f0b9a1e37");
    private static readonly Guid OtherDeviceId = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private static readonly DateTimeOffset Created = new(2026, 12, 21, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Updated = new(2026, 12, 21, 3, 10, 0, 123, TimeSpan.Zero);

    // ---- ファイル名 ----

    [Theory]
    [InlineData("0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10.json", true)]
    [InlineData("0193F0A2-6B1C-7E4D-9A43-0E1F7F6D2B10.JSON", true)]
    [InlineData(".0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10.json.abc.tmp", false)]
    [InlineData("0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10-MYPC.json", false)]
    [InlineData("format.json", false)]
    public void IdFromFileName_決まった名前のファイルだけ読む(string name, bool expected)
    {
        (SyncFormat.IdFromFileName(name) is not null).ShouldBe(expected);
    }

    [Fact]
    public void FileName_UUIDは小文字で書く()
    {
        var id = Guid.Parse("0193F0A2-6B1C-7E4D-9A43-0E1F7F6D2B10");

        SyncFormat.FileName(id).ShouldBe("0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10.json");
    }

    // ---- format.json ----

    [Fact]
    public void FolderInfo_書いたものを読める()
    {
        SyncFormat.DecodeFolderInfo(SyncFormat.EncodeFolderInfo()).ShouldBe(1);
    }

    [Theory]
    [InlineData("""{ "app": "AppRoulette", "formatVersion": 1 }""", SyncReadErrorKind.NotKotoListFolder)]
    [InlineData("""{ "app": "KotoList", "formatVersion": 2 }""", SyncReadErrorKind.NewerFormatVersion)]
    [InlineData("""{ "app": "KotoList" }""", SyncReadErrorKind.InvalidFormat)]
    [InlineData("not json", SyncReadErrorKind.InvalidFormat)]
    public void FolderInfo_使えないフォルダーは理由を付けて断る(string json, SyncReadErrorKind kind)
    {
        Should.Throw<SyncFormatException>(() => SyncFormat.DecodeFolderInfo(Bytes(json))).Kind.ShouldBe(kind);
    }

    // ---- リスト ----

    [Fact]
    public void List_書いたものを読める_この端末で変えたものはこの端末のIDを書く()
    {
        var list = new TaskList
        {
            Name = "買い物",
            Emoji = "🛒",
            Color = "#0078D4",
            SortKey = "n",
            Source = "mstodo",
            SourceId = "AAA=",
            CreatedAt = Created,
            UpdatedAt = Updated,
        };

        var read = SyncFormat.DecodeList(SyncFormat.EncodeList(list, DeviceId));

        read.Id.ShouldBe(list.Id);
        read.Name.ShouldBe("買い物");
        read.Emoji.ShouldBe("🛒");
        read.Color.ShouldBe("#0078D4");
        read.SortKey.ShouldBe("n");
        read.IsDefault.ShouldBeFalse();
        read.Source.ShouldBe("mstodo");
        read.SourceId.ShouldBe("AAA=");
        read.CreatedAt.ShouldBe(Created);
        read.UpdatedAt.ShouldBe(Updated);
        read.UpdatedBy.ShouldBe(DeviceId);
        read.IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public void List_ほかの端末が変えたものは_その端末のIDのまま書く()
    {
        var list = new TaskList { Name = "A", SortKey = "n", CreatedAt = Created, UpdatedAt = Updated, UpdatedBy = OtherDeviceId };

        SyncFormat.DecodeList(SyncFormat.EncodeList(list, DeviceId)).UpdatedBy.ShouldBe(OtherDeviceId);
    }

    [Fact]
    public void List_書く内容は_キーの名前の順で_UTF8のBOMなし_改行はLF()
    {
        var list = new TaskList
        {
            Id = Guid.Parse("0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10"),
            Name = "買い物",
            SortKey = "n",
            IsDefault = true,
            CreatedAt = Created,
            UpdatedAt = Updated,
        };

        var text = Encoding.UTF8.GetString(SyncFormat.EncodeList(list, DeviceId));

        text.ShouldBe("""
            {
              "color": null,
              "createdAt": "2026-12-21T03:00:00.000Z",
              "deletedAt": null,
              "emoji": null,
              "formatVersion": 1,
              "id": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10",
              "isDefault": true,
              "name": "買い物",
              "sortKey": "n",
              "source": null,
              "sourceId": null,
              "updatedAt": "2026-12-21T03:10:00.123Z",
              "updatedBy": "9d3e0a52-71b4-4f1e-8c55-2c6f0b9a1e37"
            }

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void List_削除の記録は名前などを書かず_削除した日時で読む()
    {
        var deletedAt = Updated.AddDays(1);
        var list = new TaskList
        {
            Name = "秘密の計画",
            Emoji = "🤫",
            SortKey = "n",
            IsDefault = true,
            CreatedAt = Created,
            UpdatedAt = deletedAt,
            IsDeleted = true,
            DeletedAt = deletedAt,
        };

        var data = SyncFormat.EncodeList(list, DeviceId);
        var read = SyncFormat.DecodeList(data);

        Encoding.UTF8.GetString(data).ShouldNotContain("秘密");
        read.IsDeleted.ShouldBeTrue();
        read.DeletedAt.ShouldBe(deletedAt);
        read.UpdatedAt.ShouldBe(deletedAt);
        read.Name.ShouldBe("");
        read.IsDefault.ShouldBeFalse();
    }

    [Fact]
    public void List_キーの大文字小文字とBOMと大文字のUUIDと知らないキーがあっても読む()
    {
        var json = "\uFEFF" + """
            { "FormatVersion": 1, "ID": "0193F0A2-6B1C-7E4D-9A43-0E1F7F6D2B10", "Name": "  仕事  ",
              "UpdatedAt": "2026-12-21T12:10:00.1234567+09:00", "future": [1, 2] }
            """;

        var read = SyncFormat.DecodeList(Bytes(json));

        read.Id.ShouldBe(Guid.Parse("0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10"));
        read.Name.ShouldBe("仕事");
        read.UpdatedAt.ShouldBe(Updated);
        read.CreatedAt.ShouldBe(Updated); // createdAt が無ければ updatedAt
        read.UpdatedBy.ShouldBeNull();
        read.SortKey.ShouldBe("");
    }

    [Theory]
    [InlineData("""{ "formatVersion": 1, "updatedAt": "2026-12-21T03:10:00.000Z" }""")]
    [InlineData("""{ "formatVersion": 1, "id": "xyz", "updatedAt": "2026-12-21T03:10:00.000Z" }""")]
    [InlineData("""{ "formatVersion": 1, "id": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10" }""")]
    [InlineData("""{ "formatVersion": 1, "id": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10", "updatedAt": "昨日" }""")]
    [InlineData("""{ "formatVersion": 0, "id": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10", "updatedAt": "2026-12-21T03:10:00.000Z" }""")]
    [InlineData("""[1, 2, 3]""")]
    public void List_必要な値が読めないファイルは読めない(string json)
    {
        Should.Throw<SyncFormatException>(() => SyncFormat.DecodeList(Bytes(json))).Kind.ShouldBe(SyncReadErrorKind.InvalidFormat);
    }

    [Fact]
    public void List_新しい版のファイルは読まない()
    {
        var json = """{ "formatVersion": 2, "id": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10", "updatedAt": "2026-12-21T03:10:00.000Z" }""";

        Should.Throw<SyncFormatException>(() => SyncFormat.DecodeList(Bytes(json))).Kind.ShouldBe(SyncReadErrorKind.NewerFormatVersion);
    }

    // ---- タスク ----

    [Fact]
    public void Task_書いたものを読める_ステップも入る()
    {
        var task = new TaskItem
        {
            ListId = Guid.NewGuid(),
            Title = "牛乳を買う",
            Note = "低脂肪\n2 本",
            IsCompleted = true,
            CompletedAt = Updated,
            StaysInPlace = true,
            IsImportant = true,
            DueDate = new DateOnly(2026, 12, 22),
            ReminderAt = new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero),
            Recurrence = new RecurrenceRule(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday | DaysOfWeek.Friday),
            MyDayDate = new DateOnly(2026, 12, 21),
            SortKey = "n",
            Source = "mstodo",
            SourceId = "BBB=",
            CreatedAt = Created,
            UpdatedAt = Updated,
        };
        var step1 = new TaskStep { TaskId = task.Id, Title = "店を決める", IsCompleted = true, SortKey = "n", CreatedAt = Created };
        var step2 = new TaskStep { TaskId = task.Id, Title = "財布", SortKey = "o", CreatedAt = Created };
        var deletedStep = new TaskStep { TaskId = task.Id, Title = "消した", SortKey = "p", IsDeleted = true };

        var read = SyncFormat.DecodeTask(SyncFormat.EncodeTask(new SyncTaskRecord(task, [step2, deletedStep, step1]), DeviceId));

        var t = read.Task;
        t.Id.ShouldBe(task.Id);
        t.ListId.ShouldBe(task.ListId);
        t.Title.ShouldBe("牛乳を買う");
        t.Note.ShouldBe("低脂肪\n2 本");
        t.IsCompleted.ShouldBeTrue();
        t.CompletedAt.ShouldBe(Updated);
        t.StaysInPlace.ShouldBeTrue();
        t.IsImportant.ShouldBeTrue();
        t.DueDate.ShouldBe(new DateOnly(2026, 12, 22));
        t.ReminderAt.ShouldBe(task.ReminderAt);
        t.Recurrence.ShouldBe(task.Recurrence);
        t.MyDayDate.ShouldBe(new DateOnly(2026, 12, 21));
        t.SortKey.ShouldBe("n");
        t.Source.ShouldBe("mstodo");
        t.SourceId.ShouldBe("BBB=");
        t.CreatedAt.ShouldBe(Created);
        t.UpdatedAt.ShouldBe(Updated);
        t.UpdatedBy.ShouldBe(DeviceId);

        read.Steps.Select(s => s.Title).ShouldBe(["店を決める", "財布"]); // 並び順のキーの順。論理削除したものは書かない
        read.Steps[0].Id.ShouldBe(step1.Id);
        read.Steps[0].TaskId.ShouldBe(task.Id);
        read.Steps[0].IsCompleted.ShouldBeTrue();
        read.Steps[0].CreatedAt.ShouldBe(Created);
        read.Steps[0].UpdatedAt.ShouldBe(Updated);
    }

    [Fact]
    public void Task_同じ内容なら同じバイト列になる()
    {
        var task = new TaskItem { ListId = Guid.NewGuid(), Title = "A", SortKey = "n", CreatedAt = Created, UpdatedAt = Updated };
        var steps = new[]
        {
            new TaskStep { TaskId = task.Id, Title = "1", SortKey = "n", CreatedAt = Created },
            new TaskStep { TaskId = task.Id, Title = "2", SortKey = "o", CreatedAt = Created },
        };

        var a = SyncFormat.EncodeTask(new SyncTaskRecord(task, steps), DeviceId);
        var b = SyncFormat.EncodeTask(new SyncTaskRecord(task, steps.Reverse().ToList()), DeviceId);

        a.ShouldBe(b);
    }

    [Fact]
    public void Task_削除の記録は本文とステップを書かない()
    {
        var deletedAt = Updated.AddDays(1);
        var task = new TaskItem
        {
            ListId = Guid.NewGuid(),
            Title = "誰にも言えない",
            Note = "メモ",
            DueDate = new DateOnly(2026, 12, 22),
            SortKey = "n",
            CreatedAt = Created,
            UpdatedAt = deletedAt,
            IsDeleted = true,
            DeletedAt = deletedAt,
        };
        var step = new TaskStep { TaskId = task.Id, Title = "ないしょ", SortKey = "n" };

        var data = SyncFormat.EncodeTask(new SyncTaskRecord(task, [step]), DeviceId);
        var read = SyncFormat.DecodeTask(data);

        var text = Encoding.UTF8.GetString(data);
        text.ShouldNotContain("誰にも");
        text.ShouldNotContain("メモ");
        text.ShouldNotContain("ないしょ");
        read.Task.IsDeleted.ShouldBeTrue();
        read.Task.DeletedAt.ShouldBe(deletedAt);
        read.Task.UpdatedAt.ShouldBe(deletedAt);
        read.Task.ListId.ShouldBe(task.ListId);
        read.Task.Title.ShouldBe("");
        read.Task.DueDate.ShouldBeNull();
        read.Steps.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(""", "isCompleted": true""", false)] // キーが無い（この版より前に書いたファイル）
    [InlineData(""", "isCompleted": true, "staysInPlace": true""", true)]
    [InlineData(""", "isCompleted": false, "staysInPlace": true""", false)] // 完了していなければ残さない
    public void Task_その場に残しているかは_完了しているときだけ読む(string keys, bool expected)
    {
        var json = $$"""{ "formatVersion": 1, "id": "0193f0a3-1a2b-7c3d-8e4f-5a6b7c8d9e0f", "listId": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10", "updatedAt": "2026-12-21T03:10:00.000Z"{{keys}} }""";

        SyncFormat.DecodeTask(Bytes(json)).Task.StaysInPlace.ShouldBe(expected);
    }

    [Fact]
    public void Task_完了していないタスクと削除の記録には_その場に残す印を書かない()
    {
        var open = new TaskItem { ListId = Guid.NewGuid(), Title = "A", SortKey = "n", StaysInPlace = true, CreatedAt = Created, UpdatedAt = Updated };
        var deleted = new TaskItem
        {
            ListId = Guid.NewGuid(),
            Title = "B",
            SortKey = "n",
            IsCompleted = true,
            StaysInPlace = true,
            CreatedAt = Created,
            UpdatedAt = Updated,
            IsDeleted = true,
            DeletedAt = Updated,
        };

        Encoding.UTF8.GetString(SyncFormat.EncodeTask(new SyncTaskRecord(open, []), DeviceId)).ShouldContain("\"staysInPlace\": false");
        Encoding.UTF8.GetString(SyncFormat.EncodeTask(new SyncTaskRecord(deleted, []), DeviceId)).ShouldContain("\"staysInPlace\": false");
    }

    [Fact]
    public void Task_listIdが無いファイルは読めない()
    {
        var json = """{ "formatVersion": 1, "id": "0193f0a3-1a2b-7c3d-8e4f-5a6b7c8d9e0f", "updatedAt": "2026-12-21T03:10:00.000Z" }""";

        Should.Throw<SyncFormatException>(() => SyncFormat.DecodeTask(Bytes(json))).Kind.ShouldBe(SyncReadErrorKind.InvalidFormat);
    }

    [Fact]
    public void Task_読めない値は無いものとして読み_ファイルは読めないものにしない()
    {
        var json = """
            {
              "formatVersion": 1.7,
              "id": "0193f0a3-1a2b-7c3d-8e4f-5a6b7c8d9e0f",
              "listId": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10",
              "updatedAt": "2026-12-21T03:10:00Z",
              "dueDate": "12/22/2026",
              "myDayDate": 20261221,
              "reminderAt": "あした",
              "completedAt": "2026-13-01T00:00:00Z",
              "isImportant": 1,
              "recurrence": { "frequency": "fortnightly", "interval": 2 },
              "steps": [
                { "id": "bad", "title": "飛ばす" },
                { "title": "ID なし" },
                { "id": "0193f0a3-5c6d-7e8f-9a0b-1c2d3e4f5a6b", "title": " 先 ", "sortKey": "n" },
                { "id": "0193F0A3-5C6D-7E8F-9A0B-1C2D3E4F5A6B", "title": "後", "sortKey": "o" },
                "文字"
              ]
            }
            """;

        var read = SyncFormat.DecodeTask(Bytes(json));

        read.Task.Title.ShouldBe("");
        read.Task.DueDate.ShouldBeNull();
        read.Task.MyDayDate.ShouldBeNull();
        read.Task.ReminderAt.ShouldBeNull();
        read.Task.CompletedAt.ShouldBeNull();
        read.Task.IsImportant.ShouldBeFalse();
        read.Task.Recurrence.ShouldBeNull();
        read.Steps.Count.ShouldBe(1);
        read.Steps[0].Title.ShouldBe("先");
        read.Steps[0].CreatedAt.ShouldBe(read.Task.CreatedAt); // createdAt が無ければタスクの作成日時
    }

    [Fact]
    public void Task_繰り返しの間隔と曜日の読み方()
    {
        var json = """
            {
              "formatVersion": 1, "id": "0193f0a3-1a2b-7c3d-8e4f-5a6b7c8d9e0f", "listId": "0193f0a2-6b1c-7e4d-9a43-0e1f7f6d2b10",
              "updatedAt": "2026-12-21T03:10:00Z",
              "recurrence": { "frequency": "Weekly", "interval": 0, "daysOfWeek": ["SUNDAY", "funday", 3, "saturday"] }
            }
            """;

        SyncFormat.DecodeTask(Bytes(json)).Task.Recurrence
            .ShouldBe(new RecurrenceRule(RecurrenceFrequency.Weekly, 1, DaysOfWeek.Weekend));
    }

    [Fact]
    public void ComparableUpdatedAt_削除の記録は削除した日時で_ミリ秒まで()
    {
        var list = new TaskList { UpdatedAt = Updated.AddTicks(5) };
        var deleted = new TaskList { UpdatedAt = Updated.AddDays(2), IsDeleted = true, DeletedAt = Updated.AddDays(1) };

        SyncFormat.ComparableUpdatedAt(list).ShouldBe(Updated);
        SyncFormat.ComparableUpdatedAt(deleted).ShouldBe(Updated.AddDays(1));
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
}
