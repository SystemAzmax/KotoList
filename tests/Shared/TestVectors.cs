using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using KotoList.Core.Models;

// Apple 版と共通のテストケース（各テストのプロジェクトの TestVectors/*.json）を読む道具。
// KotoList.Core.Tests・KotoList.Data.Local.Tests・KotoList.Sync.Tests から、このファイルをリンクして使う。
// JSON のもとは Apple 版のリポジトリの shared/test-vectors/ で、記録の形は同じリポジトリの shared/README.md に書いてある。
namespace KotoList.TestVectors;

/// <summary>テストケースのファイルを読み、ケースを名前で取り出す。</summary>
internal static class VectorFiles
{
    /// <summary>ファイル名ごとの、ケースの名前とケースの JSON の文字列（ケースはテストのたびに読み直して、別々のオブジェクトにする）。</summary>
    private static readonly ConcurrentDictionary<string, Lazy<IReadOnlyDictionary<string, string>>> Files = new();

    /// <summary>ファイルにあるケースの名前（ファイルに書いてある順）。</summary>
    public static TheoryData<string> CaseNames(string fileName)
    {
        var data = new TheoryData<string>();
        foreach (var name in Load(fileName).Keys)
        {
            data.Add(name);
        }

        return data;
    }

    /// <summary>名前でケースを取り出す。</summary>
    public static JsonObject Case(string fileName, string name) =>
        JsonNode.Parse(Load(fileName)[name])!.AsObject();

    private static IReadOnlyDictionary<string, string> Load(string fileName) =>
        Files.GetOrAdd(fileName, f => new Lazy<IReadOnlyDictionary<string, string>>(() => Read(f))).Value;

    private static IReadOnlyDictionary<string, string> Read(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestVectors", fileName);
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        if (root["version"]?.GetValue<int>() != 1)
        {
            throw new InvalidOperationException($"{fileName}: 知らない版のファイル");
        }

        // 名前の順を保つため、Dictionary ではなく、足した順に返す OrderedDictionary を使う
        var cases = new OrderedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in root["cases"]!.AsArray())
        {
            var name = c!["name"]!.GetValue<string>();
            if (!cases.TryAdd(name, c.ToJsonString()))
            {
                throw new InvalidOperationException($"{fileName}: ケースの名前が重なっている: {name}");
            }
        }

        return cases;
    }
}

/// <summary>
/// リスト・タスク・ステップと、共通の「記録」の形（JSON）を行き来する（shared/README.md の「記録の形」）。
/// null・false・空の配列のキーは書かない（無ければ null・false・空）。日時は UTC でミリ秒まで、日付は yyyy-MM-dd、UUID は小文字。
/// </summary>
internal static class VectorRecords
{
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>曜日の名前（日曜日から順。<see cref="DaysOfWeek"/> のビットの順）。</summary>
    private static readonly string[] DayNames = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

    /// <summary>比べるときの書き方。</summary>
    private static readonly JsonSerializerOptions CompareOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ---- 値 ----

    /// <summary>日時を記録の書き方にする（UTC、ミリ秒より下は切り捨て）。</summary>
    public static string Time(DateTimeOffset value) =>
        DateTimeOffset.FromUnixTimeMilliseconds(value.ToUnixTimeMilliseconds()).UtcDateTime
            .ToString(TimeFormat, CultureInfo.InvariantCulture);

