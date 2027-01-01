using System.Text.Json;
using System.Text.Json.Serialization;
using KotoList.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KotoList.Sync;

/// <summary>
/// 端末の中に覚えておく、同期のための値を JSON のファイルに読み書きする。かんたんルーレットの <c>SyncDeviceStateStore</c> を元にした。
/// ファイルには、この PC を見分けるための値（<see cref="MachineKey"/>）も書き、読むときに今の PC と違えば、
/// 別の PC から移ってきたものとして、端末の ID を作り直し、同期していない状態に戻す（同期の形式 2.5）。
/// </summary>
/// <param name="filePath">ファイルのパス（データベースと同じフォルダーの <see cref="FileName"/>）。</param>
/// <param name="machineKeyProvider">この PC を見分けるための値を返す処理（取得できなければ null）。</param>
/// <param name="logger">ログ。</param>
public sealed partial class SyncDeviceStateStore(
    string filePath,
    Func<string?> machineKeyProvider,
    ILogger<SyncDeviceStateStore>? logger = null) : ISyncDeviceStateStore
{
    /// <summary>ファイルの名前。</summary>
    public const string FileName = "sync-device.json";

    /// <summary>このファイルの形式の版。</summary>
    private const int FileVersion = 1;

    private const string OneDriveTargetText = "oneDrive";

    private const string ICloudDriveTargetText = "iCloudDrive";

    /// <summary>ファイルを読めないとき（ほかのプログラムが開いているときなど）に、読み直す回数と間隔。</summary>
    private const int MaximumReadAttempts = 5;

    private static readonly TimeSpan ReadRetryDelay = TimeSpan.FromMilliseconds(100);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly ILogger log = logger ?? NullLogger<SyncDeviceStateStore>.Instance;

    public async Task<SyncDeviceState> LoadAsync(CancellationToken ct = default)
    {
        var machineKey = machineKeyProvider();
        var file = await ReadFileAsync(ct).ConfigureAwait(false);
        if (file is not null
            && SyncFormat.TryParseGuid(file.DeviceId ?? "", out var deviceId)
            && (file.MachineKey is null || machineKey is null || file.MachineKey == machineKey))
        {
            var state = new SyncDeviceState
            {
                DeviceId = deviceId,
                Target = ParseTarget(file.Target),
                SeenListIds = ParseGuids(file.SeenListIds),
                SeenTaskIds = ParseGuids(file.SeenTaskIds),
                PendingListIds = ParseGuids(file.PendingListIds),
                PendingTaskIds = ParseGuids(file.PendingTaskIds),
                LastSyncedAt = SyncTimestamp.TryParse(file.LastSyncedAt, out var last) ? last : null,
                UseLocalDataOnNextSync = file.UseLocalDataOnNextSync,
            };

            // 前の版で PC の値を書けなかったときは、今の値を書いておく
            if (file.MachineKey is null && machineKey is not null)
            {
                await SaveAsync(state, ct).ConfigureAwait(false);
            }

            return state;
        }

        if (file is not null)
        {
            LogRecreated(log);
        }

        var created = SyncDeviceState.CreateNew();
        await SaveAsync(created, ct).ConfigureAwait(false);
        return created;
    }

    public async Task SaveAsync(SyncDeviceState state, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        var file = new StateFile
        {
            FormatVersion = FileVersion,
            DeviceId = SyncFormat.IdText(state.DeviceId),
            MachineKey = machineKeyProvider(),
            Target = TargetText(state.Target),
            SeenListIds = SortedTexts(state.SeenListIds),
            SeenTaskIds = SortedTexts(state.SeenTaskIds),
            PendingListIds = SortedTexts(state.PendingListIds),
            PendingTaskIds = SortedTexts(state.PendingTaskIds),
            LastSyncedAt = state.LastSyncedAt is { } last ? SyncTimestamp.Format(last) : null,
            UseLocalDataOnNextSync = state.UseLocalDataOnNextSync,
        };

        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        Directory.CreateDirectory(directory);
        var temporary = filePath + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(file, JsonOptions), ct).ConfigureAwait(false);
        File.Move(temporary, filePath, overwrite: true);
    }

    /// <summary>
    /// ファイルを読む。無いときと、中身が壊れているときは null。
    /// 一時的に読めないだけのとき（<see cref="IOException"/>）は、作り直すと同期がオフに戻ってしまうので、例外のままにする。
    /// </summary>
    private async Task<StateFile?> ReadFileAsync(CancellationToken ct)
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        try
        {
            var json = await ReadTextAsync(ct).ConfigureAwait(false);
            var file = JsonSerializer.Deserialize<StateFile>(json, JsonOptions);
            return file?.FormatVersion == FileVersion ? file : null;
        }
        catch (JsonException)
        {
            LogBroken(log);
            return null;
        }
    }

    private async Task<string> ReadTextAsync(CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await File.ReadAllTextAsync(filePath, ct).ConfigureAwait(false);
            }
            catch (IOException ex)
            {
                if (attempt == MaximumReadAttempts)
                {
                    // 例外の文にはユーザー名を含むパスが入ることがあるので、型と HResult だけを残す
                    LogReadFailed(log, ex.GetType().FullName, ex.HResult);
                    throw;
                }
            }

            await Task.Delay(ReadRetryDelay, ct).ConfigureAwait(false);
        }
    }

    /// <summary>同期先の文字列を読む。知らない値は、同期していないものとする。</summary>
    private static SyncTarget ParseTarget(string? text) =>
        string.Equals(text, OneDriveTargetText, StringComparison.OrdinalIgnoreCase) ? SyncTarget.OneDrive
        : string.Equals(text, ICloudDriveTargetText, StringComparison.OrdinalIgnoreCase) ? SyncTarget.ICloudDrive
        : SyncTarget.Off;

    private static string? TargetText(SyncTarget target) => target switch
    {
        SyncTarget.OneDrive => OneDriveTargetText,
        SyncTarget.ICloudDrive => ICloudDriveTargetText,
        _ => null,
    };

    /// <summary>UUID の文字列の一覧を読む。読めないものは飛ばす。</summary>
    private static HashSet<Guid> ParseGuids(IEnumerable<string>? texts)
    {
        var ids = new HashSet<Guid>();
        foreach (var text in texts ?? [])
        {
            if (SyncFormat.TryParseGuid(text, out var id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>UUID の集まりを、小文字の文字列の順に並べた一覧にする。</summary>
    private static List<string> SortedTexts(IEnumerable<Guid> ids) =>
        ids.Select(SyncFormat.IdText).Order(StringComparer.Ordinal).ToList();

    [LoggerMessage(Level = LogLevel.Information, Message = "端末の ID を覚えたファイルが別の PC から移ってきたため、端末の ID を作り直します。")]
    private static partial void LogRecreated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "同期の状態のファイルが壊れているため、端末の ID を作り直します。")]
    private static partial void LogBroken(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "同期の状態のファイルを読めませんでした: {ExceptionType} (HResult 0x{HResult:X8})")]
    private static partial void LogReadFailed(ILogger logger, string? exceptionType, int hResult);

    /// <summary>ファイルの中身。</summary>
    private sealed class StateFile
    {
        [JsonPropertyName("formatVersion")]
        public int FormatVersion { get; set; }

        [JsonPropertyName("deviceId")]
        public string? DeviceId { get; set; }

        [JsonPropertyName("machineKey")]
        public string? MachineKey { get; set; }

        [JsonPropertyName("target")]
        public string? Target { get; set; }

        [JsonPropertyName("seenListIds")]
        public List<string>? SeenListIds { get; set; }

        [JsonPropertyName("seenTaskIds")]
        public List<string>? SeenTaskIds { get; set; }

        [JsonPropertyName("pendingListIds")]
        public List<string>? PendingListIds { get; set; }

        [JsonPropertyName("pendingTaskIds")]
        public List<string>? PendingTaskIds { get; set; }

        [JsonPropertyName("lastSyncedAt")]
        public string? LastSyncedAt { get; set; }

        [JsonPropertyName("useLocalDataOnNextSync")]
        public bool UseLocalDataOnNextSync { get; set; }
    }
}
