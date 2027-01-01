namespace KotoList.ViewModels;

/// <summary>ウィンドウの位置と大きさ（画面のピクセル）。</summary>
public readonly record struct WindowBounds(int X, int Y, int Width, int Height)
{
    /// <summary>
    /// 起動したときの位置と大きさを決める。大きさには拡大率を掛け、作業領域（タスク バーを除いた所）からはみ出さないようにする。
    /// </summary>
    /// <param name="x">Windows が決めた位置。</param>
    /// <param name="y">Windows が決めた位置。</param>
    /// <param name="width">拡大率 100% のときの幅。</param>
    /// <param name="height">拡大率 100% のときの高さ。</param>
    /// <param name="scale">画面の拡大率（100% なら 1）。</param>
    /// <param name="workArea">画面の作業領域。</param>
    public static WindowBounds FitInitial(int x, int y, int width, int height, double scale, WindowBounds workArea)
    {
        var fittedWidth = Math.Min((int)Math.Round(width * scale), workArea.Width);
        var fittedHeight = Math.Min((int)Math.Round(height * scale), workArea.Height);
        return new(
            Math.Clamp(x, workArea.X, workArea.X + workArea.Width - fittedWidth),
            Math.Clamp(y, workArea.Y, workArea.Y + workArea.Height - fittedHeight),
            fittedWidth,
            fittedHeight);
    }
}
