using System.Linq.Expressions;
using KotoList.Core.Models;

namespace KotoList.Core.Domain;

/// <summary>
/// スマートリストの条件（設計書 5.4）。
/// 式（Expression）で持つので、EF Core のクエリにもメモリ上の絞り込みにも使える。
/// </summary>
public static class SmartListRules
{
    /// <summary>
    /// スマートリストに含めるタスクの条件。
    /// 「重要」「計画済み」「すべて」は、完了したタスクのうち、その場に残しているもの（<see cref="TaskItem.StaysInPlace"/>）だけを含める。
    /// </summary>
    public static Expression<Func<TaskItem, bool>> GetPredicate(SmartListKind kind, DateOnly today) => kind switch
    {
        SmartListKind.MyDay => t => !t.IsDeleted && t.MyDayDate == today,
        SmartListKind.Important => t => !t.IsDeleted && t.IsImportant && (!t.IsCompleted || t.StaysInPlace),
        SmartListKind.Planned => t => !t.IsDeleted && t.DueDate != null && (!t.IsCompleted || t.StaysInPlace),
        SmartListKind.All => t => !t.IsDeleted && (!t.IsCompleted || t.StaysInPlace),
        SmartListKind.Completed => t => !t.IsDeleted && t.IsCompleted,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "対応していないスマートリストです。"),
    };

    /// <summary>
    /// スマートリストでの並び順（データベースへのクエリ用）。
    /// SortKey は序数比較で並べる必要があるため、メモリ上で並べるときは <see cref="StringComparer.Ordinal"/> を使うこと。
    /// </summary>
    public static IOrderedQueryable<TaskItem> ApplyOrder(IQueryable<TaskItem> query, SmartListKind kind) => kind switch
    {
        SmartListKind.Planned => query.OrderBy(t => t.DueDate).ThenBy(t => t.SortKey).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id),
        SmartListKind.Completed => query.OrderByDescending(t => t.CompletedAt).ThenBy(t => t.SortKey).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id),
        _ => query.OrderBy(t => t.SortKey).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id),
    };
}
