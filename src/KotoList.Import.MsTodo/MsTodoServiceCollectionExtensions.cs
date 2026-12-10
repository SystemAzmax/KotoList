using KotoList.Core.Import;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Graph;
using Microsoft.Kiota.Abstractions.Authentication;

namespace KotoList.Import.MsTodo;

/// <summary>To Do の取り込みの DI 登録。</summary>
public static class MsTodoServiceCollectionExtensions
{
    public static IServiceCollection AddKotoListMsTodoImport(this IServiceCollection services, Action<MsTodoImportSettings> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var settings = new MsTodoImportSettings();
        configure(settings);

        services.AddSingleton(settings);
        services.AddSingleton<MsalAccessTokenProvider>();
        services.AddSingleton(sp => new GraphServiceClient(
            new BaseBearerTokenAuthenticationProvider(sp.GetRequiredService<MsalAccessTokenProvider>())));
        services.AddSingleton<IMsTodoSource, GraphMsTodoSource>();
        services.AddSingleton<ITaskImporter, MsTodoImporter>();
        return services;
    }
}
