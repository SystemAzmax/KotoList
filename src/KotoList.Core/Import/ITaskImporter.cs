namespace KotoList.Core.Import;

/// <summary>
/// 他のアプリからのタスクの取り込み（設計書 9 章）。実装は KotoList.Import.MsTodo。
/// </summary>
public interface ITaskImporter
{
    /// <summary>取り込めるリストとタスク数を調べる（サインインが必要なら、ここでサインインする）。</summary>
    Task<ImportPreview> PreviewAsync(CancellationToken ct = default);

    /// <summary>取り込みを実行する。</summary>
    Task<ImportResult> ImportAsync(ImportOptions options, IProgress<ImportProgress>? progress, CancellationToken ct = default);
}

/// <summary>取り込みのプレビュー。</summary>
public sealed record ImportPreview(IReadOnlyList<ImportListPreview> Lists)
{
    public int TotalTaskCount => Lists.Sum(l => l.TaskCount);
}

/// <summary>取り込み元の 1 つのリスト。</summary>
/// <param name="SourceId">取り込み元でのリストの ID。</param>
/// <param name="Name">リスト名。</param>
/// <param name="TaskCount">タスク数（完了済みを含む）。</param>
/// <param name="CompletedTaskCount">そのうち完了済みの数。</param>
public sealed record ImportListPreview(string SourceId, string Name, int TaskCount, int CompletedTaskCount);

/// <summary>同じ取り込み元 ID のタスクが既にあるときの扱い。</summary>
public enum DuplicateHandling
{
    /// <summary>取り込まない。</summary>
    Skip = 0,

    /// <summary>取り込み元の内容で上書きする。</summary>
    Overwrite = 1,
}

/// <summary>取り込みの指定。</summary>
/// <param name="ListSourceIds">取り込むリストの、取り込み元での ID。</param>
/// <param name="IncludeCompleted">完了済みのタスクも取り込むか。</param>
/// <param name="OnDuplicate">既に取り込んだタスクの扱い。</param>
public sealed record ImportOptions(
    IReadOnlyCollection<string> ListSourceIds,
    bool IncludeCompleted,
    DuplicateHandling OnDuplicate = DuplicateHandling.Skip);

/// <summary>取り込みの進み具合。</summary>
public sealed record ImportProgress(int ProcessedTaskCount, int TotalTaskCount, string? CurrentListName);

/// <summary>取り込みの結果。</summary>
public sealed record ImportResult(
    int ImportedListCount,
    int ImportedTaskCount,
    int SkippedTaskCount,
    IReadOnlyList<ImportWarning> Warnings);

/// <summary>取り込みの警告の種類。画面に出す文言は UI 側で、表示言語に合わせて決める。</summary>
public enum ImportWarningKind
{
    /// <summary>対応していない繰り返しのパターン。繰り返しなしで取り込んだ。</summary>
    UnsupportedRecurrence = 0,

    /// <summary>日付・日時を読み取れなかった。その項目は空で取り込んだ。</summary>
    InvalidDateTime = 1,
}

/// <summary>取り込みで、そのままでは取り込めなかった項目。</summary>
/// <param name="Kind">警告の種類。</param>
/// <param name="TaskTitle">対象のタスク名。</param>
/// <param name="Detail">補足（取り込み元の値など）。</param>
public sealed record ImportWarning(ImportWarningKind Kind, string? TaskTitle = null, string? Detail = null);
