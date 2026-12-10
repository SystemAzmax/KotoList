using KotoList.Core.Services;

namespace KotoList.ViewModels;

/// <summary>
/// リマインダーの通知を押したときの処理（設計書 7.4）。
/// 通知に付けた引数（<see cref="ActionKey"/> と <see cref="TaskIdKey"/>）を読んで、
/// 「完了にする」「後で再通知」は画面を出さずに実行し、通知そのものを押したときは画面で開くタスクを返す。
/// </summary>
public sealed class ReminderNotificationActions(TaskService taskService)
{
    /// <summary>通知の引数: 押したもの。</summary>
    public const string ActionKey = "action";

    /// <summary>通知の引数: タスクの ID。</summary>
    public const string TaskIdKey = "taskId";

    /// <summary>通知そのものを押した（タスクを開く）。</summary>
    public const string OpenAction = "open";

    /// <summary>「完了にする」ボタン。</summary>
    public const string CompleteAction = "complete";

    /// <summary>「後で再通知」ボタン。</summary>
    public const string SnoozeAction = "snooze";

    /// <summary>通知の引数に従って処理する。</summary>
    public async Task<ReminderNotificationResult> HandleAsync(IReadOnlyDictionary<string, string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (!arguments.TryGetValue(TaskIdKey, out var id) || !Guid.TryParse(id, out var taskId))
        {
            // 読めない通知は、とりあえず画面を出す
            return new ReminderNotificationResult(ShowWindow: true, TaskId: null);
        }

        arguments.TryGetValue(ActionKey, out var action);
        try
        {
            switch (action)
            {
                case CompleteAction:
                    await taskService.SetCompletedAsync(taskId, completed: true);
                    return new ReminderNotificationResult(ShowWindow: false, taskId);

                case SnoozeAction:
                    await taskService.SnoozeReminderAsync(taskId);
                    return new ReminderNotificationResult(ShowWindow: false, taskId);

                default:
                    return new ReminderNotificationResult(ShowWindow: true, taskId);
            }
        }
        catch (KeyNotFoundException)
        {
            // 通知を出したあとでタスクが削除されていた
            return new ReminderNotificationResult(ShowWindow: false, TaskId: null);
        }
    }
}

/// <summary>通知を押したときの処理の結果。</summary>
/// <param name="ShowWindow">画面を出すか（false なら、画面を出さずに処理を済ませた）。</param>
/// <param name="TaskId">対象のタスク。画面を出すときは、このタスクを開く。</param>
public readonly record struct ReminderNotificationResult(bool ShowWindow, Guid? TaskId);
