using KotoList.Core.Abstractions;
using KotoList.Core.Models;
using Windows.Foundation.Collections;
using Windows.Storage;

namespace KotoList.WinUI.Services;

/// <summary>
/// パッケージのローカル設定（<see cref="ApplicationData.LocalSettings"/>）に保存する <see cref="IAppSettings"/>。
/// </summary>
public sealed class LocalAppSettings : IAppSettings
{
    private readonly IPropertySet values = ApplicationData.Current.LocalSettings.Values;

    public AppTheme Theme
    {
        get => values[nameof(Theme)] is int value && Enum.IsDefined((AppTheme)value) ? (AppTheme)value : AppTheme.System;
        set => values[nameof(Theme)] = (int)value;
    }

    /// <summary>「Windows の設定に合わせる」は空の文字で保存する。</summary>
    public string? DisplayLanguage
    {
        get => AppDisplayLanguage.Normalize(values[nameof(DisplayLanguage)] as string);
        set => values[nameof(DisplayLanguage)] = AppDisplayLanguage.Normalize(value) ?? string.Empty;
    }

    public string? StartupListKey
    {
        get => values[nameof(StartupListKey)] as string;
        set => values[nameof(StartupListKey)] = value;
    }

    /// <summary>既定では鳴らす。</summary>
    public bool PlayCompletionSound
    {
        get => values[nameof(PlayCompletionSound)] as bool? ?? true;
        set => values[nameof(PlayCompletionSound)] = value;
    }

    /// <summary>既定では移さない（その場に残す）。</summary>
    public bool MoveCompletedTasksImmediately
    {
        get => values[nameof(MoveCompletedTasksImmediately)] as bool? ?? false;
        set => values[nameof(MoveCompletedTasksImmediately)] = value;
    }

    /// <summary>既定では出す（初めて起動したとき）。</summary>
    public bool ShowImportSuggestion
    {
        get => values[nameof(ShowImportSuggestion)] as bool? ?? true;
        set => values[nameof(ShowImportSuggestion)] = value;
    }
}
