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
        { SmartListKind.Important, new TaskItem { IsImportant = true, IsCompleted = true, StaysInPlace = true }, true }, // その場に残しているものは出す
        { SmartListKind.Planned, new TaskItem { DueDate = Today.AddDays(3) }, true },
        { SmartListKind.Planned, new TaskItem(), false },
        { SmartListKind.Planned, new TaskItem { DueDate = Today, IsCompleted = true }, false },
        { SmartListKind.Planned, new TaskItem { DueDate = Today, IsCompleted = true, StaysInPlace = true }, true },
        { SmartListKind.All, new TaskItem(), true },
        { SmartListKind.All, new TaskItem { IsCompleted = true }, false },
        { SmartListKind.All, new TaskItem { IsCompleted = true, StaysInPlace = true }, true },
        { SmartListKind.All, new TaskItem { IsCompleted = true, StaysInPlace = true, IsDeleted = true }, false },
        { SmartListKind.Completed, new TaskItem { IsCompleted = true, StaysInPlace = true }, true }, // 完了済みには、残しているものも出す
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
}
