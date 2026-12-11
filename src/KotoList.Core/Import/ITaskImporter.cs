namespace KotoList.Core.Import;

/// <summary>
/// 他のアプリからのタスクの取り込み（設計書 9 章）。実装は KotoList.Import.MsTodo。
/// </summary>
public interface ITaskImporter
{
    /// <summary>
    /// 取り込めるリストと、未完了のタスク数を調べる（サインインが必要なら、ここでサインインする）。
    /// 完了済みのタスクは何千件にもなることがあるので、ここでは読まず、取り込むときに読む。
    /// </summary>
    /// <param name="progress">それまでに読み込んだタスクの数を知らせる。</param>
    Task<ImportPreview> PreviewAsync(IProgress<int>? progress, CancellationToken ct = default);

    /// <summary>取り込みを実行する。</summary>
    Task<ImportResult> ImportAsync(ImportOptions options, IProgress<ImportProgress>? progress, CancellationToken ct = default);
}

/// <summary>取り込みのプレビュー。</summary>
/// <param name="Lists">取り込めるリスト。</param>
/// <param name="AlreadyImportedTaskCount">ことリストにある、前に同じ取り込み元から取り込んだタスクの数。</param>
public sealed record ImportPreview(IReadOnlyList<ImportListPreview> Lists, int AlreadyImportedTaskCount = 0)
{
    public int TotalOpenTaskCount => Lists.Sum(l => l.OpenTaskCount);
}

/// <summary>取り込み元の 1 つのリスト。</summary>
/// <param name="SourceId">取り込み元でのリストの ID。</param>
/// <param name="Name">リスト名。</param>
/// <param name="OpenTaskCount">未完了のタスク数。</param>
/// <param name="IsDefault">取り込み元の既定のリスト（To Do の「タスク」）か。ことリストの既定のリストに取り込む。</param>
public sealed record ImportListPreview(string SourceId, string Name, int OpenTaskCount, bool IsDefault = false);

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
/// <param name="ProcessedTaskCount">取り込んだタスクの数。</param>
/// <param name="TotalTaskCount">取り込むタスクの数。</param>
/// <param name="CurrentListName">取り込んでいるリストの名前。</param>
/// <param name="LoadedTaskCount">
/// 取り込む前に、タスク（完了済みなど）を読み込んでいるときだけ、それまでに読み込んだ数。読み込み中は全体の数がまだわからない。
/// </param>
public sealed record ImportProgress(int ProcessedTaskCount, int TotalTaskCount, string? CurrentListName, int? LoadedTaskCount = null);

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

/// <summary>取り込みが失敗した理由。画面に出す文言は UI 側で、表示言語に合わせて決める。</summary>
public enum ImportErrorKind
{
    /// <summary>取り込みの設定が済んでいない（Microsoft Entra ID のクライアント ID が無いなど）。</summary>
    NotConfigured = 0,

    /// <summary>サインインを取り消した。</summary>
    SignInCanceled = 1,

    /// <summary>サインインできなかった。</summary>
    SignInFailed = 2,

    /// <summary>インターネットに接続できなかった。</summary>
    ConnectionFailed = 3,

    /// <summary>取り込み元のサービスがエラーを返した。</summary>
    ServiceError = 4,
}

/// <summary>取り込みが失敗した。</summary>
public sealed class ImportException : Exception
{
    public ImportException()
        : this(ImportErrorKind.ServiceError)
    {
    }

    public ImportException(string message)
        : base(message)
    {
    }

    public ImportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ImportException(ImportErrorKind kind, Exception? innerException = null)
        : base($"取り込みに失敗しました: {kind}", innerException)
    {
        Kind = kind;
    }

    /// <summary>失敗した理由。</summary>
    public ImportErrorKind Kind { get; }
}
