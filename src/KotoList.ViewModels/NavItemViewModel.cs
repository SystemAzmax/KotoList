using CommunityToolkit.Mvvm.ComponentModel;
using KotoList.Core.Models;

namespace KotoList.ViewModels;

/// <summary>
/// ナビゲーションの 1 項目（スマートリスト、またはユーザーのリスト）。
/// </summary>
public sealed partial class NavItemViewModel : ObservableObject
{
    private NavItemViewModel(SmartListKind? smartList, TaskList? list)
    {
        SmartList = smartList;
        List = list;
        Name = list?.Name ?? "";
    }

    /// <summary>スマートリストのとき、その種類。</summary>
    public SmartListKind? SmartList { get; }

    /// <summary>ユーザーのリストのとき、そのリスト。</summary>
    public TaskList? List { get; }

    /// <summary>ユーザーのリストの ID。スマートリストなら null。</summary>
    public Guid? ListId => List?.Id;

    /// <summary>
    /// 表示名。ユーザーのリストはリスト名。
    /// スマートリストは空で、表示言語に合わせた名前は UI 側で <see cref="SmartList"/> から決める。
    /// </summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    public bool IsSmartList => SmartList is not null;

    /// <summary>
    /// 設定に保存するときのキー（<see cref="Core.Abstractions.IAppSettings.StartupListKey"/>）。
    /// スマートリストは種類の名前、ユーザーのリストは ID。
    /// </summary>
    public string Key => SmartList?.ToString() ?? List!.Id.ToString("D");

    public static NavItemViewModel ForSmartList(SmartListKind kind) => new(kind, null);

    public static NavItemViewModel ForList(TaskList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return new(null, list);
    }
}
