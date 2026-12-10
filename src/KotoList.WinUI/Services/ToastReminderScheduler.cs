using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;

namespace KotoList.WinUI.Services;

/// <summary>
/// Windows のトースト通知でリマインダーを知らせる（設計書 7.4）。
/// </summary>
/// <remarks>
/// TODO(M3): 予約トースト（ScheduledToastNotification）で実装し、アプリが起動していなくても鳴ることを確認する。
/// 通知から「完了にする」「10 分後に再通知」を操作できるようにする。
/// 今は予約せず、ログに記録するだけ。
/// </remarks>
public sealed partial class ToastReminderScheduler(ILogger<ToastReminderScheduler> logger) : IReminderScheduler
{
    public Task ScheduleAsync(TaskItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        LogSchedule(logger, item.Id, item.ReminderAt);
        return Task.CompletedTask;
    }

    public Task CancelAsync(Guid taskId)
    {
        LogCancel(logger, taskId);
        return Task.CompletedTask;
    }

    public async Task RescheduleAllAsync(IEnumerable<TaskItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (var item in items)
        {
            await ScheduleAsync(item).ConfigureAwait(false);
        }
    }

    // タスクの本文は記録しない（設計書 11 章）
    [LoggerMessage(Level = LogLevel.Debug, Message = "リマインダーを予約（未実装）: {TaskId} {ReminderAt}")]
    private static partial void LogSchedule(ILogger logger, Guid taskId, DateTimeOffset? reminderAt);

    [LoggerMessage(Level = LogLevel.Debug, Message = "リマインダーを取り消し（未実装）: {TaskId}")]
    private static partial void LogCancel(ILogger logger, Guid taskId);
}
