namespace KotoList.Sync;

/// <summary>同期フォルダーのファイルを読めない理由。</summary>
public enum SyncReadErrorKind
{
    /// <summary>JSON として読めない、または決まりに合わない（必要なキーが無い、ID や日時が読めない）。</summary>
    InvalidFormat,

    /// <summary>形式の版が新しい（アプリの更新が必要。読まず、上書きもしない）。</summary>
    NewerFormatVersion,

    /// <summary><c>format.json</c> の <c>app</c> が <c>KotoList</c> でない（同期フォルダーとして使わない）。</summary>
    NotKotoListFolder,
}

/// <summary>同期フォルダーのファイルを読めなかったことを表す例外。</summary>
/// <param name="kind">読めない理由。</param>
/// <param name="message">理由の説明（ログ用。ファイルの中身やタスクの名前は入れない）。</param>
public sealed class SyncFormatException(SyncReadErrorKind kind, string message) : Exception(message)
{
    /// <summary>読めない理由。</summary>
    public SyncReadErrorKind Kind { get; } = kind;
}
