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
        IsCompleted = model.IsCompleted;
        IsImportant = model.IsImportant;
        IsInMyDay = model.MyDayDate == today;
    }

    /// <summary>元のタスク。</summary>
    public TaskItem Model { get; }

    public Guid Id => Model.Id;

    public DateOnly? DueDate => Model.DueDate;

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial bool IsCompleted { get; set; }

    [ObservableProperty]
    public partial bool IsImportant { get; set; }

    [ObservableProperty]
    public partial bool IsInMyDay { get; set; }
}
