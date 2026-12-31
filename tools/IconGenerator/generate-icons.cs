#:property TargetFramework=net10.0-windows
#:property UseWPF=true
#:property PublishAot=false

// ことリストのアプリアイコンを作るスクリプト。
// 図形（角丸の四角、円、線、グラデーション）だけで描いており、外部の画像、フォント、素材は使っていない。
// 絵柄: 青緑の角丸の四角に白いカードを置き、チェック済みの行 2 つと、未完了の行 1 つを並べる。
//
// 使い方（.NET 10 SDK のファイルベース実行）:
//   dotnet run tools/IconGenerator/generate-icons.cs -- <出力フォルダー>
//   dotnet run tools/IconGenerator/generate-icons.cs -- --package src/KotoList.WinUI/Assets
//   dotnet run tools/IconGenerator/generate-icons.cs -- --addon artifacts/store-images
//
// 出力先だけを指定したとき: KotoList.ico（16～256px）、256px と 1024px の PNG、確認用の preview.png
// --package: ストア版のパッケージ画像（67 枚。種類と大きさは StoreReleaseKit の build-package-images.ps1 と同じ）と
//            exe とウィンドウ用の KotoList.ico を作る。確認用の %TEMP%\KotoListIcon\preview-package.png も作る。
// --addon: ストアのアドオン「AI 連携」のアイコン（addon-ai-tools.png。300×300）を作る。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

bool package = args.Length > 0 && args[0] == "--package";
bool addOn = args.Length > 0 && args[0] == "--addon";
string outDir = package || addOn
    ? (args.Length > 1 ? args[1] : throw new ArgumentException($"{args[0]} の後に出力フォルダーを指定してください。"))
    : args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
Directory.CreateDirectory(outDir);

