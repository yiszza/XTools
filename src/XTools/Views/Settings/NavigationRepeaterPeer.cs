using System.Runtime.CompilerServices;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using FluentAvalonia.UI.Controls;

namespace XTools.Views.Settings;

// FluentAvalonia 3.1.0 假定基类一定返回集合，Avalonia 12.2.1 对空列表会返回 null。
// FluentAvalonia 3.1.0 dereferences the null returned by Avalonia 12.2.1 for an empty visual tree.
internal sealed class NavigationRepeaterPeer(FAItemsRepeater owner) : FAItemsRepeaterAutomationPeer(owner)
{
    protected override IReadOnlyList<AutomationPeer> GetChildrenCore() =>
        Owner.Children.Count == 0 ? [] : base.GetChildrenCore();

    public static void Attach(FANavigationView navigation)
    {
        navigation.TemplateApplied += OnTemplateApplied;
        foreach (var item in navigation.MenuItems.OfType<FANavigationViewItem>())
        {
            item.TemplateApplied += OnTemplateApplied;
        }
    }

    private static void OnTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        // 模板内部创建的列表无法重写 OnCreateAutomationPeer。只替换设置导航的列表。
        // The template creates these repeaters, so we cannot override their OnCreateAutomationPeer.
        string[] names = sender is FANavigationView
            ? ["MenuItemsHost", "FooterMenuItemsHost", "TopNavMenuItemsHost",
               "TopNavMenuItemsOverflowHost", "TopFooterMenuItemsHost"]
            : ["NVIMenuItemsHost"];
        foreach (var name in names)
        {
            if (e.NameScope.Find<FAItemsRepeater>(name) is { } repeater)
            {
                PeerSlot(repeater) ??= new NavigationRepeaterPeer(repeater);
            }
        }
    }

    // 升级 Avalonia 时通过 SettingsNavigationTests 复核此兼容处理。
    // Recheck this workaround with SettingsNavigationTests when upgrading Avalonia.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_automationPeer")]
    private static extern ref AutomationPeer? PeerSlot(Control control);
}
