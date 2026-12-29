using AwAUI.UI;
using XTools.Contracts;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class LayoutBuilderTests
{
    [Fact]
    public void 插件面板与卡片使用共享Css类而不是内联样式()
    {
        var title = LayoutBuilder.CreateTitle("扩展设置");
        var body = LayoutBuilder.CreateBody("说明文本");
        var panel = LayoutBuilder.CreatePanel();
        panel.Children.Add(title);
        panel.Children.Add(body);
        var card = LayoutBuilder.CreateCard(panel);

        Assert.Contains("xt-contract-panel", panel.Class.ToString());
        Assert.Contains("xt-contract-card", card.Class.ToString());
        Assert.True(string.IsNullOrEmpty(card.Style.Text));
        Assert.Equal("扩展设置", title.Content);
        Assert.Equal("xt-contract-title", title.Class.ToString());
        Assert.Equal("xt-contract-body", body.Class.ToString());
        Assert.Same(panel, Assert.Single(card.Children));
    }

    [Fact]
    public void 非默认间距和内边距仅写入覆盖项()
    {
        var panel = LayoutBuilder.CreatePanel(4, "8px");
        Assert.Contains("gap:4px", panel.Style.Text);
        Assert.Contains("padding:8px", panel.Style.Text);
        var card = LayoutBuilder.CreateCard(panel, "6px");
        Assert.Contains("padding:6px", card.Style.Text);
    }

    [Fact]
    public void 按钮通过AwAUI事件回调触发自己的回调并支持非强调样式()
    {
        var clicks = new List<string>();
        var save = LayoutBuilder.CreateButton("保存", () => clicks.Add("save"));
        var cancel = LayoutBuilder.CreateButton("取消", () => clicks.Add("cancel"), accent: false);

        Assert.Contains("xt-contract-button-accent", save.Class.ToString());
        Assert.DoesNotContain("xt-contract-button-accent", cancel.Class.ToString());
        Assert.Empty(clicks);
        save.OnClick?.Invoke(null!);
        cancel.OnClick?.Invoke(null!);
        Assert.Equal(["save", "cancel"], clicks);
        Assert.Throws<ArgumentNullException>(() => LayoutBuilder.CreateButton("无效", null!));
    }
}
