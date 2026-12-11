using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;
using Microsoft.Kiota.Abstractions.Authentication;

namespace KotoList.Import.MsTodo;

/// <summary>
/// MSAL（パブリック クライアント、WAM ブローカー）でアクセス トークンを取る（設計書 9.1）。
/// Graph SDK の認証に使う。
/// </summary>
public sealed class MsalAccessTokenProvider : IAccessTokenProvider
{
    private readonly MsTodoImportSettings settings;
    private readonly Lazy<IPublicClientApplication> app;

    public MsalAccessTokenProvider(MsTodoImportSettings settings)
    {
        this.settings = settings;
        app = new Lazy<IPublicClientApplication>(CreateApplication);
    }

    public AllowedHostsValidator AllowedHostsValidator { get; } = new(["graph.microsoft.com"]);

    public async Task<string> GetAuthorizationTokenAsync(
        Uri uri,
        Dictionary<string, object>? additionalAuthenticationContext = null,
        CancellationToken cancellationToken = default)
    {
        var pca = app.Value;
        var scopes = settings.Scopes;

        // 前回サインインしたアカウント、無ければ Windows にサインインしているアカウントで、画面を出さずに取る
        var cachedAccount = (await pca.GetAccountsAsync().ConfigureAwait(false)).FirstOrDefault();
        var account = cachedAccount ?? PublicClientApplication.OperatingSystemAccount;
        try
        {
            var silent = await pca.AcquireTokenSilent(scopes, account)
                .ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return silent.AccessToken;
        }
        catch (Exception ex) when (ex is MsalUiRequiredException
            // Windows のアカウントで試すのは、使えれば画面を省けるというだけなので、
            // サービスに断られたときも（To Do の無いアカウントなど）サインインの画面で選び直してもらう
            || (cachedAccount is null && ex is MsalServiceException))
        {
            var builder = pca.AcquireTokenInteractive(scopes);
            if (settings.ParentWindowProvider is { } parent)
            {
                builder = builder.WithParentActivityOrWindow(parent());
            }

            var interactive = await builder.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return interactive.AccessToken;
        }
    }

    /// <summary>サインアウトする（キャッシュしたアカウントを消す）。</summary>
    public async Task SignOutAsync()
    {
        if (!app.IsValueCreated)
        {
            return;
        }

        foreach (var account in await app.Value.GetAccountsAsync().ConfigureAwait(false))
        {
            await app.Value.RemoveAsync(account).ConfigureAwait(false);
        }
    }

    private IPublicClientApplication CreateApplication()
    {
        if (string.IsNullOrWhiteSpace(settings.ClientId))
        {
            throw new InvalidOperationException("Microsoft Entra ID のクライアント ID が設定されていません。");
        }

        return PublicClientApplicationBuilder.Create(settings.ClientId)
            .WithAuthority(AzureCloudInstance.AzurePublic, settings.Tenant)
            .WithDefaultRedirectUri()
            .WithBroker(new BrokerOptions(BrokerOptions.OperatingSystems.Windows) { Title = "KotoList" })
            .Build();
    }
}
