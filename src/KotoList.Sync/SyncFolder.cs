using KotoList.Core.Models;

namespace KotoList.Sync;

/// <summary>
/// 同期フォルダー（同期の形式 2 章）を読み書きする。かんたんルーレットの <c>SyncFolder</c> を元にした。
/// 決まった名前に合わないファイル（一時ファイル、競合のコピーなど）は読まずに飛ばし、消しもしない。
/// 読めなかったファイルの ID は <see cref="SyncRemoteData.UnreadableListIds"/> と
/// <see cref="SyncRemoteData.UnreadableTaskIds"/> に入れる（3.1 の 1）。
/// 1 つのインスタンスは、同時に 1 か所からだけ使う。
/// </summary>
/// <param name="path">同期フォルダーのパス。</param>
/// <param name="fileSystem">ファイルを読み書きする部分。省略するとふつうのフォルダーとして読み書きする。</param>
public sealed class SyncFolder(string path, ISyncFileSystem? fileSystem = null)
{
    private readonly ISyncFileSystem files = fileSystem ?? new PlainSyncFileSystem();

    /// <summary>最後に読んだときの、ID ごとのファイル名（大文字の名前のファイルを書き換える・消すときのため）。</summary>
    private readonly Dictionary<Guid, string> listFileNames = [];

    /// <summary>最後に読んだときの、ID ごとのファイル名。</summary>
    private readonly Dictionary<Guid, string> taskFileNames = [];

    /// <summary>同期フォルダーのパス。</summary>
    public string FolderPath { get; } = path;

    private string ListsDirectory => Path.Combine(FolderPath, SyncFormat.ListsDirectoryName);

    private string TasksDirectory => Path.Combine(FolderPath, SyncFormat.TasksDirectoryName);

    // ---- format.json（2.1） ----

    /// <summary>同期を始める前に、同期フォルダーとして使えるかを確かめる。<c>format.json</c> が無ければ作る。</summary>
    /// <exception cref="SyncFormatException">
    /// ほかのアプリのフォルダー、アプリの更新が必要な版、または <c>format.json</c> が壊れている場合（上書きしない）。
    /// </exception>
    public async Task PrepareAsync(CancellationToken ct = default)
    {
        var formatPath = Path.Combine(FolderPath, SyncFormat.FormatFileName);
        var data = await files.ReadAsync(formatPath, ct).ConfigureAwait(false);
        if (data is not null)
        {
            SyncFormat.DecodeFolderInfo(data);
            return;
        }

        await files.WriteAsync(SyncFormat.EncodeFolderInfo(), formatPath, ct).ConfigureAwait(false);
    }

    // ---- 読む ----

    /// <summary><c>lists/</c> と <c>tasks/</c> を全部読む。</summary>
    /// <exception cref="IOException">フォルダーの中を一覧できない場合。</exception>
    public async Task<SyncRemoteData> ReadAsync(CancellationToken ct = default)
    {
        var (lists, unreadableLists) = await ReadDirectoryAsync(
            ListsDirectory, listFileNames, SyncFormat.DecodeList, l => l, ct).ConfigureAwait(false);
        var (tasks, unreadableTasks) = await ReadDirectoryAsync(
            TasksDirectory, taskFileNames, SyncFormat.DecodeTask, r => r.Task, ct).ConfigureAwait(false);
        return new SyncRemoteData(lists, unreadableLists, tasks, unreadableTasks);
    }

    // ---- 書く・消す ----

    /// <summary>リストか、その削除の記録を書く。</summary>
    /// <param name="list">リスト。</param>
    /// <param name="deviceId">この端末の ID（<see cref="SyncEntity.UpdatedBy"/> が null のときに書く）。</param>
    public Task WriteListAsync(TaskList list, Guid deviceId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        return WriteAsync(ListsDirectory, listFileNames, list.Id, SyncFormat.EncodeList(list, deviceId), ct);
    }

    /// <summary>タスク（ステップを含む）か、その削除の記録を書く。</summary>
    /// <param name="record">タスクとステップ。</param>
    /// <param name="deviceId">この端末の ID（<see cref="SyncEntity.UpdatedBy"/> が null のときに書く）。</param>
    public Task WriteTaskAsync(SyncTaskRecord record, Guid deviceId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        return WriteAsync(TasksDirectory, taskFileNames, record.Task.Id, SyncFormat.EncodeTask(record, deviceId), ct);
    }

    /// <summary>リストのファイルを消す（90 日たった削除の記録）。</summary>
    public Task RemoveListAsync(Guid id, CancellationToken ct = default) =>
        RemoveAsync(ListsDirectory, listFileNames, id, ct);

    /// <summary>タスクのファイルを消す（90 日たった削除の記録）。</summary>
    public Task RemoveTaskAsync(Guid id, CancellationToken ct = default) =>
        RemoveAsync(TasksDirectory, taskFileNames, id, ct);

    // ---- 内部 ----

    /// <summary>
    /// フォルダーの決まった名前のファイルを全部読む。中の ID がファイル名と違うものは読めないものとする。
    /// 大文字・小文字だけが違う名前のファイルが 2 つあれば、新しいほうを読む。
    /// </summary>
    private async Task<(List<T> Records, HashSet<Guid> Unreadable)> ReadDirectoryAsync<T>(
        string directory,
        Dictionary<Guid, string> fileNames,
        Func<byte[], T> decode,
        Func<T, SyncEntity> entityOf,
        CancellationToken ct)
    {
        var records = new Dictionary<Guid, T>();
        var unreadable = new HashSet<Guid>();
        fileNames.Clear();

        var names = (await files.GetFileNamesAsync(directory, ct).ConfigureAwait(false)).ToList();
        names.Sort(StringComparer.Ordinal);
        foreach (var name in names)
        {
            ct.ThrowIfCancellationRequested();
            if (SyncFormat.IdFromFileName(name) is not { } id)
            {
                continue;
            }

            fileNames.TryAdd(id, name);
            var data = await TryReadAsync(Path.Combine(directory, name), ct).ConfigureAwait(false);
            T record;
            try
            {
                if (data is null)
                {
                    unreadable.Add(id);
                    continue;
                }

                record = decode(data);
            }
            catch (SyncFormatException)
            {
                unreadable.Add(id);
                continue;
            }

            if (entityOf(record).Id != id)
            {
                unreadable.Add(id);
                continue;
            }

            if (records.TryGetValue(id, out var existing) && !SyncMerge.IsNewer(entityOf(record), entityOf(existing)))
            {
                continue;
            }

            records[id] = record;
        }

        return ([.. records.Values], unreadable);
    }

    private async Task WriteAsync(
        string directory, Dictionary<Guid, string> fileNames, Guid id, byte[] data, CancellationToken ct)
    {
        var name = fileNames.TryGetValue(id, out var existing) ? existing : SyncFormat.FileName(id);
        await files.WriteAsync(data, Path.Combine(directory, name), ct).ConfigureAwait(false);
        fileNames[id] = name;
    }

    private async Task RemoveAsync(string directory, Dictionary<Guid, string> fileNames, Guid id, CancellationToken ct)
    {
        var name = fileNames.TryGetValue(id, out var existing) ? existing : SyncFormat.FileName(id);
        await files.RemoveAsync(Path.Combine(directory, name), ct).ConfigureAwait(false);
        fileNames.Remove(id);
    }

    /// <summary>ファイルを読む。開けない（同期中など）ときは読めないもの（null）とする。</summary>
    private async Task<byte[]?> TryReadAsync(string filePath, CancellationToken ct)
    {
        try
        {
            return await files.ReadAsync(filePath, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
