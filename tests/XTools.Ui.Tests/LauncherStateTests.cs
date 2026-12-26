using Avalonia.Headless.XUnit;
using XTools.Contracts;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class LauncherStateTests
{
    [AvaloniaFact]
    public async Task IdleReleaseRestoresMultilineTextAndFilesExactlyOnce()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var file = new FileItem(Path.Combine(env.Root, "note.txt"), false);
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("one\ntwo", [file]));
        Assert.True(vm.HasInputItems);
        vm.ReleaseIdleResources();
        vm.ReleaseIdleResources();
        Assert.Empty(vm.InputChips);
        Assert.Empty(vm.SearchChips);
        Assert.False(vm.HasInputItems);

        vm.RestoreIdleResources();
        vm.RestoreIdleResources();
        await vm.RefreshAsync();
        Assert.True(vm.HasInputItems);
        Assert.False(vm.IsHomeVisible);
        Assert.Collection(vm.InputChips,
            chip => Assert.Equal("one\ntwo", chip.Text),
            chip => Assert.Equal(file, chip.Item));
        Assert.Equal(2, vm.SearchChips.Count);

        Assert.True(vm.RemoveLastInput());
        Assert.Equal("one\ntwo", Assert.Single(vm.InputChips).Text);
        Assert.True(vm.RemoveLastInput());
        Assert.False(vm.RemoveLastInput());
        Assert.True(vm.IsHomeVisible);
        Assert.Empty(vm.SearchChips);
    }

    [AvaloniaFact]
    public async Task RestoringAnOldSearchDoesNotModifyPastedTextOrFiles()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        await vm.AddPastedInputAsync(LauncherInput.FromPastedText("  first\nsecond\n"));
        vm.RestoreSearchText("old");
        Assert.Empty(vm.QueryText);
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("", [new("notes.txt", false)]));
        vm.RestoreSearchText("old");
        Assert.Empty(vm.QueryText);
        vm.ClearAll();
        vm.RestoreSearchText("old");
        Assert.Equal("old", vm.QueryText);
        vm.ClearAll();
    }

    [AvaloniaFact]
    public async Task FolderOnlyPasteLeavesPriorQueryIntactAndMixedPasteDropsFolders()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var folder = new FileItem(env.Root, true);
        var file = new FileItem(Path.Combine(env.Root, "file.txt"), false);
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("first", [file]));
        var chip = Assert.Single(vm.InputChips);
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("ignored", [folder]));
        Assert.Equal("first", vm.QueryText);
        Assert.Same(chip, Assert.Single(vm.InputChips));

        await vm.AddPastedInputAsync(LauncherInput.FromFiles("second", [folder, file, folder]));
        Assert.Equal("second", vm.QueryText);
        Assert.Equal(file, Assert.Single(vm.InputChips).Item);
        vm.ClearAll();
        Assert.False(vm.HasQueryText);
        Assert.Empty(vm.InputChips);
        Assert.True(vm.IsHomeVisible);
        Assert.False(vm.IsSearchResultsVisible);
    }

    [AvaloniaFact]
    public async Task LayoutHotkeySendsEmptyInputWithoutConsumingTheCurrentQuery()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var entry = UiTestEnvironment.CreateLayoutEntry();
        var requests = new List<UiCommandRequestedEventArgs>();
        vm.UiCommandRequested += (_, args) => requests.Add(args);
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("before",
            [new(Path.Combine(env.Root, "notes.txt"), false)]));
        var chip = Assert.Single(vm.SearchChips);
        await vm.ActivateHotkeyAsync(entry);

        var request = Assert.Single(requests);
        Assert.Same(entry, request.Entry);
        Assert.Empty(request.Input.Text);
        Assert.Empty(request.Input.Items);
        Assert.Same(chip, Assert.Single(vm.SearchChips));
        Assert.Equal("before", vm.QueryText);
    }

    [AvaloniaFact]
    public async Task OpenLayoutSurvivesIdleReleaseAndStopsReceivingInputAfterClose()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var placeholder = vm.PlaceholderText;
        await vm.AddPastedInputAsync(LauncherInput.FromText("before"));
        await using var layout = new UiTestEnvironment.FakeLayout();
        vm.BeginLayout(UiTestEnvironment.CreateLayoutEntry(), layout);
        Assert.Equal("", layout.LastSearchText);
        vm.ReleaseIdleResources();
        Assert.Same(layout, vm.ActiveLayout);
        Assert.IsType<LayoutChipViewModel>(Assert.Single(vm.SearchChips));
        Assert.Equal(layout.SearchBoxPlaceholder, vm.PlaceholderText);
        vm.QueryText = "inside";
        vm.EndLayout(restoreText: false, refresh: false);

        Assert.Null(vm.ActiveLayout);
        Assert.Null(vm.ActiveEntry);
        Assert.Empty(vm.SearchChips);
        Assert.Equal("inside", vm.QueryText);
        Assert.Equal(placeholder, vm.PlaceholderText);
        vm.ClearAll();
        Assert.Equal("inside", layout.LastSearchText);
        Assert.True(vm.IsHomeVisible);
    }

    [AvaloniaTheory]
    [InlineData("missing.png", false)]
    [InlineData("broken.JPEG", true)]
    [InlineData("not-an-image.txt", true)]
    public async Task InvalidImagePathRemainsSearchableText(string name, bool createFile)
    {
        await using var env = new UiTestEnvironment();
        var path = Path.Combine(env.Root, name);
        if (createFile)
            File.WriteAllText(path, "not image content");
        var text = $"\"{path}\"";
        await env.ViewModel.AddPastedInputAsync(LauncherInput.FromText(text));
        Assert.Equal(text, env.ViewModel.QueryText);
        Assert.Empty(env.ViewModel.InputChips);
        Assert.True(env.ViewModel.IsSearchResultsVisible);
    }
}
