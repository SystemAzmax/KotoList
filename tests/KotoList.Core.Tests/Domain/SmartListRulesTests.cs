using KotoList.Core.Domain;
using KotoList.Core.Models;

namespace KotoList.Core.Tests.Domain;

public class SmartListRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    public static TheoryData<SmartListKind, TaskItem, bool> Cases => new()
    {
        { SmartListKind.MyDay, new TaskItem { MyDayDate = Today }, true },
        { SmartListKind.MyDay, new TaskItem { MyDayDate = Today.AddDays(-1) }, false }, // 前の日に追加したものは出ない
        { SmartListKind.MyDay, new TaskItem { MyDayDate = Today, IsCompleted = true }, true },
        { SmartListKind.Important, new TaskItem { IsImportant = true }, true },
        { SmartListKind.Important, new TaskItem { IsImportant = true, IsCompleted = true }, false },
        { SmartListKind.Planned, new TaskItem { DueDate = Today.AddDays(3) }, true },
        { SmartListKind.Planned, new TaskItem(), false },
        { SmartListKind.All, new TaskItem(), true },
        { SmartListKind.All, new TaskItem { IsCompleted = true }, false },
        { SmartListKind.Completed, new TaskItem { IsCompleted = true }, true },
        { SmartListKind.Completed, new TaskItem { IsCompleted = true, IsDeleted = true }, false },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void 条件に合うタスクだけを含む(SmartListKind kind, TaskItem item, bool expected)
    {
        var predicate = SmartListRules.GetPredicate(kind, Today).Compile();

        predicate(item).ShouldBe(expected);
    }

    [Theory]
    [InlineData(SmartListKind.MyDay)]
    [InlineData(SmartListKind.Important)]
    [InlineData(SmartListKind.Planned)]
    [InlineData(SmartListKind.All)]
    public void MatchesIgnoringCompletion_未完了のタスクでは条件と同じ結果になる(SmartListKind kind)
    {
        var today = new DateOnly(2026, 12, 21);
        TaskItem[] tasks =
        [
            new() { Title = "印なし" },
            new() { Title = "重要", IsImportant = true },
            new() { Title = "期限", DueDate = today },
            new() { Title = "今日", MyDayDate = today },
            new() { Title = "昨日の今日", MyDayDate = today.AddDays(-1) },
            new() { Title = "削除", IsImportant = true, DueDate = today, MyDayDate = today, IsDeleted = true },
        ];
        var predicate = SmartListRules.GetPredicate(kind, today).Compile();

        foreach (var task in tasks)
        {
            SmartListRules.MatchesIgnoringCompletion(kind, today, task).ShouldBe(predicate(task), task.Title);
        }
    }

    [Fact]
    public void MatchesIgnoringCompletion_完了したタスクでも_完了のほかの条件で決める()
    {
        var today = new DateOnly(2026, 12, 21);

        SmartListRules.MatchesIgnoringCompletion(SmartListKind.Important, today, new TaskItem { IsImportant = true, IsCompleted = true }).ShouldBeTrue();
        SmartListRules.MatchesIgnoringCompletion(SmartListKind.Important, today, new TaskItem { IsCompleted = true }).ShouldBeFalse();
        SmartListRules.MatchesIgnoringCompletion(SmartListKind.Completed, today, new TaskItem { IsCompleted = true }).ShouldBeFalse();
    }
}
