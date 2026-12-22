using System.Text.Encodings.Web;
using System.Text.Json;
using KotoList.Core.Models;

namespace KotoList.Sync;

/// <summary>
/// 同期形式 v1 のファイルの読み書き（docs/sync-format.md 2 章）。かんたんルーレットの <c>SyncFormat</c> を元にした。
/// </summary>
/// <remarks>
/// 読むとき：キー名は大文字・小文字を区別しない。知らないキーは無視する。UUID は大文字でも読む。BOM があっても読む。
/// 書くとき：キー名は小文字始まり、UUID は小文字、日時は UTC でミリ秒まで、文字は UTF-8（BOM なし）、改行は LF。
/// 同じ内容なら同じバイト列になるよう、キーを名前の順に書く（中身が同じなら書かずに済むように）。
/// </remarks>
public static class SyncFormat
{
    /// <summary><c>format.json</c> の <c>app</c>。</summary>
    public const string AppName = "KotoList";

    /// <summary>この版が読み書きできる形式の版。</summary>
    public const int FormatVersion = 1;

    /// <summary>形式の版を書くファイルの名前。</summary>
    public const string FormatFileName = "format.json";

    /// <summary>リストのファイルを置くフォルダーの名前。</summary>
    public const string ListsDirectoryName = "lists";

    /// <summary>タスクのファイルを置くフォルダーの名前。</summary>
    public const string TasksDirectoryName = "tasks";

    /// <summary>削除の記録を消してよくなるまでの日数（同期の形式 2.4）。</summary>
    public static readonly TimeSpan TombstoneRetention = TimeSpan.FromDays(90);

    private const string FileExtension = ".json";

    /// <summary>UUID の文字数（ハイフン付き）。</summary>
    private const int GuidLength = 36;

    /// <summary>UUID の書式（ハイフン付き、波かっこなし。.NET では小文字になる）。</summary>
    private const string GuidFormat = "D";

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        // 改行は端末によらず LF にする（同じ内容なら同じバイト列にするため）
        NewLine = "\n",
        // 日本語をエスケープせずに書き、人が読めるようにする
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly IReadOnlyDictionary<RecurrenceFrequency, string> FrequencyNames =
        new Dictionary<RecurrenceFrequency, string>
        {
            [RecurrenceFrequency.Daily] = "daily",
            [RecurrenceFrequency.Weekly] = "weekly",
            [RecurrenceFrequency.Monthly] = "monthly",
            [RecurrenceFrequency.Yearly] = "yearly",
        };

    /// <summary>曜日と、ファイルに書く名前（日曜日から順に）。</summary>
    private static readonly IReadOnlyList<(DaysOfWeek Day, string Name)> DayNames =
    [
        (DaysOfWeek.Sunday, "sunday"),
        (DaysOfWeek.Monday, "monday"),
        (DaysOfWeek.Tuesday, "tuesday"),
        (DaysOfWeek.Wednesday, "wednesday"),
        (DaysOfWeek.Thursday, "thursday"),
        (DaysOfWeek.Friday, "friday"),
        (DaysOfWeek.Saturday, "saturday"),
    ];

    // ---- UUID とファイル名 ----

    /// <summary>UUID を、書くときと比べるときの文字列（小文字）にする。</summary>
    public static string IdText(Guid id) => id.ToString(GuidFormat);

    /// <summary>UUID を小文字の文字列の順に比べる（どの端末で比べても同じ順になるように）。</summary>
    public static int CompareIds(Guid x, Guid y) => string.CompareOrdinal(IdText(x), IdText(y));

    /// <summary>ハイフン付きの UUID の文字列を読む。大文字でも読む。</summary>
    public static bool TryParseGuid(string text, out Guid id) => Guid.TryParseExact(text, GuidFormat, out id);

    /// <summary>リストやタスクのファイル名（<c>&lt;小文字の UUID&gt;.json</c>）。</summary>
    public static string FileName(Guid id) => IdText(id) + FileExtension;

