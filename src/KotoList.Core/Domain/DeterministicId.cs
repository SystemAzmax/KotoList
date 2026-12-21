using System.Security.Cryptography;
using System.Text;

namespace KotoList.Core.Domain;

/// <summary>
/// 元になる値から、いつも同じになる ID（UUID v5。RFC 9562 の 5.5）を作る。
/// 2 台の端末で同じものを別々に作っても同じ ID になり、同期で 1 つにまとまる（同期の形式 3.6、3.7）。
/// </summary>
public static class DeterministicId
{
    /// <summary>
    /// ことリストの ID を作るときの名前空間。値を変えると、前に作った ID と合わなくなるので変えない。
    /// </summary>
    public static readonly Guid KotoListNamespace = new("6f2c1d0e-8b4a-4c57-9e13-2a7d5b9c4f80");

    /// <summary>
    /// 繰り返しのタスクを完了したときに作る、次の回の ID（同期の形式 3.6）。
    /// 名前は、完了したタスクの ID の小文字の文字列。
    /// </summary>
    public static Guid ForNextOccurrence(Guid completedTaskId) =>
        Create(KotoListNamespace, completedTaskId.ToString("D"));

    /// <summary>
    /// 取り込んだタスクの ID（同期の形式 3.7）。名前は「<c>取り込み元:</c>」と取り込み元のタスクの ID。
    /// </summary>
    public static Guid ForImportedTask(string source, string sourceId) =>
        Create(KotoListNamespace, $"{source}:{sourceId}");

    /// <summary>
    /// 取り込んだリストの ID（同期の形式 3.7）。名前は「<c>取り込み元-list:</c>」と取り込み元のリストの ID。
    /// </summary>
    public static Guid ForImportedList(string source, string sourceId) =>
        Create(KotoListNamespace, $"{source}-list:{sourceId}");

    /// <summary>UUID v5 を作る（名前は UTF-8 にして SHA-1 のハッシュを取る）。</summary>
    /// <param name="namespaceId">名前空間。</param>
    /// <param name="name">名前。</param>
    public static Guid Create(Guid namespaceId, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        Span<byte> namespaceBytes = stackalloc byte[16];
        namespaceId.TryWriteBytes(namespaceBytes, bigEndian: true, out _);
        var nameBytes = Encoding.UTF8.GetBytes(name);

        var input = new byte[namespaceBytes.Length + nameBytes.Length];
        namespaceBytes.CopyTo(input);
        nameBytes.CopyTo(input.AsSpan(namespaceBytes.Length));

        Span<byte> hash = stackalloc byte[SHA1.HashSizeInBytes];
        SHA1.HashData(input, hash);

        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50); // 版（5）
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // 種類（RFC 9562）
        return new Guid(bytes, bigEndian: true);
    }
}
