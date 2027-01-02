using CommunityToolkit.Mvvm.ComponentModel;
using KotoList.Core.Domain;
using KotoList.Core.Models;

namespace KotoList.ViewModels;

/// <summary>詳細ペインの 1 つのステップ。</summary>
public sealed partial class TaskStepViewModel : ObservableObject
{
    public TaskStepViewModel(TaskStep model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Id = model.Id;
        SavedTitle = new SavedText(model.Title, InputText.SingleLine);
        Title = SavedTitle.Saved;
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

    /// <summary>タイトルの保存の状態。</summary>
    internal SavedText SavedTitle { get; }

    /// <summary>入力したタイトルが、まだ保存されていないか。</summary>
    internal bool HasUnsavedInput => SavedTitle.HasInput(Title);
}
