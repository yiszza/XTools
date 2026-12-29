using Microsoft.Extensions.Logging.Abstractions;
using XTools.Contracts;
using XTools.Core;
using XTools.Core.Manifest;
using XTools.Core.Settings;
using XTools.Core.Store;
using XTools.Platform;
using Xunit;

namespace XTools.Ui.Tests;

public sealed class LifecycleTests
{
    [Fact]
    public async Task ClipboardLoadLimitsTextAndPersistsClear()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var file = env.Paths.ClipboardHistoryFile;
        var state = new ClipboardHistoryState();
        for (var i = 0; i < 21; i++)
            state.Items.Add(new() { Id = i.ToString(), Text = new string('x', 100_000) });
        state.Items.Add(new() { Id = "file", Kind = "files", Files = ["sample.txt"] });
        await JsonFiles.WriteAsync(file, state);
        using var history = new ClipboardHistoryService(new ClipboardService(NullLogger<ClipboardService>.Instance),
            settings, env.Paths, NullLogger<ClipboardHistoryService>.Instance);
        var snapshot = history.Snapshot();
        Assert.Equal(2_000_000, snapshot.Sum(item => item.Text?.Length ?? 0));
        Assert.DoesNotContain(snapshot, item => item.Id == "20");
        Assert.Contains(snapshot, item => item.Id == "file");
        var saving = history.FlushAsync();
        history.Clear();
        history.Dispose();
        await saving;
        Assert.Empty(JsonFiles.Read<ClipboardHistoryState>(file)!.Items);
        Assert.False(File.Exists(JsonFiles.GetBackupPath(file)));
    }

    [Fact]
    public async Task ClearPurgesRecoveryCopiesAndImagesAndSkipsNullRecords()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var file = env.Paths.ClipboardHistoryFile;
        var image = Path.Combine(env.Paths.ClipboardImagesDirectory, "old.png");
        var orphan = Path.Combine(env.Paths.ClipboardImagesDirectory, $"{Guid.NewGuid():N}.png");
        var unrelated = Path.Combine(env.Paths.ClipboardImagesDirectory, "keep.png");
        foreach (var path in new[] { image, orphan, unrelated })
            File.WriteAllBytes(path, [1]);
        File.WriteAllText(file, """
            {"items":[null,{"id":"text","text":"sample"},{"id":"pic","kind":"image","imageFile":"old.png"}]}
            """);
        var backup = JsonFiles.GetBackupPath(file);
        var quarantine = file + ".corrupt-20260101-010101";
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        foreach (var path in new[] { backup, quarantine, temp })
            File.Copy(file, path);
        await using var history = new ClipboardHistoryService(new ClipboardService(NullLogger<ClipboardService>.Instance),
            settings, env.Paths, NullLogger<ClipboardHistoryService>.Instance);
        Assert.Equal(["text", "pic"], history.Snapshot().Select(item => item.Id));
        await history.ClearAsync();
        Assert.Empty(history.Snapshot());
        Assert.Empty(JsonFiles.Read<ClipboardHistoryState>(file)!.Items);
        foreach (var path in new[] { backup, quarantine, temp, image, orphan })
            Assert.False(File.Exists(path));
        Assert.True(File.Exists(unrelated));
        File.WriteAllText(file, "{");
        Assert.Null(JsonFiles.Read<ClipboardHistoryState>(file));
    }

    [Fact]
    public async Task FailedClearCanRetryWithoutBackingUpOldText()
    {
        await using var env = new UiTestEnvironment();
        await using var settings = new SettingsService(env.Paths.SettingsFile);
        var path = env.Paths.ClipboardHistoryFile;
        File.WriteAllText(path, """{"items":[{"text":"sample"}]}""");
        await using var history = new ClipboardHistoryService(new ClipboardService(NullLogger<ClipboardService>.Instance),
            settings, env.Paths, NullLogger<ClipboardHistoryService>.Instance);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = await Record.ExceptionAsync(history.ClearAsync);
            Assert.True(error is IOException or UnauthorizedAccessException);
        }
        await history.FlushAsync();
        Assert.Empty(JsonFiles.Read<ClipboardHistoryState>(path)!.Items);
        Assert.False(File.Exists(JsonFiles.GetBackupPath(path)));
    }

}
