namespace KotoList.Core.Models;

/// <summary>AI 連携の書くツールを使えるか（docs\ことリスト MCPサーバーの設計メモ.md の 6 章）。</summary>
public enum AiToolsLicenseState
{
    /// <summary>使える。</summary>
    Licensed,

    /// <summary>使えない（購入していない。返金などで無くなったときも含む）。</summary>
    NotLicensed,

    /// <summary>確かめられなかった（ストアのエラーなど）。使えないとは決め付けないが、書かない。</summary>
    Unknown,
}

/// <summary>AI 連携のアドオンを購入した結果。</summary>
public enum AiToolsPurchaseResult
{
    /// <summary>購入した。</summary>
    Succeeded,

    /// <summary>すでに購入していた。</summary>
    AlreadyPurchased,

    /// <summary>利用者がやめた。</summary>
    Canceled,

    /// <summary>ストアにつながらないなど、購入できなかった。</summary>
    Failed,
}
