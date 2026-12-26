using XTools.Platform;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class ImeCommitFilterTests
{
    private const uint WmKillFocus = 0x0008;
    private const uint WmKeyUp = 0x0101;
    private const uint WmChar = 0x0102;
    private const uint WmImeStartComposition = 0x010D;
    private const uint WmImeEndComposition = 0x010E;
    private const uint WmImeComposition = 0x010F;
    private const uint WmImeChar = 0x0286;
    private const int GcsCompStr = 0x0008;
    private const int GcsResultStr = 0x0800;

    [Fact]
    public void ShiftCommitKeepsTheResultAndSuppressesBothFallbackCharacters()
    {
        var filter = new ImeCommitFilter();
        Assert.False(Send(filter, WmImeStartComposition));
        Assert.False(Send(filter, WmImeComposition, lParam: GcsCompStr));
        Assert.False(Send(filter, WmImeComposition, lParam: GcsResultStr | GcsCompStr));
        Assert.True(Send(filter, WmImeChar, 'd'));
        Assert.True(Send(filter, WmImeChar, 'a'));
        Assert.False(Send(filter, WmImeEndComposition));
        Assert.False(Send(filter, WmKeyUp, 0x10)); // VK_SHIFT

        // A second "da" typed deliberately must still reach the text box.
        Assert.False(Send(filter, WmChar, 'd'));
        Assert.False(Send(filter, WmChar, 'a'));
    }

    [Theory]
    [InlineData(WmImeEndComposition)]
    [InlineData(WmKillFocus)]
    [InlineData(WmImeStartComposition)]
    [InlineData(WmImeComposition)]
    public void SuppressionIsLimitedToTheCurrentResultAndWindow(uint resetMessage)
    {
        var filter = new ImeCommitFilter();
        Assert.False(Send(filter, WmImeComposition, lParam: GcsResultStr));
        Assert.False(Send(filter, WmImeChar, '大'));
        Assert.False(Send(filter, WmImeStartComposition));
        Assert.False(Send(filter, WmImeChar, '大'));
        Assert.False(Send(filter, WmImeComposition, lParam: GcsResultStr));
        Assert.True(Send(filter, WmImeChar, '大'));
        Assert.False(Send(new ImeCommitFilter(), WmImeChar, '大'));
        Assert.False(Send(filter, resetMessage));
        Assert.False(Send(filter, WmImeChar, '大'));
    }

    private static bool Send(ImeCommitFilter filter, uint message, nint wParam = 0, nint lParam = 0)
    {
        var handled = false;
        filter.OnWndProc(0, message, wParam, lParam, ref handled);
        return handled;
    }
}