    /// <summary>
    /// 決まった名前（<c>&lt;UUID&gt;.json</c>）のファイルなら、その ID を返す。
    /// 一時ファイル（<c>.</c> で始まる）や、OneDrive が作る競合のコピー（<c>&lt;UUID&gt;-PC名.json</c>）などは null（読まずに飛ばす）。
    /// </summary>
    public static Guid? IdFromFileName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length != GuidLength + FileExtension.Length
            || !name.EndsWith(FileExtension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return TryParseGuid(name[..GuidLength], out var id) ? id : null;
    }

    /// <summary>
    /// 比べるときの更新日時。削除の記録は削除した日時（同期の形式 2.8）。ミリ秒より細かい値は切り捨てる。
    /// </summary>
    public static DateTimeOffset ComparableUpdatedAt(SyncEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return SyncTimestamp.Truncate(entity.IsDeleted ? entity.DeletedAt ?? entity.UpdatedAt : entity.UpdatedAt);
    }

    // ---- format.json（2.1） ----

    /// <summary><c>format.json</c> の中身を作る。</summary>
    public static byte[] EncodeFolderInfo() => Write(writer =>
    {
        writer.WriteString("app", AppName);
        writer.WriteNumber("formatVersion", FormatVersion);
    });

    /// <summary><c>format.json</c> を読み、形式の版を返す。</summary>
    /// <exception cref="SyncFormatException">ほかのアプリのフォルダー、新しい形式の版、または決まりに合わない場合。</exception>
    public static int DecodeFolderInfo(byte[] data) => Read(data, obj =>
    {
        if (obj.GetString("app") != AppName)
        {
            throw new SyncFormatException(SyncReadErrorKind.NotKotoListFolder, "ことリストの同期フォルダーではない");
        }

        return CheckVersion(obj);
    });

    // ---- lists/<ID>.json（2.2） ----

    /// <summary>
    /// リストのファイルの中身を作る。削除の記録は、名前などを空にし、削除した日時を入れる（2.4）。
    /// </summary>
    /// <param name="list">リスト。</param>
    /// <param name="deviceId">この端末の ID（<see cref="SyncEntity.UpdatedBy"/> が null のときに書く）。</param>
    public static byte[] EncodeList(TaskList list, Guid deviceId)
    {
        ArgumentNullException.ThrowIfNull(list);
        var live = !list.IsDeleted;
        return Write(writer =>
        {
            WriteNullableString(writer, "color", live ? list.Color : null);
            WriteCommonHead(writer, list);
            WriteNullableString(writer, "emoji", live ? list.Emoji : null);
            writer.WriteNumber("formatVersion", FormatVersion);
            writer.WriteString("id", IdText(list.Id));
            writer.WriteBoolean("isDefault", live && list.IsDefault);
            writer.WriteString("name", live ? list.Name : "");
            writer.WriteString("sortKey", live ? list.SortKey : "");
            WriteNullableString(writer, "source", live ? list.Source : null);
            WriteNullableString(writer, "sourceId", live ? list.SourceId : null);
            WriteCommonTail(writer, list, deviceId);
        });
    }

    /// <summary>
    /// リストのファイルを読む（2.2、2.8）。<c>deletedAt</c> があれば削除の記録として読む
    /// （<see cref="SyncEntity.IsDeleted"/> が true で、更新日時は削除した日時）。
    /// </summary>
    /// <exception cref="SyncFormatException">読めないファイルの場合。</exception>
    public static TaskList DecodeList(byte[] data) => Read(data, obj =>
    {
        CheckVersion(obj);
        var list = new TaskList { Id = obj.GetRequiredGuid("id") };
        ReadCommon(obj, list);
        if (list.IsDeleted)
        {
            return list;
        }

        list.Name = (obj.GetString("name") ?? "").Trim();
        list.Emoji = obj.GetString("emoji");
        list.Color = obj.GetString("color");
        list.SortKey = obj.GetString("sortKey") ?? "";
        list.IsDefault = obj.GetBoolean("isDefault") ?? false;
        list.Source = obj.GetString("source");
        list.SourceId = obj.GetString("sourceId");
        return list;
    });

