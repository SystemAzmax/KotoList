using KotoList.Core.Domain;
using KotoList.Core.Import;
using KotoList.Core.Models;
using Microsoft.Graph.Models;

namespace KotoList.Import.MsTodo.Tests;

public class MsTodoMapperTests
{
    private static readonly TimeZoneInfo Tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");

    // Graph の todoTask の見本（https://learn.microsoft.com/graph/api/resources/todotask の形）
    private const string CompletedTaskJson = """
        {
          "@odata.etag": "W/\"xzyPKP0BiUGgld+lMKXwbQAAgdhkVw==\"",
          "id": "AAMkAGUzY5QKjAAA=",
          "importance": "high",
          "isReminderOn": true,
          "status": "completed",
          "title": "報告書を出す",
          "createdDateTime": "2026-12-01T01:23:45.6789012Z",
          "lastModifiedDateTime": "2026-12-02T01:23:45.6789012Z",
          "hasAttachments": false,
          "categories": [],
          "body": {
            "content": "<html><body><p>部長に&amp;課長に</p><p>PDF で</p></body></html>",
            "contentType": "html"
          },
          "completedDateTime": { "dateTime": "2026-12-02T00:00:00.0000000", "timeZone": "UTC" },
          "dueDateTime": { "dateTime": "2026-12-10T15:00:00.0000000", "timeZone": "UTC" },
          "reminderDateTime": { "dateTime": "2026-12-11T00:30:00.0000000", "timeZone": "UTC" },
          "recurrence": {
            "pattern": {
              "type": "weekly",
              "interval": 2,
              "month": 0,
              "dayOfMonth": 0,
              "daysOfWeek": [ "monday", "friday" ],
              "firstDayOfWeek": "sunday",
              "index": "first"
            },
            "range": { "type": "noEnd", "startDate": "2026-12-11", "endDate": "0001-01-01", "recurrenceTimeZone": "UTC", "numberOfOccurrences": 0 }
          },
          "checklistItems": [
            { "displayName": "下書き", "isChecked": true, "createdDateTime": "2026-12-01T02:00:00Z", "id": "c1" },
            { "displayName": "見直し", "isChecked": false, "createdDateTime": "2026-12-01T03:00:00Z", "id": "c2" }
          ]
        }
        """;

    [Fact]
    public async Task ToTaskItem_対応表どおりに変換する()
    {
        var source = await GraphJson.ParseAsync(CompletedTaskJson, TodoTask.CreateFromDiscriminatorValue);
        var listId = Guid.NewGuid();
        var warnings = new List<ImportWarning>();

        var item = MsTodoMapper.ToTaskItem(source!, listId, "V", Tokyo, warnings);

        item.ListId.ShouldBe(listId);
        item.Title.ShouldBe("報告書を出す");
        item.Note.ShouldBe("部長に&課長に\nPDF で");
        item.IsCompleted.ShouldBeTrue();
        item.CompletedAt.ShouldBe(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));
        item.IsImportant.ShouldBeTrue();

        // 日本で期限を 12/11 にすると、Graph では UTC の 12/10 15:00（日本時間の 12/11 0:00）で返る
        item.DueDate.ShouldBe(new DateOnly(2026, 12, 11));
        item.ReminderAt.ShouldBe(new DateTimeOffset(2026, 12, 11, 0, 30, 0, TimeSpan.Zero));
        item.Recurrence.ShouldBe(new RecurrenceRule(RecurrenceFrequency.Weekly, 2, DaysOfWeek.Monday | DaysOfWeek.Friday));
        item.SortKey.ShouldBe("V");
        item.Source.ShouldBe(TaskSources.MicrosoftToDo);
        item.SourceId.ShouldBe("AAMkAGUzY5QKjAAA=");

