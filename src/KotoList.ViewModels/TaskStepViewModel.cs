using CommunityToolkit.Mvvm.ComponentModel;
using KotoList.Core.Models;

namespace KotoList.ViewModels;

/// <summary>詳細ペインの 1 つのステップ。</summary>
public sealed partial class TaskStepViewModel : ObservableObject
{
    public TaskStepViewModel(TaskStep model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Id = model.Id;
        Title = model.Title;
        SavedTitle = model.Title;
        IsCompleted = model.IsCompleted;
    }

    public Guid Id { get; }

    /// <summary>タイトル（編集中の値）。</summary>
    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial bool IsCompleted { get; set; }

    /// <summary>完了の切り替えに失敗したとき、チェックの表示を今の値に戻すために呼ぶ。</summary>
    internal void RefreshIsCompleted() => OnPropertyChanged(nameof(IsCompleted));

    /// <summary>保存済みのタイトル。編集を取り消すときに戻す。</summary>
    internal string SavedTitle { get; set; }
}
