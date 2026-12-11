using CommunityToolkit.Mvvm.ComponentModel;
using KotoList.Core.Models;

namespace KotoList.ViewModels;

/// <summary>一覧の 1 つのタスク。</summary>
public sealed partial class TaskItemViewModel : ObservableObject
{
    public TaskItemViewModel(TaskItem model, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        Title = model.Title;
        Update(model, today);
    }

    /// <summary>元のタスク。</summary>
    public TaskItem Model { get; private set; }

    public Guid Id => Model.Id;

    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>一覧の項目の読み上げ名（ListViewItem は、名前が無いと項目の ToString を読み上げる）。</summary>
    public override string ToString() => Title;

    [ObservableProperty]
    public partial bool IsCompleted { get; set; }

    [ObservableProperty]
    public partial bool IsImportant { get; set; }

    [ObservableProperty]
    public partial bool IsInMyDay { get; set; }

    [ObservableProperty]
    public partial DateOnly? DueDate { get; set; }

    /// <summary>保存し直したタスクで、表示を更新する（詳細ペインで変更したとき）。</summary>
    public void Update(TaskItem model, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.Id != Model.Id)
        {
            throw new ArgumentException("別のタスクでは更新できません。", nameof(model));
        }

        Model = model;
        Title = model.Title;
        IsCompleted = model.IsCompleted;
        IsImportant = model.IsImportant;
        IsInMyDay = model.MyDayDate == today;
        DueDate = model.DueDate;
    }
}
