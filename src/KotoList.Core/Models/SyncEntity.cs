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

    /// <summary>
    /// 最後に変えた端末の ID（同期の形式 2.5。<c>UpdatedAt</c> が同じときの決め手に使う）。
    /// この端末で変えたときは null にする（同期のファイルに書くときに、この端末の ID を入れる）。
    /// ほかの端末から受け取った変更だけが、その端末の ID を持つ。ステップは使わない（親のタスクで判断する）。
    /// </summary>
    public Guid? UpdatedBy { get; set; }

    /// <summary>論理削除。削除も同期の対象にするため、通常の削除では物理削除しない。</summary>
    public bool IsDeleted { get; set; }

    /// <summary>論理削除した日時（UTC）。</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
