using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using ProMarkdown.Controls;
using XTools.Views.Settings;
using Xunit;

namespace XTools.Ui.Tests;

/// <summary>README 内本地 Markdown 链接的点击导航校验。</summary>
public sealed class ReadmeNavigationTests
{
    [AvaloniaFact]
    public void 点击本地Markdown链接会在当前视图渲染目标文档()
    {
        var root = Path.Combine(Path.GetTempPath(), "XTools-readme-ui", Guid.NewGuid().ToString("N"));
        var docs = Path.Combine(root, "docs");
        Directory.CreateDirectory(docs);
        var readme = Path.Combine(root, "README.md");
        var target = Path.Combine(docs, "guide.md");
        File.WriteAllText(readme, "# 根文档\n\n[打开子文档](docs/guide.md#intro)");
        File.WriteAllText(target, "# 子文档\n\n目标文档内容");

        var window = new Window
        {
            Width = 640,
            Height = 480,
            Content = new ReadmeView(),
        };

        try
        {
            var view = Assert.IsType<ReadmeView>(window.Content);
            view.Load(File.ReadAllText(readme), root, readme);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame();
            Dispatcher.UIThread.RunJobs();

            var viewer = view.FindControl<MarkdownTextBlock>("Viewer")!;
            var point = FindLinkedPoint(view, viewer);
            var windowPoint = viewer.TranslatePoint(point, window);
            Assert.NotNull(windowPoint);

            window.MouseDown(windowPoint!.Value, MouseButton.Left);
            window.MouseUp(windowPoint.Value, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Path.GetFullPath(target), view.CurrentDocumentPath);
            Assert.Equal(Path.GetFullPath(target), viewer.BaseUri!.LocalPath);
            Assert.Contains("目标文档内容", viewer.Markdown, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static Point FindLinkedPoint(ReadmeView view, MarkdownTextBlock viewer)
    {
        var width = Math.Max(viewer.Bounds.Width, 1);
        var height = Math.Max(viewer.Bounds.Height, 1);
        for (var y = 0d; y < height; y += 2)
        {
            for (var x = 0d; x < width; x += 2)
            {
                var point = new Point(x, y);
                if (view.TryGetLinkedMarkdownTarget(point, out _))
                {
                    return point;
                }
            }
        }

        throw new InvalidOperationException("未能在 README 视图中找到可点击的本地 Markdown 链接。");
    }
}