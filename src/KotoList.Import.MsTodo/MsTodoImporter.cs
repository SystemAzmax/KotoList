using KotoList.Core.Import;
using Microsoft.Graph.Models;
using Microsoft.Extensions.Logging;
using GraphTaskStatus = Microsoft.Graph.Models.TaskStatus;

namespace KotoList.Import.MsTodo;

/// <summary>Microsoft To Do からの取り込み（設計書 9 章）。</summary>
public sealed partial class MsTodoImporter(
    IMsTodoSource source,
    MsTodoImportSettings settings,
    ILogger<MsTodoImporter> logger) : ITaskImporter
{
    public async Task<ImportPreview> PreviewAsync(CancellationToken ct = default)
    {
        EnsureEnabled();

        var lists = await source.GetListsAsync(ct).ConfigureAwait(false);
        var previews = new List<ImportListPreview>(lists.Count);
        foreach (var list in lists)
        {
            if (string.IsNullOrEmpty(list.Id))
            {
                continue;
            }

            var tasks = await source.GetTasksAsync(list.Id, ct).ConfigureAwait(false);
            previews.Add(new ImportListPreview(
                list.Id,
                list.DisplayName ?? "",
                tasks.Count,
                tasks.Count(t => t.Status == GraphTaskStatus.Completed)));
        }

        // タスク本文などの個人情報はログに書かない（設計書 11 章）
        LogPreview(logger, previews.Count, previews.Sum(p => p.TaskCount));
        return new ImportPreview(previews);
    }

    public Task<ImportResult> ImportAsync(ImportOptions options, IProgress<ImportProgress>? progress, CancellationToken ct = default)
    {
        EnsureEnabled();

        // TODO(M4): 取り込みの本体を実装する。
        // - 選んだリストごとに TaskList を作り（再取り込みのときは既存のリストを使う）、
        //   MsTodoMapper.ToTaskItem / ToStep で変換して保存する
        // - 同じ SourceId のタスクがあれば options.OnDuplicate に従って上書きかスキップ
        // - 進捗を progress に報告し、ct でキャンセルできるようにする
        // - 取り込み後に IReminderScheduler.RescheduleAllAsync でリマインダーを予約し直す
        throw new NotImplementedException("To Do からの取り込みは M4 で実装します。");
    }

    private void EnsureEnabled()
    {
        if (!settings.IsEnabled)
        {
            throw new InvalidOperationException("To Do からの取り込みは無効になっています。");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "To Do のプレビュー: リスト {ListCount} 件、タスク {TaskCount} 件")]
    private static partial void LogPreview(ILogger logger, int listCount, int taskCount);
}
