namespace KotoList.Core.Models;

/// <summary>
/// 端末間の同期（v2）を見越した、すべてのエンティティの基底（設計書 5.1）。
/// </summary>
public abstract class SyncEntity
{
    /// <summary>ID。端末間で衝突しないよう連番は使わない（時刻順に並ぶ Version 7 の GUID）。</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>作成日時（UTC）。保存時に未設定なら自動で入る。</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>更新日時（UTC）。保存のたびに自動で更新される。</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>論理削除。削除も同期の対象にするため、通常の削除では物理削除しない。</summary>
    public bool IsDeleted { get; set; }

    /// <summary>論理削除した日時（UTC）。</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
