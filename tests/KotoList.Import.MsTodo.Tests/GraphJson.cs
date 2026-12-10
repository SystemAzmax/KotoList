using Microsoft.Kiota.Abstractions.Serialization;
using Microsoft.Kiota.Serialization.Json;

namespace KotoList.Import.MsTodo.Tests;

/// <summary>
/// Graph のレスポンスの JSON（見本）を、Graph SDK と同じ方法（Kiota）でモデルにする（設計書 12 章）。
/// </summary>
internal static class GraphJson
{
    static GraphJson()
    {
        // GraphServiceClient を作ると登録されるものを、テストでは自分で登録する
        ParseNodeFactoryRegistry.DefaultInstance.ContentTypeAssociatedFactories.TryAdd("application/json", new JsonParseNodeFactory());
    }

    public static Task<T?> ParseAsync<T>(string json, ParsableFactory<T> factory)
        where T : IParsable =>
        KiotaJsonSerializer.DeserializeAsync(json, factory, TestContext.Current.CancellationToken);
}
