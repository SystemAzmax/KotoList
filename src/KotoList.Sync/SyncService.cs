using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KotoList.Sync;

/// <summary>
/// 同期フォルダーとの同期（同期の形式 3 章、4 章、5 章）。
/// 同期フォルダーを読み、端末の中と合わせ、端末の中に保存し、同期フォルダーに書き、同期の状態を覚える。
/// 同期は同時に 1 つだけ行う。端末の中への保存は、利用者の操作と重ならないよう <see cref="ILocalChangeGate"/> の中で行う。
/// </summary>
/// <param name="repository">端末の中のリストとタスク。</param>
/// <param name="stateStore">端末の中に覚えておく、同期のための値。</param>
/// <param name="gate">端末の中のデータを変える処理を 1 つずつ行うための門。</param>
/// <param name="reminders">リマインダーの通知。受け取ったタスクの通知を予約し直す（同期の形式 3.10）。</param>
/// <param name="clock">時刻。</param>
/// <param name="folderLocator">同期先から同期フォルダーの場所を求める処理（<see cref="SyncLocation.Detect"/>）。</param>
/// <param name="fileSystem">同期フォルダーの読み書き。省略するとふつうのフォルダーとして読み書きする。</param>
/// <param name="logger">ログ（ファイルの中身やタスクの名前は書かない）。</param>
public sealed partial class SyncService(
    ISyncRepository repository,
    ISyncDeviceStateStore stateStore,
    ILocalChangeGate gate,
    IReminderScheduler reminders,
    IClock clock,
    Func<SyncTarget, SyncLocation> folderLocator,
    ISyncFileSystem? fileSystem = null,
    ILogger<SyncService>? logger = null) : ISyncService
{
    private readonly SemaphoreSlim syncGate = new(1, 1);
    private readonly ILogger log = logger ?? NullLogger<SyncService>.Instance;
    private SyncDeviceState? state;

    public async Task<SyncSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        var current = await LoadStateAsync(ct).ConfigureAwait(false);
        var target = current.Target;
        var path = target == SyncTarget.Off ? null : folderLocator(target).FolderPath;
        return new SyncSettings(target, path, current.LastSyncedAt);
    }

    public Task EnableAsync(SyncTarget target, CancellationToken ct = default)
    {
        if (target == SyncTarget.Off || !Enum.IsDefined(target))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "同期先を指定してください。");
        }

        return UpdateStateAsync(
            s =>
            {
                if (s.Target == target)
                {
                    return false;
                }

                s.Target = target;
                s.ResetBookkeeping();
                return true;
            },
            ct);
    }

    public Task DisableAsync(CancellationToken ct = default) =>
        UpdateStateAsync(
            s =>
            {
                if (s.Target == SyncTarget.Off)
                {
                    return false;
                }

                s.Target = SyncTarget.Off;
                return true;
            },
            ct);

    public Task UseLocalDataOnNextSyncAsync(CancellationToken ct = default) =>
        UpdateStateAsync(
            s =>
            {
                if (s.Target == SyncTarget.Off || s.UseLocalDataOnNextSync)
                {
                    return false;
                }

                s.UseLocalDataOnNextSync = true;
                return true;
            },
            ct);

    public async Task<SyncOutcome> SyncAsync(SyncRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await syncGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var current = await LoadStateAsync(ct).ConfigureAwait(false);
            if (current.Target == SyncTarget.Off)
            {
                return new SyncOutcome(SyncOutcomeKind.Off);
            }

            var location = folderLocator(current.Target);
            if (location.FolderPath is not { } path)
            {
                var issue = location.Issue ?? SyncOutcomeKind.Failed;
                LogFolderNotFound(log, issue);
                return new SyncOutcome(issue);
            }

            return await SyncWithFolderAsync(new SyncFolder(path, fileSystem), current, request, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Fail(ex);
        }
        finally
        {
            syncGate.Release();
        }
    }

    /// <summary>失敗を記録して、結果にする。同期できなくても、端末の中のデータでそのまま使える。次の同期でまたやる。</summary>
    private SyncOutcome Fail(Exception exception)
    {
        if (exception is SyncFormatException rejected)
        {
            LogFolderRejected(log, rejected.Kind);
            return new SyncOutcome(rejected.Kind switch
            {
                SyncReadErrorKind.NewerFormatVersion => SyncOutcomeKind.NeedsAppUpdate,
                SyncReadErrorKind.NotKotoListFolder => SyncOutcomeKind.NotKotoListFolder,
                _ => SyncOutcomeKind.Failed,
            });
        }

        // 例外の文にはユーザー名を含むパスが入ることがあるので、型と HResult だけを残す
        LogSyncFailed(log, exception.GetType().FullName, exception.HResult);
        return new SyncOutcome(SyncOutcomeKind.Failed);
    }

    /// <summary>同期フォルダーと 1 回合わせる。</summary>
    private async Task<SyncOutcome> SyncWithFolderAsync(
        SyncFolder folder, SyncDeviceState current, SyncRequest request, CancellationToken ct)
    {
        await folder.PrepareAsync(ct).ConfigureAwait(false);
        var remote = await folder.ReadAsync(ct).ConfigureAwait(false);

        // 3.8：始め方。バックアップを読み込んだあとは「この端末のデータを使う」。
        // はじめての同期で、両方にデータがあるときは利用者に選んでもらう
        var startMode = request.StartMode;
        if (current.UseLocalDataOnNextSync)
        {
            startMode = SyncStartMode.UseLocal;
        }
        else if (startMode is null && IsFirstSync(current))
        {
            var snapshot = await repository.ReadAllAsync(ct).ConfigureAwait(false);
            if (SyncMerge.HasUserData(snapshot.Lists, snapshot.Tasks)
                && SyncMerge.HasUserData(remote.Lists.Values, remote.Tasks.Values))
            {
                return new SyncOutcome(SyncOutcomeKind.StartModeRequired)
                {
                    StartPrompt = new SyncStartPrompt(
                        snapshot.Lists.Count(l => !l.IsDeleted),
                        snapshot.Tasks.Count(r => !r.Task.IsDeleted),
                        remote.Lists.Values.Count(l => !l.IsDeleted),
                        remote.Tasks.Values.Count(r => !r.Task.IsDeleted)),
                };
            }

            startMode = SyncStartMode.Merge;
        }

        var bookkeeping = new SyncBookkeeping
        {
            SeenListIds = current.SeenListIds,
            SeenTaskIds = current.SeenTaskIds,
            PendingListIds = current.PendingListIds,
            PendingTaskIds = current.PendingTaskIds,
        };

        var localDataChanged = false;
        try
        {
            // 合わせる直前の端末の中を使い、保存し終えるまで利用者の操作を待たせる（読んでから保存するまでの変更を上書きしないため）
            var now = clock.UtcNow;
            HashSet<Guid> hadReminders = [];
            var result = await gate.RunExclusiveAsync(
                async () =>
                {
                    var snapshot = await repository.ReadAllAsync(ct).ConfigureAwait(false);
                    hadReminders = snapshot.Tasks.Where(r => r.Task.ReminderAt is not null).Select(r => r.Task.Id).ToHashSet();
                    var merged = SyncMerge.Merge(
                        snapshot, remote, bookkeeping, current.DeviceId, now, startMode, request.PendingDecision);
                    await repository.ApplyAsync(merged.ListsToApply, merged.TasksToApply, ct).ConfigureAwait(false);
                    localDataChanged = merged.ChangesLocalData;
                    await repository.PurgeAsync(merged.ListsToPurge, merged.TasksToPurge, ct).ConfigureAwait(false);
                    return merged;
                },
                ct).ConfigureAwait(false);

            await RescheduleRemindersAsync(result, hadReminders, now).ConfigureAwait(false);

            foreach (var list in result.ListWrites)
            {
                await folder.WriteListAsync(list, current.DeviceId, ct).ConfigureAwait(false);
            }

            foreach (var record in result.TaskWrites)
            {
                await folder.WriteTaskAsync(record, current.DeviceId, ct).ConfigureAwait(false);
            }

            foreach (var id in result.ListRemovals)
            {
                await folder.RemoveListAsync(id, ct).ConfigureAwait(false);
            }

            foreach (var id in result.TaskRemovals)
            {
                await folder.RemoveTaskAsync(id, ct).ConfigureAwait(false);
            }

            current.SeenListIds = result.Bookkeeping.SeenListIds;
            current.SeenTaskIds = result.Bookkeeping.SeenTaskIds;
            current.PendingListIds = result.Bookkeeping.PendingListIds;
            current.PendingTaskIds = result.Bookkeeping.PendingTaskIds;
            current.LastSyncedAt = now;
            current.UseLocalDataOnNextSync = false;
            await stateStore.SaveAsync(current, ct).ConfigureAwait(false);

            LogSynced(
                log,
                result.ListsToApply.Count + result.TasksToApply.Count,
                result.ListWrites.Count + result.TaskWrites.Count,
                remote.UnreadableCount,
                result.Bookkeeping.PendingListIds.Count + result.Bookkeeping.PendingTaskIds.Count);
            return new SyncOutcome(SyncOutcomeKind.Synced)
            {
                LocalDataChanged = localDataChanged,
                UnreadableFileCount = remote.UnreadableCount,
                Pending = result.Pending,
                SyncedAt = now,
            };
        }
        catch (Exception ex) when (localDataChanged && ex is not OperationCanceledException)
        {
            // 受け取った変更は、もう保存してある。次の同期では「変わっていない」になるので、ここで画面に反映させる
            return Fail(ex) with { LocalDataChanged = true };
        }
    }

    /// <summary>はじめての同期か（同期したことも、同期フォルダーを見たこともない）。</summary>
    private static bool IsFirstSync(SyncDeviceState s) =>
        s.LastSyncedAt is null
        && s.SeenListIds.Count == 0
        && s.SeenTaskIds.Count == 0
        && s.PendingListIds.Count == 0
        && s.PendingTaskIds.Count == 0;

    /// <summary>受け取ったタスクの通知を予約し直す（完了・削除なら取り消す。同期の形式 3.10）。失敗しても同期は続ける。</summary>
    /// <param name="hadReminders">合わせる前に、端末の中でリマインダーがあったタスクの ID（無かったタスクは取り消さなくてよい）。</param>
    private async Task RescheduleRemindersAsync(SyncMergeResult result, HashSet<Guid> hadReminders, DateTimeOffset now)
    {
        var purged = result.TasksToPurge.ToHashSet();
        foreach (var record in result.TasksToApply)
        {
            var task = record.Task;
            try
            {
                if (!task.IsDeleted && !task.IsCompleted && !purged.Contains(task.Id) && task.ReminderAt > now)
                {
                    await reminders.ScheduleAsync(task).ConfigureAwait(false);
                }
                else if (hadReminders.Contains(task.Id))
                {
                    await reminders.CancelAsync(task.Id).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                LogReminderFailed(log, ex);
            }
        }
    }

    private async Task<SyncDeviceState> LoadStateAsync(CancellationToken ct) =>
        state ??= await stateStore.LoadAsync(ct).ConfigureAwait(false);

    /// <summary>同期していないときに、覚えておく値を変えて保存する。</summary>
    /// <param name="update">値を変える処理（変えたら true）。</param>
    private async Task UpdateStateAsync(Func<SyncDeviceState, bool> update, CancellationToken ct)
    {
        await syncGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var current = await LoadStateAsync(ct).ConfigureAwait(false);
            if (update(current))
            {
                await stateStore.SaveAsync(current, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            syncGate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "同期しました: 受け取り {Received} 件、書き出し {Written} 件、読めないファイル {Unreadable} 件、消された可能性があるもの {Pending} 件")]
    private static partial void LogSynced(ILogger logger, int received, int written, int unreadable, int pending);

    [LoggerMessage(Level = LogLevel.Warning, Message = "同期先のフォルダーが見つからないため、同期できません: {Issue}")]
    private static partial void LogFolderNotFound(ILogger logger, SyncOutcomeKind issue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "同期フォルダーを使えません: {Kind}")]
    private static partial void LogFolderRejected(ILogger logger, SyncReadErrorKind kind);

    [LoggerMessage(Level = LogLevel.Error, Message = "同期に失敗しました: {ExceptionType} (HResult 0x{HResult:X8})")]
    private static partial void LogSyncFailed(ILogger logger, string? exceptionType, int hResult);

    [LoggerMessage(Level = LogLevel.Warning, Message = "同期で受け取ったタスクの通知を予約し直せませんでした。")]
    private static partial void LogReminderFailed(ILogger logger, Exception exception);
}
