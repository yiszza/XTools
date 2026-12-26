using XTools.Contracts;
using Xunit;

namespace XTools.Contracts.Tests;

public sealed class ContractTests
{
    [Fact]
    public void 契约主版本为一()
    {
        Assert.Equal(1, ContractVersion.Major);
        Assert.Equal("1.0.0", ContractVersion.Current);
    }

    [Fact]
    public void 纯文本输入去除首尾空白()
    {
        var input = LauncherInput.FromText("  你好  ");

        Assert.Equal("你好", input.Text);
        Assert.True(input.IsTextOnly);
        Assert.Empty(input.Items);
    }

    [Fact]
    public void 空文本输入不会为null()
    {
        Assert.Equal(string.Empty, LauncherInput.FromText(null!).Text);
    }

    [Fact]
    public void 图片输入包含一个图片项()
    {
        var input = LauncherInput.FromImage("描述", @"C:\temp\a.png");

        Assert.False(input.IsTextOnly);
        var item = Assert.Single(input.Items);
        Assert.Equal(@"C:\temp\a.png", Assert.IsType<ImageItem>(item).ImagePath);
        Assert.True(input.HasItem(InputType.Image));
        Assert.False(input.HasItem(InputType.File));
    }

    [Fact]
    public void 图片输入支持内存PNG数据()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47];
        var input = LauncherInput.FromImage("描述", png.AsMemory());

        var image = Assert.IsType<ImageItem>(Assert.Single(input.Items));
        Assert.True(image.HasInMemoryData);
        Assert.Equal(string.Empty, image.ImagePath);
        Assert.Equal(png.Length, image.Length);
        using var stream = image.OpenRead();
        Assert.Equal(png.Length, stream.Length);
    }

    [Fact]
    public void 文件输入区分文件与文件夹()
    {
        var input = LauncherInput.FromFiles(
            string.Empty,
            [new FileItem(@"C:\a.txt", false), new FileItem(@"C:\folder", true)]);

        Assert.Equal(2, input.Items.Count);
        Assert.True(input.HasItem(InputType.File));
        Assert.True(input.HasItem(InputType.Folder));
        Assert.False(input.HasItem(InputType.Image));
    }

    [Fact]
    public void 空文件列表被拒绝()
    {
        Assert.Throws<ArgumentException>(() => LauncherInput.FromFiles(string.Empty, []));
    }

    [Fact]
    public void 图标工厂拒绝空参数()
    {
        Assert.Throws<ArgumentException>(() => IconSpec.FromFile("  "));
        Assert.Throws<ArgumentException>(() => IconSpec.FromEmoji(string.Empty));
    }

    [Fact]
    public void 图标工厂设置正确的类型与值()
    {
        var file = IconSpec.FromFile(@"C:\a.png");
        var emoji = IconSpec.FromEmoji("🕒");

        Assert.Equal(IconKind.File, file.Kind);
        Assert.Equal(@"C:\a.png", file.Value);
        Assert.Equal(IconKind.Emoji, emoji.Kind);
        Assert.Equal("🕒", emoji.Value);
        Assert.Equal(IconKind.None, IconSpec.None.Kind);
        Assert.Null(IconSpec.None.Value);
    }

    [Fact]
    public void 收尾动作是可比较的记录()
    {
        Assert.Equal(new CommandAction.Hide(), new CommandAction.Hide());
        Assert.Equal(new CommandAction.CopyText("abc"), new CommandAction.CopyText("abc"));
        Assert.NotEqual<CommandAction>(new CommandAction.Hide(), new CommandAction.CopyText("abc"));
        Assert.Equal("abc", Assert.IsType<CommandAction.CopyText>(new CommandAction.CopyText("abc")).Text);
    }

    [Fact]
    public void 结果项保存全部属性()
    {
        var item = new CommandResultItem
        {
            Id = "a",
            Title = "标题",
            Subtitle = "副标题",
            Icon = IconSpec.FromEmoji("X"),
            Score = 0.5,
        };

        Assert.Equal("a", item.Id);
        Assert.Equal("标题", item.Title);
        Assert.Equal("副标题", item.Subtitle);
        Assert.Equal(0.5, item.Score);
    }

    [Fact]
    public void 旧的布局上下文默认忽略宽度请求()
    {
        var context = new LegacyLayoutContext();

        ((ILayoutContext)context).Resize(900, 320);

        Assert.Equal(320, context.LastHeight);
    }

    private sealed class LegacyLayoutContext : ILayoutContext
    {
        public IPluginContext Plugin => throw new NotSupportedException();

        public string CommandId => "legacy";

        public CancellationToken CancellationToken => CancellationToken.None;

        public IUiDispatcher Dispatcher => throw new NotSupportedException();

        public double? LastHeight { get; private set; }

        public void Resize(double height) => LastHeight = height;

        public void Close(CommandAction action)
        {
        }
    }
}
