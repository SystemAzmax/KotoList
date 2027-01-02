using KotoList.Core.Abstractions;
using NSubstitute;

namespace KotoList.ViewModels.Tests;

public class OperationErrorTests
{
    [Fact]
    public void 想定できる失敗を種類に分ける()
    {
        var database = Substitute.For<System.Data.Common.DbException>();

        OperationError.Classify(new KeyNotFoundException()).ShouldBe(OperationErrorKind.NotFound);
        OperationError.Classify(new DataLockTimeoutException(TimeSpan.FromSeconds(1))).ShouldBe(OperationErrorKind.Busy);
        OperationError.Classify(database).ShouldBe(OperationErrorKind.Storage);
        OperationError.Classify(new IOException()).ShouldBe(OperationErrorKind.Storage);
        OperationError.Classify(new UnsavedInputConflictException()).ShouldBe(OperationErrorKind.Conflict);

        // EF Core は、データベースの例外を中に入れて投げる
        OperationError.Classify(new InvalidOperationException("", database)).ShouldBe(OperationErrorKind.Storage);
    }

    [Fact]
    public void 想定していない例外は分けない()
    {
        OperationError.Classify(new InvalidOperationException()).ShouldBeNull();
        OperationError.Classify(null).ShouldBeNull();
    }
}
