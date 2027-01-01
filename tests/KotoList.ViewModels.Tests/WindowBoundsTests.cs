namespace KotoList.ViewModels.Tests;

public class WindowBoundsTests
{
    [Theory]
    [InlineData(1.0, 100, 50, 1200, 780)] // そのまま
    [InlineData(1.25, 100, 50, 1500, 975)] // 拡大率を掛ける
    [InlineData(1.5, 120, 0, 1800, 1032)] // 下と右にはみ出すので、高さを縮めて左上に寄せる
    [InlineData(3.0, 0, 0, 1920, 1032)] // 作業領域いっぱい
    public void FitInitial_拡大率を掛け_作業領域に収める(double scale, int x, int y, int width, int height)
    {
        WindowBounds.FitInitial(scale == 1.5 ? 400 : 100, 50, 1200, 780, scale, new WindowBounds(0, 0, 1920, 1032))
            .ShouldBe(new WindowBounds(x, y, width, height));
    }

    [Fact]
    public void FitInitial_左や上にある別のモニターでも_その作業領域に収める()
    {
        WindowBounds.FitInitial(-2000, -100, 1200, 780, 1, new WindowBounds(-1280, 0, 1280, 720))
            .ShouldBe(new WindowBounds(-1280, 0, 1200, 720));
    }
}
