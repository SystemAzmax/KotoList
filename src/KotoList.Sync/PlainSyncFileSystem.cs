namespace KotoList.Sync;

/// <summary>
/// ふつうのフォルダー（OneDrive のクライアントが同期するフォルダーなど）を読み書きする。
/// かんたんルーレットの Windows 版の <c>PlainSyncFileSystem</c> を元にした。
/// </summary>
public sealed class PlainSyncFileSystem : ISyncFileSystem
{
    /// <summary>一時ファイルの名前の先頭（ほかの端末は、決まった名前に合わないので読まない）。</summary>
    private const string TemporaryPrefix = ".";

    /// <summary>一時ファイルの名前の末尾。</summary>
    private const string TemporarySuffix = ".tmp";

    public Task<IReadOnlyList<string>> GetFileNamesAsync(string directory, CancellationToken ct = default)
    {
        if (!Directory.Exists(directory))
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        IReadOnlyList<string> names = Directory.EnumerateFiles(directory)
            .Select(Path.GetFileName)
            .OfType<string>()
            .ToList();
        return Task.FromResult(names);
    }

    public async Task<byte[]?> ReadAsync(string path, CancellationToken ct = default)
    {
        try
        {
            return await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public async Task WriteAsync(byte[] data, string path, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        var directory = Path.GetDirectoryName(path)
            ?? throw new ArgumentException("フォルダーが分からないパスです。", nameof(path));
        Directory.CreateDirectory(directory);

        var temporary = Path.Combine(
            directory,
            TemporaryPrefix + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + TemporarySuffix);
        try
        {
            await File.WriteAllBytesAsync(temporary, data, ct).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    public Task RemoveAsync(string path, CancellationToken ct = default)
    {
        try
        {
            File.Delete(path); // 無ければ何もしない
        }
        catch (DirectoryNotFoundException)
        {
            // フォルダーも無い
        }

        return Task.CompletedTask;
    }

    /// <summary>書きかけの一時ファイルを、できれば消す。</summary>
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 消せなくても、名前が決まりに合わないので読まれない
        }
    }
}