    // ---- tasks/<ID>.json（2.3） ----

    /// <summary>
    /// タスクのファイルの中身を作る。ステップはタスクの中に入れる。
    /// 削除の記録は、タイトルなどを空にし、ステップを入れず、削除した日時を入れる（2.4）。
    /// </summary>
    /// <param name="record">タスクとステップ。</param>
    /// <param name="deviceId">この端末の ID（<see cref="SyncEntity.UpdatedBy"/> が null のときに書く）。</param>
    public static byte[] EncodeTask(SyncTaskRecord record, Guid deviceId)
    {
        ArgumentNullException.ThrowIfNull(record);
        var task = record.Task;
        var live = !task.IsDeleted;
        return Write(writer =>
        {
            WriteNullableTime(writer, "completedAt", live ? task.CompletedAt : null);
            WriteCommonHead(writer, task);
            WriteNullableDate(writer, "dueDate", live ? task.DueDate : null);
            writer.WriteNumber("formatVersion", FormatVersion);
            writer.WriteString("id", IdText(task.Id));
            writer.WriteBoolean("isCompleted", live && task.IsCompleted);
            writer.WriteBoolean("isImportant", live && task.IsImportant);
            writer.WriteString("listId", IdText(task.ListId));
            WriteNullableDate(writer, "myDayDate", live ? task.MyDayDate : null);
            WriteNullableString(writer, "note", live ? task.Note : null);
            WriteRecurrence(writer, live ? task.Recurrence : null);
            WriteNullableTime(writer, "reminderAt", live ? task.ReminderAt : null);
            writer.WriteString("sortKey", live ? task.SortKey : "");
            WriteNullableString(writer, "source", live ? task.Source : null);
            WriteNullableString(writer, "sourceId", live ? task.SourceId : null);
            writer.WriteBoolean("staysInPlace", live && task.IsCompleted && task.StaysInPlace);
            writer.WriteStartArray("steps");
            if (live)
            {
                foreach (var step in record.Steps
                    .Where(s => !s.IsDeleted)
                    .OrderBy(s => s.SortKey, StringComparer.Ordinal)
                    .ThenBy(s => IdText(s.Id), StringComparer.Ordinal))
                {
                    writer.WriteStartObject();
                    writer.WriteString("createdAt", SyncTimestamp.Format(step.CreatedAt));
                    writer.WriteString("id", IdText(step.Id));
                    writer.WriteBoolean("isCompleted", step.IsCompleted);
                    writer.WriteString("sortKey", step.SortKey);
                    writer.WriteString("title", step.Title);
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
            writer.WriteString("title", live ? task.Title : "");
            WriteCommonTail(writer, task, deviceId);
        });
    }

    /// <summary>
    /// タスクのファイルを読む（2.3、2.8）。<c>deletedAt</c> があれば削除の記録として読む（ステップは空）。
    /// ステップの更新日時はタスクの更新日時にする。
    /// </summary>
    /// <exception cref="SyncFormatException">読めないファイルの場合（<c>id</c>・<c>listId</c>・<c>updatedAt</c> が読めないなど）。</exception>
    public static SyncTaskRecord DecodeTask(byte[] data) => Read(data, obj =>
    {
        CheckVersion(obj);
        var task = new TaskItem
        {
            Id = obj.GetRequiredGuid("id"),
            ListId = obj.GetRequiredGuid("listId"),
        };
        ReadCommon(obj, task);
        if (task.IsDeleted)
        {
            return new SyncTaskRecord(task, []);
        }

        task.Title = (obj.GetString("title") ?? "").Trim();
        task.Note = obj.GetString("note");
        task.IsCompleted = obj.GetBoolean("isCompleted") ?? false;
        task.CompletedAt = obj.GetLenientTime("completedAt");
        // 無ければ false（その場に残さない）。完了していなければ残さない
        task.StaysInPlace = task.IsCompleted && (obj.GetBoolean("staysInPlace") ?? false);
        task.IsImportant = obj.GetBoolean("isImportant") ?? false;
        task.DueDate = obj.GetLenientDate("dueDate");
        task.ReminderAt = obj.GetLenientTime("reminderAt");
        task.Recurrence = ReadRecurrence(obj.GetObject("recurrence"));
        task.MyDayDate = obj.GetLenientDate("myDayDate");
        task.SortKey = obj.GetString("sortKey") ?? "";
        task.Source = obj.GetString("source");
        task.SourceId = obj.GetString("sourceId");
        return new SyncTaskRecord(task, ReadSteps(obj, task));
    });

    // ---- 内部 ----

    /// <summary>名前の順で、リストとタスクに共通する前半のキー（createdAt、deletedAt）を書く。</summary>
    private static void WriteCommonHead(Utf8JsonWriter writer, SyncEntity entity)
    {
        writer.WriteString("createdAt", SyncTimestamp.Format(entity.CreatedAt));
        if (entity.IsDeleted)
        {
            writer.WriteString("deletedAt", SyncTimestamp.Format(ComparableUpdatedAt(entity)));
        }
        else
        {
            writer.WriteNull("deletedAt");
        }
    }

    /// <summary>名前の順で、リストとタスクに共通する後半のキー（updatedAt、updatedBy）を書く。</summary>
    private static void WriteCommonTail(Utf8JsonWriter writer, SyncEntity entity, Guid deviceId)
    {
        writer.WriteString("updatedAt", SyncTimestamp.Format(ComparableUpdatedAt(entity)));
        writer.WriteString("updatedBy", IdText(entity.UpdatedBy ?? deviceId));
    }

    /// <summary>リストとタスクに共通するキーを読む。</summary>
    private static void ReadCommon(SyncJsonObject obj, SyncEntity entity)
    {
        entity.UpdatedBy = obj.GetOptionalGuid("updatedBy");
        if (obj.GetOptionalTime("deletedAt") is { } deletedAt)
        {
            entity.IsDeleted = true;
            entity.DeletedAt = deletedAt;
            entity.UpdatedAt = deletedAt;
            entity.CreatedAt = obj.GetLenientTime("createdAt") ?? deletedAt;
            return;
        }

        entity.UpdatedAt = obj.GetRequiredTime("updatedAt");
        entity.CreatedAt = obj.GetLenientTime("createdAt") ?? entity.UpdatedAt;
    }

    private static void WriteRecurrence(Utf8JsonWriter writer, RecurrenceRule? rule)
    {
        if (rule is null || !FrequencyNames.TryGetValue(rule.Frequency, out var frequency))
        {
            writer.WriteNull("recurrence");
            return;
        }

        writer.WriteStartObject("recurrence");
        writer.WriteStartArray("daysOfWeek");
        foreach (var (day, name) in DayNames)
        {
            if ((rule.DaysOfWeek & day) != 0)
            {
                writer.WriteStringValue(name);
            }
        }

        writer.WriteEndArray();
        writer.WriteString("frequency", frequency);
        writer.WriteNumber("interval", Math.Max(1, rule.Interval));
        writer.WriteEndObject();
    }

    /// <summary>繰り返しを読む。頻度が知らない名前なら、繰り返しなし（null）にする（2.8）。</summary>
    private static RecurrenceRule? ReadRecurrence(SyncJsonObject? obj)
    {
        if (obj is null)
        {
            return null;
        }

        var name = (obj.GetString("frequency") ?? "").ToLowerInvariant();
        var frequency = FrequencyNames.Where(p => p.Value == name).Select(p => (RecurrenceFrequency?)p.Key).FirstOrDefault();
        if (frequency is null)
        {
            return null;
        }

        var interval = obj.GetFlooredNumber("interval") ?? 1;
        var days = DaysOfWeek.None;
        foreach (var element in obj.GetArray("daysOfWeek"))
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                var dayName = element.GetString()?.ToLowerInvariant();
                days |= DayNames.Where(d => d.Name == dayName).Select(d => d.Day).FirstOrDefault();
            }
        }

        return new RecurrenceRule(frequency.Value, (int)Math.Clamp(interval, 1, int.MaxValue), days);
    }

