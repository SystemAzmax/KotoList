using KotoList.Core.Models;

namespace KotoList.ViewModels.Tests;

public class TaskItemViewModelTests
{
    [Fact]
    public void 読み上げ名はタイトルにする()
    {
        var viewModel = new TaskItemViewModel(new TaskItem { Title = "牛乳を買う" }, new DateOnly(2026, 12, 11));

        viewModel.ToString().ShouldBe("牛乳を買う");

        viewModel.Title = "パンを買う";
        viewModel.ToString().ShouldBe("パンを買う");
    }
}