    public static DateTimeOffset ParseTime(string text) =>
        DateTimeOffset.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public static string Date(DateOnly value) => value.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, DateFormat, CultureInfo.InvariantCulture);

    /// <summary>UUID を小文字の文字列にする。</summary>
    public static string Id(Guid id) => id.ToString("D");

    /// <summary>ID の配列（小文字の文字列の順）。</summary>
    public static JsonArray Ids(IEnumerable<Guid> ids) =>
        [.. ids.Select(Id).Order(StringComparer.Ordinal).Select(s => (JsonNode)s)];

    /// <summary>ID の配列（与えた順のまま）。</summary>
    public static JsonArray IdsInOrder(IEnumerable<Guid> ids) => [.. ids.Select(id => (JsonNode)Id(id))];

    /// <summary>キーの文字列。無いか null なら null。</summary>
    public static string? Text(JsonObject o, string key) => o[key]?.GetValue<string>();

    public static string RequiredText(JsonObject o, string key) =>
        Text(o, key) ?? throw new InvalidOperationException($"{key} が無い");

    public static Guid RequiredId(JsonObject o, string key) => Guid.Parse(RequiredText(o, key));

    public static IEnumerable<Guid> IdList(JsonNode? node) =>
        node?.AsArray().Select(n => Guid.Parse(n!.GetValue<string>())) ?? [];

    /// <summary>キーの真偽。無ければ false。</summary>
    public static bool Flag(JsonObject o, string key) => o[key]?.GetValue<bool>() ?? false;

    private static DateTimeOffset? OptionalTime(JsonObject o, string key) => Text(o, key) is { } t ? ParseTime(t) : null;

    private static DateOnly? OptionalDate(JsonObject o, string key) => Text(o, key) is { } t ? ParseDate(t) : null;

    private static Guid? OptionalId(JsonObject o, string key) => Text(o, key) is { } t ? Guid.Parse(t) : null;

    // ---- 記録の形からモデルへ ----

    public static TaskList List(JsonNode node)
    {
        var o = node.AsObject();
        var list = new TaskList
        {
            Id = RequiredId(o, "id"),
            Name = RequiredText(o, "name"),
            Emoji = Text(o, "emoji"),
            Color = Text(o, "color"),
            SortKey = RequiredText(o, "sortKey"),
            IsDefault = Flag(o, "isDefault"),
            Source = Text(o, "source"),
            SourceId = Text(o, "sourceId"),
        };
        ReadCommon(o, list);
        return list;
    }

    /// <summary>タスクとステップ。ステップの更新日時はタスクの更新日時とみなす。</summary>
    public static SyncTaskRecord Task(JsonNode node)
    {
        var o = node.AsObject();
        var task = new TaskItem
        {
            Id = RequiredId(o, "id"),
            ListId = RequiredId(o, "listId"),
            Title = RequiredText(o, "title"),
            Note = Text(o, "note"),
            IsCompleted = Flag(o, "isCompleted"),
            CompletedAt = OptionalTime(o, "completedAt"),
            StaysInPlace = Flag(o, "staysInPlace"),
            IsImportant = Flag(o, "isImportant"),
            DueDate = OptionalDate(o, "dueDate"),
            ReminderAt = OptionalTime(o, "reminderAt"),
            Recurrence = Recurrence(o["recurrence"]),
            MyDayDate = OptionalDate(o, "myDayDate"),
            SortKey = RequiredText(o, "sortKey"),
            Source = Text(o, "source"),
            SourceId = Text(o, "sourceId"),
        };
        ReadCommon(o, task);
        var steps = o["steps"]?.AsArray().Select(s => Step(s!, task.Id, task.UpdatedAt)).ToList() ?? [];
        return new SyncTaskRecord(task, steps);
    }

    public static TaskStep Step(JsonNode node, Guid taskId, DateTimeOffset updatedAt)
    {
        var o = node.AsObject();
        return new TaskStep
        {
            Id = RequiredId(o, "id"),
            TaskId = taskId,
            Title = RequiredText(o, "title"),
            IsCompleted = Flag(o, "isCompleted"),
            SortKey = RequiredText(o, "sortKey"),
            CreatedAt = ParseTime(RequiredText(o, "createdAt")),
            UpdatedAt = updatedAt,
        };
    }

    public static RecurrenceRule? Recurrence(JsonNode? node)
    {
        if (node is not JsonObject o)
        {
            return null;
        }

        var days = DaysOfWeek.None;
        foreach (var day in o["daysOfWeek"]?.AsArray() ?? [])
        {
            var index = Array.IndexOf(DayNames, day!.GetValue<string>());
            days |= index >= 0 ? (DaysOfWeek)(1 << index) : throw new InvalidOperationException($"知らない曜日: {day}");
        }

        return new RecurrenceRule(
            Enum.Parse<RecurrenceFrequency>(RequiredText(o, "frequency"), ignoreCase: true),
            o["interval"]!.GetValue<int>(),
            days);
    }

    private static void ReadCommon(JsonObject o, SyncEntity e)
    {
        // 作成日時と更新日時は、バックアップの記録には無いことがある
        e.CreatedAt = OptionalTime(o, "createdAt") ?? default;
        e.UpdatedAt = OptionalTime(o, "updatedAt") ?? default;
        e.UpdatedBy = OptionalId(o, "updatedBy");
        e.IsDeleted = Flag(o, "isDeleted");
        e.DeletedAt = OptionalTime(o, "deletedAt");
    }

    // ---- モデルから記録の形へ ----

    public static JsonObject ToJson(TaskList l)
    {
        var o = new JsonObject { ["id"] = Id(l.Id), ["name"] = l.Name };
        Put(o, "emoji", l.Emoji);
        Put(o, "color", l.Color);
        o["sortKey"] = l.SortKey;
        PutFlag(o, "isDefault", l.IsDefault);
        Put(o, "source", l.Source);
        Put(o, "sourceId", l.SourceId);
        WriteCommon(o, l);
        return o;
    }

    public static JsonObject ToJson(SyncTaskRecord r) => ToJson(r.Task, r.Steps);

    public static JsonObject ToJson(TaskItem t, IEnumerable<TaskStep>? steps = null, bool withStepIds = true)
    {
        var o = new JsonObject { ["id"] = Id(t.Id), ["listId"] = Id(t.ListId), ["title"] = t.Title };
        Put(o, "note", t.Note);
        PutFlag(o, "isCompleted", t.IsCompleted);
        Put(o, "completedAt", t.CompletedAt is { } c ? Time(c) : null);
        PutFlag(o, "staysInPlace", t.StaysInPlace);
        PutFlag(o, "isImportant", t.IsImportant);
        Put(o, "dueDate", t.DueDate is { } d ? Date(d) : null);
        Put(o, "reminderAt", t.ReminderAt is { } r ? Time(r) : null);
        if (ToJson(t.Recurrence) is { } rec)
        {
            o["recurrence"] = rec;
        }

        Put(o, "myDayDate", t.MyDayDate is { } m ? Date(m) : null);
        o["sortKey"] = t.SortKey;
        Put(o, "source", t.Source);
        Put(o, "sourceId", t.SourceId);
        WriteCommon(o, t);
        var list = (steps ?? [])
            .OrderBy(s => s.SortKey, StringComparer.Ordinal)
            .ThenBy(s => Id(s.Id), StringComparer.Ordinal)
            .Select(s => (JsonNode)ToJson(s, withStepIds))
            .ToList();
        if (list.Count > 0)
        {
            o["steps"] = new JsonArray([.. list]);
        }

        return o;
    }

    public static JsonObject ToJson(TaskStep s, bool withId = true)
    {
        var o = new JsonObject();
        if (withId)
        {
            o["id"] = Id(s.Id);
        }

        o["title"] = s.Title;
        PutFlag(o, "isCompleted", s.IsCompleted);
        o["sortKey"] = s.SortKey;
        o["createdAt"] = Time(s.CreatedAt);
        return o;
    }

    public static JsonObject? ToJson(RecurrenceRule? rule)
    {
        if (rule is null)
        {
            return null;
        }

        var days = new JsonArray();
        for (var i = 0; i < DayNames.Length; i++)
        {
            if (((int)rule.DaysOfWeek & (1 << i)) != 0)
            {
                days.Add(DayNames[i]);
            }
        }

        return new JsonObject
        {
            ["frequency"] = rule.Frequency.ToString().ToLowerInvariant(),
            ["interval"] = rule.Interval,
            ["daysOfWeek"] = days,
        };
    }

    public static JsonArray ToJson(IEnumerable<TaskList> lists) =>
        [.. lists.OrderBy(l => Id(l.Id), StringComparer.Ordinal).Select(l => (JsonNode)ToJson(l))];

    public static JsonArray ToJson(IEnumerable<SyncTaskRecord> tasks) =>
        [.. tasks.OrderBy(r => Id(r.Task.Id), StringComparer.Ordinal).Select(r => (JsonNode)ToJson(r))];

    /// <summary>列挙の名前を、記録の書き方（先頭を小文字）にする。</summary>
    public static string Camel(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static void WriteCommon(JsonObject o, SyncEntity e)
    {
        o["createdAt"] = Time(e.CreatedAt);
        o["updatedAt"] = Time(e.UpdatedAt);
        Put(o, "updatedBy", e.UpdatedBy is { } by ? Id(by) : null);
        PutFlag(o, "isDeleted", e.IsDeleted);
        Put(o, "deletedAt", e.DeletedAt is { } del ? Time(del) : null);
    }

    private static void Put(JsonObject o, string key, string? value)
    {
        if (value is not null)
        {
            o[key] = value;
        }
    }

    private static void PutFlag(JsonObject o, string key, bool value)
    {
        if (value)
        {
            o[key] = true;
        }
    }

    // ---- 比べる ----

    /// <summary>
    /// JSON の中身が同じかを確かめる。オブジェクトのキーの順と、タスクのステップ（steps）の順は問わない。
    /// 違えば、両方を字下げした文字列で比べた差を出す。
    /// </summary>
    public static void ShouldMatch(JsonNode? actual, JsonNode? expected) =>
        Canonical(actual).ShouldBe(Canonical(expected));

    private static string Canonical(JsonNode? node) => Normalize(node, null)?.ToJsonString(CompareOptions) ?? "null";

    private static JsonNode? Normalize(JsonNode? node, string? key) => node switch
    {
        null => null,
        JsonObject o => new JsonObject(o
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => KeyValuePair.Create(p.Key, Normalize(p.Value, p.Key)))),
        JsonArray a when key == "steps" => new JsonArray([.. a
            .Select(n => Normalize(n, null))
            .OrderBy(n => n?.ToJsonString(CompareOptions), StringComparer.Ordinal)]),
        JsonArray a => new JsonArray([.. a.Select(n => Normalize(n, null))]),
        _ => node.DeepClone(),
    };
}