    /// <summary>ステップを読む。ID が読めないステップは飛ばし、同じ ID が 2 つ以上あれば先のものだけ読む（2.8）。</summary>
    private static List<TaskStep> ReadSteps(SyncJsonObject obj, TaskItem task)
    {
        var steps = new List<TaskStep>();
        var ids = new HashSet<Guid>();
        foreach (var element in obj.GetArray("steps"))
        {
            if (SyncJsonObject.From(element) is not { } step
                || !TryParseGuid(step.GetString("id")?.Trim() ?? "", out var id)
                || !ids.Add(id))
            {
                continue;
            }

            steps.Add(new TaskStep
            {
                Id = id,
                TaskId = task.Id,
                Title = (step.GetString("title") ?? "").Trim(),
                IsCompleted = step.GetBoolean("isCompleted") ?? false,
                SortKey = step.GetString("sortKey") ?? "",
                CreatedAt = step.GetLenientTime("createdAt") ?? task.CreatedAt,
                UpdatedAt = task.UpdatedAt,
            });
        }

        return steps;
    }

    /// <summary>形式の版を確かめる。</summary>
    /// <exception cref="SyncFormatException">版が無い・1 未満（決まりに合わない）、または新しい場合。</exception>
    private static int CheckVersion(SyncJsonObject obj)
    {
        var version = obj.GetFlooredNumber("formatVersion");
        if (version is null || version < 1)
        {
            throw new SyncFormatException(SyncReadErrorKind.InvalidFormat, "formatVersion が無い");
        }

        if (version > FormatVersion)
        {
            throw new SyncFormatException(SyncReadErrorKind.NewerFormatVersion, $"formatVersion {version} は新しい版");
        }

        return FormatVersion;
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string key, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(key);
        }
        else
        {
            writer.WriteString(key, value);
        }
    }

    private static void WriteNullableTime(Utf8JsonWriter writer, string key, DateTimeOffset? value) =>
        WriteNullableString(writer, key, value is { } v ? SyncTimestamp.Format(v) : null);

    private static void WriteNullableDate(Utf8JsonWriter writer, string key, DateOnly? value) =>
        WriteNullableString(writer, key, value is { } v ? SyncTimestamp.FormatDate(v) : null);

    /// <summary>ファイルの中身を JSON のオブジェクトとして読む。</summary>
    /// <exception cref="SyncFormatException">読めない場合。</exception>
    private static T Read<T>(byte[] data, Func<SyncJsonObject, T> read)
    {
        ArgumentNullException.ThrowIfNull(data);

        // 先頭に BOM があっても読む（Windows のツールで保存し直された場合など）
        var body = data.AsMemory();
        if (body.Span.StartsWith(Utf8Bom))
        {
            body = body[Utf8Bom.Length..];
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            // 例外の文には中身の一部が入ることがあるので、ログに出す文には使わない
            throw new SyncFormatException(SyncReadErrorKind.InvalidFormat, "JSON として読めない");
        }

        using (document)
        {
            var obj = SyncJsonObject.From(document.RootElement)
                ?? throw new SyncFormatException(SyncReadErrorKind.InvalidFormat, "JSON のオブジェクトでない");
            return read(obj);
        }
    }

    /// <summary>JSON のオブジェクトを 1 つ書き、最後に改行を付ける。</summary>
    /// <returns>ファイルの中身（UTF-8、BOM なし）。</returns>
    private static byte[] Write(Action<Utf8JsonWriter> writeProperties)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writeProperties(writer);
            writer.WriteEndObject();
        }

        stream.WriteByte((byte)'\n');
        return stream.ToArray();
    }
}
