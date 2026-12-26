using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using XTools.Contracts;
using XTools.ViewModels;
using XTools.Views.Main;
using Xunit;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingImageFormat = System.Drawing.Imaging.ImageFormat;
using DrawingPixelFormat = System.Drawing.Imaging.PixelFormat;

namespace XTools.Ui.Tests;

/// <summary>无头渲染与截图测试。</summary>
public sealed class HeadlessScreenshotTests
{
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAFgwJ/lYQ5WQAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task 布局命令块可以无头截图()
    {
        await using var environment = new UiTestEnvironment();
        environment.ViewModel.BeginLayout(
            UiTestEnvironment.CreateLayoutEntry(),
            new UiTestEnvironment.FakeLayout());

        var view = new SearchBarView { DataContext = environment.ViewModel };
        var path = Capture(view, 64, "layout-chip.png");

        Assert.True(new FileInfo(path).Length > 0);
    }

    [AvaloniaFact]
    public async Task 内存图片输入块可以无头截图()
    {
        await using var environment = new UiTestEnvironment();
        await environment.ViewModel.AddPastedInputAsync(
            LauncherInput.FromImage(string.Empty, OnePixelPng.AsMemory()));
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();

        var image = Assert.IsType<ImageItem>(Assert.Single(environment.ViewModel.InputChips).Item);
        Assert.True(image.HasInMemoryData);
        Assert.False(Directory.Exists(environment.Paths.TempPasteDirectory));

        var view = new SearchBarView { DataContext = environment.ViewModel };
        var path = Capture(view, 64, "image-chip.png");

        Assert.True(new FileInfo(path).Length > 0);
    }

    [AvaloniaFact]
    public async Task 多行文本块与图片块高度一致()
    {
        await using var environment = new UiTestEnvironment();
        await environment.ViewModel.AddPastedInputAsync(LauncherInput.FromItems(
            "第一行\n第二行",
            [new ImageItem(OnePixelPng.AsMemory()), new FileItem(Path.Combine(environment.Root, "note.txt"), false)]));
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();

        var view = new SearchBarView { DataContext = environment.ViewModel };
        var window = new Window
        {
            Width = 760,
            Height = 64,
            Background = new SolidColorBrush(Avalonia.Media.Color.Parse("#F3F3F3")),
            Content = view,
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var chips = view.GetVisualDescendants()
            .OfType<Border>()
            .Where(border => border.DataContext is SearchChipViewModel)
            .ToArray();
        Assert.Equal(3, chips.Length);
        Assert.All(chips, chip => Assert.Equal(chips[0].Bounds.Height, chip.Bounds.Height));
        Assert.True(chips[0].Bounds.Height > 0);
        window.Close();
    }

    private static string Capture(Control content, double height, string fileName)
    {
        var window = new Window
        {
            Width = 760,
            Height = height,
            Background = new SolidColorBrush(Avalonia.Media.Color.Parse("#F3F3F3")),
            Content = content,
        };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.Equal(760, frame.PixelSize.Width);
        Assert.Equal((int)height, frame.PixelSize.Height);

        var path = Path.Combine(UiTestEnvironment.ScreenshotDirectory, fileName);
        SaveFrame(frame, path);
        window.Close();

        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 0);
        return path;
    }

    private static void SaveFrame(WriteableBitmap frame, string path)
    {
        using var locked = frame.Lock();
        var width = locked.Size.Width;
        var height = locked.Size.Height;
        var sourceStride = locked.RowBytes;
        var source = new byte[sourceStride * height];
        Marshal.Copy(locked.Address, source, 0, source.Length);

        using var bitmap = new DrawingBitmap(width, height, DrawingPixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.WriteOnly,
            DrawingPixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[width * 4];
            for (var y = 0; y < height; y++)
            {
                var offset = y * sourceStride;
                for (var x = 0; x < width; x++)
                {
                    // Headless framebuffer is RGBA8888; System.Drawing expects BGRA on Windows.
                    var sourceIndex = offset + (x * 4);
                    var targetIndex = x * 4;
                    row[targetIndex] = source[sourceIndex + 2];
                    row[targetIndex + 1] = source[sourceIndex + 1];
                    row[targetIndex + 2] = source[sourceIndex];
                    row[targetIndex + 3] = source[sourceIndex + 3];
                }

                Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), row.Length);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        bitmap.Save(path, DrawingImageFormat.Png);
    }
}
