using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using KotoList.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace KotoList.WinUI.Services;

/// <summary>
/// Windows の予約トースト（<see cref="ScheduledToastNotification"/>）でリマインダーを知らせる（設計書 7.4）。
/// 予約は Windows が持つので、アプリが起動していなくても通知が出る。
/// </summary>
/// <remarks>
/// 通知の中身は <see cref="AppNotificationBuilder"/> で作り、予約だけ <c>Windows.UI.Notifications</c> で行う。
/// 通知を押したときの処理は <see cref="ReminderNotificationActions"/> と App。
/// 通知の予約に失敗しても、タスクの保存は止めない（ログに残すだけ）。
/// </remarks>
public sealed partial class ToastReminderScheduler(IClock clock, ILogger<ToastReminderScheduler> logger) : IReminderScheduler
{
    /// <summary>リマインダーの通知のグループ。タグはタスクの ID。</summary>
    private const string Group = "reminder";

    private static readonly ResourceLoader Strings = new();

    public Task ScheduleAsync(TaskItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            var notifier = ToastNotificationManager.CreateToastNotifier();
            RemoveScheduled(notifier, n => n.Tag == TagOf(item.Id));
            AddToSchedule(notifier, item);
        }
        catch (Exception ex)
        {
            LogFailed(logger, ex, item.Id);
        }

        return Task.CompletedTask;
    }

    public Task CancelAsync(Guid taskId)
    {
        try
        {
            RemoveScheduled(ToastNotificationManager.CreateToastNotifier(), n => n.Tag == TagOf(taskId));

            // もう表示した通知も、通知センターから消す。予約トーストで出した通知は、
            // AppNotificationManager の RemoveByTagAndGroupAsync では消えない（成功したことになるが残る）
            ToastNotificationManager.History.Remove(TagOf(taskId), Group);
            LogCanceled(logger, taskId);
        }
        catch (Exception ex)
        {
            LogFailed(logger, ex, taskId);
        }

        return Task.CompletedTask;
    }

    public Task RescheduleAllAsync(IEnumerable<TaskItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        try
        {
            var notifier = ToastNotificationManager.CreateToastNotifier();
            RemoveScheduled(notifier, _ => true);
            var count = items.Count(item => AddToSchedule(notifier, item));
            LogRescheduled(logger, count);
        }
        catch (Exception ex)
        {
            LogFailed(logger, ex, Guid.Empty);
        }

        return Task.CompletedTask;
    }

    private static string TagOf(Guid taskId) => taskId.ToString("N");

    private static void RemoveScheduled(ToastNotifier notifier, Func<ScheduledToastNotification, bool> predicate)
    {
        foreach (var scheduled in notifier.GetScheduledToastNotifications())
        {
            if (scheduled.Group == Group && predicate(scheduled))
            {
                notifier.RemoveFromSchedule(scheduled);
            }
        }
    }

    /// <returns>予約したか（完了済み、または日時が過ぎていたら予約しない）。</returns>
    private bool AddToSchedule(ToastNotifier notifier, TaskItem item)
    {
        if (item.IsCompleted || item.IsDeleted || item.ReminderAt is not { } at || at <= clock.UtcNow)
        {
            return false;
        }

        var taskId = TagOf(item.Id);
        var payload = new AppNotificationBuilder()
            .AddArgument(ReminderNotificationActions.ActionKey, ReminderNotificationActions.OpenAction)
            .AddArgument(ReminderNotificationActions.TaskIdKey, taskId)
            // 閉じるまで画面に残す（リマインダー用の表示）
            .SetScenario(AppNotificationScenario.Reminder)
            .AddText(item.Title)
            .AddButton(new AppNotificationButton(Strings.GetString("Toast_Complete"))
                .AddArgument(ReminderNotificationActions.ActionKey, ReminderNotificationActions.CompleteAction)
                .AddArgument(ReminderNotificationActions.TaskIdKey, taskId))
            .AddButton(new AppNotificationButton(Strings.GetString("Toast_Snooze"))
                .AddArgument(ReminderNotificationActions.ActionKey, ReminderNotificationActions.SnoozeAction)
                .AddArgument(ReminderNotificationActions.TaskIdKey, taskId))
            .BuildNotification()
            .Payload;

        var xml = new XmlDocument();
        xml.LoadXml(payload);
        notifier.AddToSchedule(new ScheduledToastNotification(xml, at) { Tag = taskId, Group = Group });
        LogScheduled(logger, item.Id, at);
        return true;
    }

    // タスクの本文は記録しない（設計書 11 章）
    [LoggerMessage(Level = LogLevel.Information, Message = "リマインダーを予約しました: {TaskId} {ReminderAt:o}")]
    private static partial void LogScheduled(ILogger logger, Guid taskId, DateTimeOffset reminderAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "リマインダーを取り消しました: {TaskId}")]
    private static partial void LogCanceled(ILogger logger, Guid taskId);

    [LoggerMessage(Level = LogLevel.Information, Message = "リマインダーを予約し直しました: {Count} 件")]
    private static partial void LogRescheduled(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "リマインダーの通知を予約・取り消しできませんでした: {TaskId}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid taskId);
}
