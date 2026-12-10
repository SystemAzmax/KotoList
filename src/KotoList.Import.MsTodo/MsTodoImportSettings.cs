namespace KotoList.Import.MsTodo;

/// <summary>To Do の取り込みの設定。</summary>
public sealed class MsTodoImportSettings
{
    /// <summary>
    /// Microsoft Entra ID に登録したアプリのクライアント ID。
    /// 個人の Microsoft アカウントと職場・学校アカウントの両方を受け付ける設定で登録する（設計書 9.1）。
    /// </summary>
    public string ClientId { get; set; } = "";

    /// <summary>テナント。両方のアカウントを受け付けるため既定は "common"。</summary>
    public string Tenant { get; set; } = "common";

    /// <summary>要求するスコープ。読み取りだけで、書き込みの権限は要求しない。</summary>
    public IReadOnlyList<string> Scopes { get; set; } = ["Tasks.Read"];

    /// <summary>サインイン画面の親にするウィンドウのハンドルを返す（WAM で必要）。</summary>
    public Func<nint>? ParentWindowProvider { get; set; }

    /// <summary>期限の日付を求めるタイムゾーン。</summary>
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Local;

    /// <summary>To Do の取り込みを使えるか（To Do の提供終了後にメニューから外すための機能フラグ。設計書 9.3）。</summary>
    public bool IsEnabled { get; set; } = true;
}
