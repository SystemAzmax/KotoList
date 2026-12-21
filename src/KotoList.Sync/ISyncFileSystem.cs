namespace KotoList.Sync;

/// <summary>
/// 同期フォルダーのファイルの読み書き。テストや、OneDrive 以外の同期先（iOS 版の Graph、iCloud Drive）で差し替える。
/// 「無いフォルダー」「無いファイル」「もう無いファイルを消す」はエラーにしない（空・null・成功）。
/// </summary>
public interface ISyncFileSystem
{
    /// <summary>フォルダーの中のファイル名を返す。フォルダーが無ければ空。</summary>
    /// <param name="directory">フォルダーのパス。</param>
    Task<IReadOnlyList<string>> GetFileNamesAsync(string directory, CancellationToken ct = default);

    /// <summary>ファイルの中身を読む。無ければ null。</summary>
    /// <param name="path">ファイルのパス。</param>
    Task<byte[]?> ReadAsync(string path, CancellationToken ct = default);

    /// <summary>
    /// ファイルを書く。途中のファイルをほかの端末に読ませないよう、同じフォルダーに <c>.</c> で始まる
    /// 一時ファイルを書いてから名前を変える。フォルダーが無ければ作る。
    /// </summary>
    /// <param name="data">ファイルの中身。</param>
    /// <param name="path">ファイルのパス。</param>
    Task WriteAsync(byte[] data, string path, CancellationToken ct = default);

    /// <summary>ファイルを消す。無ければ何もしない。</summary>
    /// <param name="path">ファイルのパス。</param>
    Task RemoveAsync(string path, CancellationToken ct = default);
}