var thread = new Thread(() =>
{
    if (package)
    {
        IconFactory.RunPackage(outDir);
    }
    else if (addOn)
    {
        IconFactory.RunAddOn(outDir);
    }
    else
    {
        IconFactory.Run(outDir);
    }
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();

static class IconFactory
{
    static readonly int[] IcoSizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];

    public static void Run(string outDir)
    {
        WriteIco(Path.Combine(outDir, "KotoList.ico"));
        SavePng(Render(DrawIcon, 256), Path.Combine(outDir, "KotoList-256.png"));
        SavePng(Render(DrawIcon, 1024), Path.Combine(outDir, "KotoList-1024.png"));
        SavePng(RenderPreview(), Path.Combine(outDir, "preview.png"));
        Console.WriteLine("done: " + outDir);
    }

    // ---------- ストアのアドオンのアイコン ----------

    /// <summary>アドオンのアイコンの大きさ。Partner Center は、ちょうど 300×300 の PNG だけを受け取る。</summary>
    const int AddOnIconSize = 300;

    public static void RunAddOn(string outDir)
    {
        string path = Path.Combine(outDir, "addon-ai-tools.png");
        SavePng(Render(DrawAddOnIcon, AddOnIconSize), path);
        Console.WriteLine("done: " + path);
    }

    /// <summary>AI 連携: アプリのアイコンの右下に、紫の丸ときらめきの印（AI）を付ける。</summary>
    static void DrawAddOnIcon(DrawingContext dc, double s)
    {
        DrawIcon(dc, s);

        // 座標は 256 x 256 のもの
        dc.PushTransform(new ScaleTransform(s / 256, s / 256));
        var center = new Point(191, 191);
        dc.DrawEllipse(Solid(Colors.White), null, center, 62, 62);
        dc.DrawEllipse(Stops(new Point(0, 0), new Point(1, 1), (0, C(0xFF8B5CF6)), (1, C(0xFFDB2777))), null, center, 55, 55);
        Sparkle(184, 197, 36);
        Sparkle(217, 163, 15);
        dc.Pop();

        // 4 つの角がとがった星。へこんだ辺は、中心の近くに引き寄せた曲線で描く
        void Sparkle(double x, double y, double r)
        {
            double c = r * 0.14;
            dc.DrawGeometry(Solid(Colors.White), null, Geometry.Parse(FormattableString.Invariant(
                $"M {x},{y - r} Q {x + c},{y - c} {x + r},{y} Q {x + c},{y + c} {x},{y + r} Q {x - c},{y + c} {x - r},{y} Q {x - c},{y - c} {x},{y - r} Z")));
        }
    }

    // ---------- ストア版のパッケージ画像 ----------

    static readonly int[] Scales = [100, 125, 150, 200, 400];

    public static void RunPackage(string outDir)
    {
        var saved = new List<string>();
        void Save(BitmapSource bitmap, string name)
        {
            string path = Path.Combine(outDir, name);
            SavePng(bitmap, path);
            saved.Add(path);
        }

        static int Scaled(int size, int scale) => (int)Math.Round(size * scale / 100.0, MidpointRounding.AwayFromZero);

        // アプリのアイコン（Square44x44Logo）: 表示スケールごとの画像と、大きさごとの画像（プレートあり・なし・ライト テーマ用）
        foreach (int scale in Scales)
        {
            Save(Render(DrawIcon, Scaled(44, scale)), $"Square44x44Logo.scale-{scale}.png");
        }

        foreach (int size in new[] { 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256 })
        {
            BitmapSource icon = Render(DrawIcon, size);
            foreach (string suffix in new[] { "", "_altform-unplated", "_altform-lightunplated" })
            {
                Save(icon, $"Square44x44Logo.targetsize-{size}{suffix}.png");
            }
        }

        // パッケージのロゴ（StoreLogo）
        foreach (int scale in Scales)
        {
            Save(Render(DrawIcon, Scaled(50, scale)), $"StoreLogo.scale-{scale}.png");
        }

        // 中タイル、ワイド タイル、スプラッシュ画面: 画像の高さの半分の大きさのアイコンを、透明な画像の中央に置く
        foreach (var (name, width, height) in new[] { ("Square150x150Logo", 150, 150), ("Wide310x150Logo", 310, 150), ("SplashScreen", 620, 300) })
        {
            foreach (int scale in Scales)
            {
                int w = Scaled(width, scale), h = Scaled(height, scale);
                Save(RenderCentered(DrawIcon, w, h, TileIconSize(h)), $"{name}.scale-{scale}.png");
            }
        }

        // exe とウィンドウのアイコン
        WriteIco(Path.Combine(outDir, "KotoList.ico"));

        string[] previewNames =
        [
            "Square44x44Logo.targetsize-16_altform-unplated.png", "Square44x44Logo.targetsize-24_altform-unplated.png",
            "Square44x44Logo.targetsize-32_altform-unplated.png", "Square44x44Logo.targetsize-48_altform-unplated.png",
            "StoreLogo.scale-100.png", "Square150x150Logo.scale-100.png", "Wide310x150Logo.scale-100.png", "SplashScreen.scale-100.png",
        ];
        string previewPath = Path.Combine(Path.GetTempPath(), "KotoListIcon", "preview-package.png");
        Directory.CreateDirectory(Path.GetDirectoryName(previewPath)!);
        SavePng(RenderPackagePreview([.. previewNames.Select(n => Path.Combine(outDir, n))]), previewPath);
        Console.WriteLine($"done: {saved.Count} images and KotoList.ico in {outDir}");
        Console.WriteLine("preview: " + previewPath);
    }

    /// <summary>上下の余白が同じになるよう、画像の高さとの差を偶数にする。</summary>
    static int TileIconSize(int height)
    {
        int size = (int)Math.Round(height / 2.0, MidpointRounding.AwayFromZero);
        return (height - size) % 2 == 0 ? size : size + 1;
    }

    /// <summary>指定の大きさで描いたアイコンを、透明な画像の中央に拡大縮小せずに置く。</summary>
    static BitmapSource RenderCentered(Action<DrawingContext, double> draw, int width, int height, int iconSize)
    {
        BitmapSource icon = Render(draw, iconSize);
        int stride = iconSize * 4;
        byte[] iconPixels = new byte[stride * iconSize];
        icon.CopyPixels(iconPixels, stride, 0);

        var canvas = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        canvas.WritePixels(new Int32Rect((width - iconSize) / 2, (height - iconSize) / 2, iconSize, iconSize), iconPixels, stride, 0);
        canvas.Freeze();
        return canvas;
    }

    /// <summary>確認用: 画像を白・濃い灰色・薄い灰色の背景に並べる（64px 以下は 4 倍に拡大）。</summary>
    static RenderTargetBitmap RenderPackagePreview(string[] files)
    {
        const int pad = 12;
        Color[] backgrounds = [Colors.White, C(0xFF202020), C(0xFFF3F3F3)];
        var images = files.Select(f => (BitmapSource)BitmapFrame.Create(new Uri(Path.GetFullPath(f)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)).ToList();
        int Zoom(BitmapSource b) => b.PixelWidth <= 64 ? 4 : 1;
        int width = pad + images.Sum(b => b.PixelWidth * Zoom(b) + pad * 3);
        int cellHeight = images.Max(b => b.PixelHeight * Zoom(b) + pad * 2);
        int height = pad + backgrounds.Length * (cellHeight + pad);

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Solid(C(0xFF808080)), null, new Rect(0, 0, width, height));
            for (int row = 0; row < backgrounds.Length; row++)
            {
                double x = pad, y = pad + row * (cellHeight + pad);
                foreach (BitmapSource image in images)
                {
                    int z = Zoom(image), cellWidth = image.PixelWidth * z + pad * 2;
                    dc.DrawRectangle(Solid(backgrounds[row]), null, new Rect(x, y, cellWidth, cellHeight));
                    dc.DrawImage(image, new Rect(x + pad, y + (cellHeight - image.PixelHeight * z) / 2.0, image.PixelWidth * z, image.PixelHeight * z));
                    x += cellWidth + pad;
                }
            }
        }

        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    // ---------- アイコンの絵柄 ----------

    // 座標は 1024 x 1024 の下絵（artifacts/icon-candidates/A-checklist.svg）のもの。プレートは (64, 64) から 896 x 896
    const double SketchPlate = 64, SketchPlateSize = 896;

    static void DrawIcon(DrawingContext dc, double s)
    {
        // 24px 以下はチェックの印を省いて行を太くし、32px 以下は影を省く
        bool tiny = outputSize <= 24, small = outputSize <= 32;

        double pad = s * 0.04;
        double plateSize = s - 2 * pad;
        double U(double v) => pad + (v - SketchPlate) / SketchPlateSize * plateSize;
        double L(double v) => v / SketchPlateSize * plateSize;

        // プレート
        Geometry plate = new RectangleGeometry(new Rect(pad, pad, plateSize, plateSize), L(200), L(200));
        dc.DrawGeometry(Stops(new Point(0, 0), new Point(1, 1), (0, C(0xFF2DD4BF)), (1, C(0xFF0F766E))), null, plate);

        // カード（小さいサイズでは大きくして、行を太くする）
        Rect card = tiny ? new Rect(U(192), U(168), L(640), L(688)) : new Rect(U(224), U(192), L(576), L(640));
        double cardRadius = L(tiny ? 96 : 84);
        if (!small)
        {
            // ぼかした影の代わりに、少しずつ大きくした半透明の角丸の四角を重ねる
            for (int i = 6; i >= 1; i--)
            {
                double grow = L(4 * i);
                var shadow = new Rect(card.X - grow, card.Y - grow + L(18), card.Width + grow * 2, card.Height + grow * 2);
                dc.DrawGeometry(Solid(Color.FromArgb(14, 0x04, 0x2F, 0x2E)), null, new RectangleGeometry(shadow, cardRadius + grow, cardRadius + grow));
            }
        }
        dc.DrawGeometry(Solid(Colors.White), null, new RectangleGeometry(card, cardRadius, cardRadius));

        // 行: チェック済み 2 つと未完了 1 つ
        var rows = tiny
            ? new[] { (Y: 336.0, Done: true, Bar: 230.0), (Y: 512.0, Done: true, Bar: 170.0), (Y: 688.0, Done: false, Bar: 210.0) }
            : new[] { (Y: 352.0, Done: true, Bar: 260.0), (Y: 512.0, Done: true, Bar: 200.0), (Y: 672.0, Done: false, Bar: 240.0) };
        double circleX = tiny ? 330 : 350, radius = tiny ? 64 : 58, barX = tiny ? 436 : 446, barHeight = tiny ? 64 : 44;
        var accent = Solid(C(0xFF14B8A6));
        foreach (var row in rows)
        {
            var center = new Point(U(circleX), U(row.Y));
            if (row.Done)
            {
                dc.DrawEllipse(accent, null, center, L(radius), L(radius));
                if (!tiny)
                {
                    var check = new Pen(Solid(Colors.White), L(24)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                    var figure = new PathFigure { StartPoint = new Point(U(circleX - 28), U(row.Y + 2)) };
                    figure.Segments.Add(new LineSegment(new Point(U(circleX - 8), U(row.Y + 23)), true));
                    figure.Segments.Add(new LineSegment(new Point(U(circleX + 29), U(row.Y - 19)), true));
                    dc.DrawGeometry(null, check, new PathGeometry([figure]));
                }
            }
            else
            {
                double stroke = tiny ? 24 : 16;
                dc.DrawEllipse(null, new Pen(Solid(C(0xFF94A3B8)), L(stroke)), center, L(radius - stroke / 2), L(radius - stroke / 2));
            }

            var bar = new Rect(U(barX), U(row.Y - barHeight / 2), L(row.Bar), L(barHeight));
            dc.DrawGeometry(Solid(row.Done ? C(0xFF99F6E4) : C(0xFFCBD5E1)), null, new RectangleGeometry(bar, L(barHeight / 2), L(barHeight / 2)));
        }
    }

    // ---------- 共通の部品 ----------

    static LinearGradientBrush Stops(Point start, Point end, params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (o, c) in stops) brush.GradientStops.Add(new GradientStop(c, o));
        brush.Freeze();
        return brush;
    }

    static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    // ---------- 描画と出力 ----------

    /// <summary>描いている画像の実際の大きさ（px）。絵柄を小さいサイズ向けに変えるときに使う。</summary>
    static int outputSize;

    static BitmapSource Render(Action<DrawingContext, double> draw, int size)
    {
        // なめらかな縁にするため、大きく描いてから縮小する
        int factor = size <= 64 ? 8 : size <= 256 ? 4 : 1;
        outputSize = size;
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen()) draw(dc, size * factor);
        var big = new RenderTargetBitmap(size * factor, size * factor, 96, 96, PixelFormats.Pbgra32);
        big.Render(visual);
        var scaled = new TransformedBitmap(big, new ScaleTransform(1.0 / factor, 1.0 / factor));
        var result = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
        result.Freeze();
        return result;
    }

    static BitmapSource RenderPreview()
    {
        int[] sizes = [256, 64, 48, 32, 24, 16];
        int rowH = 300, colW = 256 + 40 + sizes.Skip(1).Sum(x => x + 24) + 40;
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            for (int theme = 0; theme < 2; theme++)
            {
                double ox = theme * colW;
                dc.DrawRectangle(Solid(theme == 0 ? C(0xFFF3F3F3) : C(0xFF202020)), null, new Rect(ox, 0, colW, rowH));
                double x = ox + 20;
                foreach (int sz in sizes)
                {
                    var bmp = Render(DrawIcon, sz);
                    dc.DrawImage(bmp, new Rect(Math.Round(x), Math.Round((rowH - sz) / 2.0), sz, sz));
                    x += sz + 24;
                }
            }
        }
        var rtb = new RenderTargetBitmap(colW * 2, rowH, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    static void SavePng(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    static void WriteIco(string path)
    {
        // 小さいサイズは 32bpp の DIB（どこでも読める）、256px は PNG で入れる
        var frames = IcoSizes.Select(s => (Size: s, Bitmap: Render(DrawIcon, s))).ToList();
        var images = frames.Select(f => f.Size >= 256 ? PngBytes(f.Bitmap) : DibBytes(f.Bitmap)).ToList();
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)1); w.Write((short)frames.Count);
        int offset = 6 + 16 * frames.Count;
        for (int i = 0; i < frames.Count; i++)
        {
            int sz = frames[i].Size; byte dim = (byte)(sz >= 256 ? 0 : sz);
            w.Write(dim); w.Write(dim); w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32); w.Write(images[i].Length); w.Write(offset);
            offset += images[i].Length;
        }
        foreach (byte[] img in images) w.Write(img);
        File.WriteAllBytes(path, ms.ToArray());
    }

    static byte[] PngBytes(BitmapSource b)
    {
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(b));
        using var ms = new MemoryStream(); encoder.Save(ms); return ms.ToArray();
    }

    static byte[] DibBytes(BitmapSource b)
    {
        int size = b.PixelWidth, stride = size * 4;
        byte[] px = new byte[stride * size];
        b.CopyPixels(px, stride, 0);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = size - 1; y >= 0; y--) w.Write(px, y * stride, stride);
        int maskStride = (size + 31) / 32 * 4;
        for (int y = size - 1; y >= 0; y--)
        {
            byte[] row = new byte[maskStride];
            for (int x = 0; x < size; x++) if (px[y * stride + x * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }
        return ms.ToArray();
    }
}
