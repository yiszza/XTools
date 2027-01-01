using XTools.Contracts;
using XTools.Platform;
using XTools.ViewModels;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class LauncherStateTests
{
    private sealed class DeferredPaste : IPasteSource
    {
        public TaskCompletionSource<LauncherInput?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<LauncherInput?> TryCreateInputAsync() => Completion.Task;
    }

    [Fact]
    public async Task LateClipboardReadsCannotReplaceANewerPasteOrEdit()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var first = new DeferredPaste();
        var second = new DeferredPaste();
        var pending = vm.PasteAsync(first, () => true);
        var latest = vm.PasteAsync(second, () => true);
        second.Completion.SetResult(LauncherInput.FromPastedText("new\ntext"));
        await latest;
        var chip = Assert.Single(vm.InputChips);
        first.Completion.SetResult(LauncherInput.FromPastedText("old\ntext"));
        await pending;
        Assert.Same(chip, Assert.Single(vm.InputChips));

        var third = new DeferredPaste();
        pending = vm.PasteAsync(third, () => true);
        vm.QueryText = "typed";
        third.Completion.SetResult(LauncherInput.FromPastedText("another\npaste"));
        await pending;
        Assert.Equal("typed", vm.QueryText);
        Assert.Empty(vm.InputChips);
    }

    [Fact]
    public async Task MediaOnlyAutoPasteLeavesTextAlone()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        vm.QueryText = "original";
        var source = new DeferredPaste();
        source.Completion.SetResult(LauncherInput.FromPastedText("clipboard\ntext"));
        await vm.PasteAsync(source, () => true, mediaOnly: true);
        Assert.Equal("original", vm.QueryText);
        Assert.Empty(vm.InputChips);
    }

    [Fact]
    public async Task ReplacingInputNeverSendsMixedOrOlderContentToACommand()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var first = new FileItem(Path.Combine(env.Root, "first.txt"), false);
        var second = new FileItem(Path.Combine(env.Root, "second.txt"), false);
        var entry = UiTestEnvironment.CreateLayoutEntry();
        var requests = new List<LauncherInput>();
        vm.UiCommandRequested += (_, args) => requests.Add(args.Input);

        await vm.AddPastedInputAsync(LauncherInput.FromFiles("one\ntwo", [first, second]));
        await vm.ActivateCommandAsync(entry);
        Assert.Empty(requests[0].Text);
        Assert.Same(first, Assert.Single(requests[0].Items));

        await vm.AddPastedInputAsync(LauncherInput.FromFiles("", [second]));
        await vm.ActivateCommandAsync(entry);
        Assert.Same(second, Assert.Single(requests[1].Items));
        await vm.AddPastedInputAsync(LauncherInput.FromPastedText("one\ntwo"));
        await vm.AddPastedInputAsync(LauncherInput.FromPastedText("  three\nfour\n"));
        await vm.ActivateCommandAsync(entry);
        Assert.Equal("  three\nfour\n", requests[2].Text);
        Assert.Empty(requests[2].Items);

        vm.QueryText = "fresh";
        await vm.RefreshAsync();
        await vm.ActivateCommandAsync(entry);
        Assert.Equal("fresh", requests[3].Text);
        Assert.Empty(requests[3].Items);
        Assert.Empty(vm.SearchChips);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IdleReleaseRestoresOnlyTheCurrentInput(bool text)
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var file = new FileItem(Path.Combine(env.Root, "note.txt"), false);
        await vm.AddPastedInputAsync(text ? LauncherInput.FromPastedText("one\ntwo") : LauncherInput.FromFiles("", [file]));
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
        var chip = Assert.Single(vm.InputChips);
        if (text) Assert.Equal("one\ntwo", chip.Text);
        else Assert.Same(file, chip.Item);
        Assert.Same(chip, Assert.Single(vm.SearchChips));

        Assert.True(vm.RemoveLastInput());
        Assert.False(vm.RemoveLastInput());
        Assert.True(vm.IsHomeVisible);
        Assert.Empty(vm.SearchChips);
    }

    [Fact]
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

    [Fact]
    public async Task FolderOnlyPasteLeavesPriorQueryIntactAndMixedPasteDropsFolders()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var folder = new FileItem(env.Root, true);
        var file = new FileItem(Path.Combine(env.Root, "file.txt"), false);
        await vm.AddPastedInputAsync(LauncherInput.FromText("first"));
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("ignored", [folder]));
        Assert.Equal("first", vm.QueryText);
        Assert.Empty(vm.InputChips);

        await vm.AddPastedInputAsync(LauncherInput.FromFiles("second", [folder, file, folder]));
        Assert.Empty(vm.QueryText);
        Assert.Equal(file, Assert.Single(vm.InputChips).Item);
        vm.ClearAll();
        Assert.False(vm.HasQueryText);
        Assert.Empty(vm.InputChips);
        Assert.True(vm.IsHomeVisible);
        Assert.False(vm.IsSearchResultsVisible);
    }

    [Fact]
    public async Task LayoutHotkeySendsEmptyInputWithoutConsumingTheCurrentQuery()
    {
        await using var env = new UiTestEnvironment();
        var vm = env.ViewModel;
        var entry = UiTestEnvironment.CreateLayoutEntry();
        var requests = new List<UiCommandRequestedEventArgs>();
        vm.UiCommandRequested += (_, args) => requests.Add(args);
        await vm.AddPastedInputAsync(LauncherInput.FromFiles("",
            [new(Path.Combine(env.Root, "notes.txt"), false)]));
        var chip = Assert.Single(vm.SearchChips);
        await vm.ActivateHotkeyAsync(entry);

        var request = Assert.Single(requests);
        Assert.Same(entry, request.Entry);
        Assert.Empty(request.Input.Text);
        Assert.Empty(request.Input.Items);
        Assert.Same(chip, Assert.Single(vm.SearchChips));
        Assert.Empty(vm.QueryText);
    }

    [Fact]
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

    [Theory]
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