        // 2 台の PC で取り込んでも同じ ID になるよう、To Do の ID から決める（同期の形式 3.7）
        item.Id.ShouldBe(DeterministicId.ForImportedTask(TaskSources.MicrosoftToDo, "AAMkAGUzY5QKjAAA="));
        item.CreatedAt.ShouldBe(new DateTimeOffset(2026, 12, 1, 1, 23, 45, 678, TimeSpan.Zero).AddTicks(9012));
        warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task ToStep_チェックリストの項目をステップにする()
    {
        var source = await GraphJson.ParseAsync(CompletedTaskJson, TodoTask.CreateFromDiscriminatorValue);
        var taskId = Guid.NewGuid();

        var steps = source!.ChecklistItems!.Select((c, i) => MsTodoMapper.ToStep(c, taskId, $"K{i}")).ToList();

        steps.Select(s => (s.Title, s.IsCompleted)).ShouldBe([("下書き", true), ("見直し", false)]);
        steps.ShouldAllBe(s => s.TaskId == taskId);
        steps[0].CreatedAt.ShouldBe(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task ToTaskItem_リマインダーがオフなら日時があっても取り込まない()
    {
        var source = await GraphJson.ParseAsync("""
            {
              "id": "t1", "title": "A", "status": "notStarted", "importance": "normal", "isReminderOn": false,
              "reminderDateTime": { "dateTime": "2026-12-11T00:30:00.0000000", "timeZone": "UTC" },
              "body": { "content": "", "contentType": "text" }
            }
            """, TodoTask.CreateFromDiscriminatorValue);

        var item = MsTodoMapper.ToTaskItem(source!, Guid.NewGuid(), "V", Tokyo, []);

        item.ReminderAt.ShouldBeNull();
        item.Note.ShouldBeNull();
        item.IsCompleted.ShouldBeFalse();
        item.IsImportant.ShouldBeFalse();
    }

    [Fact]
    public async Task ToTaskItem_相対指定の繰り返しは繰り返しなしにして警告を出す()
    {
        var source = await GraphJson.ParseAsync("""
            {
              "id": "t1", "title": "定例会", "status": "notStarted",
              "dueDateTime": { "dateTime": "2026-12-08T00:00:00.0000000", "timeZone": "Tokyo Standard Time" },
              "recurrence": { "pattern": { "type": "relativeMonthly", "interval": 1, "daysOfWeek": [ "tuesday" ], "index": "second" } }
            }
            """, TodoTask.CreateFromDiscriminatorValue);
        var warnings = new List<ImportWarning>();

        var item = MsTodoMapper.ToTaskItem(source!, Guid.NewGuid(), "V", Tokyo, warnings);

        item.Recurrence.ShouldBeNull();
        item.DueDate.ShouldBe(new DateOnly(2026, 12, 8));
        warnings.Single().Kind.ShouldBe(ImportWarningKind.UnsupportedRecurrence);
        warnings.Single().TaskTitle.ShouldBe("定例会");
    }

    [Fact]
    public async Task ToTaskItem_読めない日時は空にして警告を出す()
    {
        var source = await GraphJson.ParseAsync("""
            { "id": "t1", "title": "A", "dueDateTime": { "dateTime": "2026-12-08T00:00:00", "timeZone": "Nowhere/Unknown" } }
            """, TodoTask.CreateFromDiscriminatorValue);
        var warnings = new List<ImportWarning>();

        var item = MsTodoMapper.ToTaskItem(source!, Guid.NewGuid(), "V", Tokyo, warnings);

        // 0 時ちょうどならタイムゾーンを使わないので、日付は取り込める
        item.DueDate.ShouldBe(new DateOnly(2026, 12, 8));

        var later = await GraphJson.ParseAsync("""
            { "id": "t2", "title": "B", "dueDateTime": { "dateTime": "2026-12-08T15:00:00", "timeZone": "Nowhere/Unknown" } }
            """, TodoTask.CreateFromDiscriminatorValue);
        var laterItem = MsTodoMapper.ToTaskItem(later!, Guid.NewGuid(), "V", Tokyo, warnings);

        laterItem.DueDate.ShouldBeNull();
        warnings.Single().Kind.ShouldBe(ImportWarningKind.InvalidDateTime);
    }

    [Theory]
    [InlineData("daily", 3, RecurrenceFrequency.Daily, 3)]
    [InlineData("absoluteMonthly", 1, RecurrenceFrequency.Monthly, 1)]
    [InlineData("absoluteYearly", 0, RecurrenceFrequency.Yearly, 1)]
    public async Task ToRecurrence_日_月_年の繰り返しを変換する(string type, int interval, RecurrenceFrequency expected, int expectedInterval)
    {
        var source = await GraphJson.ParseAsync(
            $$"""{ "pattern": { "type": "{{type}}", "interval": {{interval}} } }""",
            PatternedRecurrence.CreateFromDiscriminatorValue);

        MsTodoMapper.ToRecurrence(source).ShouldBe(new RecurrenceRule(expected, expectedInterval));
    }
}
