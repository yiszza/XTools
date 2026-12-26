using Xunit;

namespace XTools.Core.Tests;

public sealed class JsonRecoveryTests
{
    [Fact]
    public async Task CancelledReadsAndWritesLeavePrimaryAndBackupUntouchedAndReleaseLock()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        JsonFiles.Write(path, new[] { "previous" });
        JsonFiles.Write(path, new[] { "current" });
        var token = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => JsonFiles.ReadAsync<string[]>(path, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => JsonFiles.WriteAsync(path, new[] { "lost" }, token));

        Assert.Equal(["current"], Assert.IsType<string[]>(await JsonFiles.ReadAsync<string[]>(path)));
        Assert.Equal(["previous"], Assert.IsType<string[]>(JsonFiles.Read<string[]>(JsonFiles.GetBackupPath(path))));
        Assert.Empty(Directory.GetFiles(profile.Paths.ConfigDirectory, "*.tmp"));
        await JsonFiles.WriteAsync(path, new[] { "next" }).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["next"], Assert.IsType<string[]>(JsonFiles.Read<string[]>(path)));
    }

    [Fact]
    public async Task FailedWritesAreReportedAndDirtySnapshotsCanBeRetried()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        var usagePath = profile.Paths.UsageFile;
        await using var settings = new Settings.SettingsService(path);
        await using var usage = new Usage.UsageTracker(usagePath);
        JsonFiles.Write(path, new Settings.AppSettings());
        await usage.FlushAsync();

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (File.Open(usagePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var sync = Record.Exception(() => JsonFiles.Write(path, new Settings.AppSettings()));
            Assert.True(sync is IOException or UnauthorizedAccessException);
            settings.Update(s => s.Theme = "dark");
            usage.Record("test:run");
            var settingsError = await Record.ExceptionAsync(settings.FlushAsync);
            var usageError = await Record.ExceptionAsync(usage.FlushAsync);
            Assert.True(settingsError is IOException or UnauthorizedAccessException);
            Assert.True(usageError is IOException or UnauthorizedAccessException);
        }

        await settings.FlushAsync();
        await usage.FlushAsync();
        Assert.Equal("dark", JsonFiles.Read<Settings.AppSettings>(path)!.Theme);
        await using var reader = new Usage.UsageTracker(usagePath);
        reader.Load();
        Assert.Equal(1, reader.GetCount("test:run"));
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("{")]
    [InlineData("[1,]")]
    [InlineData("[/*comment*/1]")]
    public async Task InvalidPrimaryAndInvalidBackupNeverBecomeLiveData(string content)
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        File.WriteAllText(path, content);
        File.WriteAllText(JsonFiles.GetBackupPath(path), "{broken");
        Assert.Null(await JsonFiles.ReadAsync<int[]>(path));
        Assert.False(File.Exists(path));
        var quarantined = Assert.Single(Directory.GetFiles(profile.Paths.ConfigDirectory, "*.corrupt-*"));
        Assert.Equal(content, File.ReadAllText(quarantined));
    }

    [Fact]
    public async Task ReplacingBrokenFilePreservesLastValidBackupAndLimitsQuarantineCopies()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        JsonFiles.Write(path, new[] { 1 });
        JsonFiles.Write(path, new[] { 2 });
        File.WriteAllText(path, "broken");
        for (var i = 1; i <= 4; i++)
            File.WriteAllText($"{path}.corrupt-2000010{i}-000000", "old");

        await JsonFiles.WriteAsync(path, new[] { 3 });
        Assert.Equal([3], Assert.IsType<int[]>(JsonFiles.Read<int[]>(path)));
        Assert.Equal([1], Assert.IsType<int[]>(JsonFiles.Read<int[]>(JsonFiles.GetBackupPath(path))));
        var copies = Directory.GetFiles(profile.Paths.ConfigDirectory, "*.corrupt-*");
        Assert.Equal(3, copies.Length);
        Assert.Contains(copies, file => File.ReadAllText(file) == "broken");
        Assert.False(File.Exists(path + ".corrupt-20000101-000000"));
    }

    [Fact]
    public void FirstWriteCleansOnlyStaleTemporaryFilesForThatTarget()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.SettingsFile;
        var stale = path + ".old.tmp";
        var recent = path + ".recent.tmp";
        var unrelated = Path.Combine(profile.Paths.ConfigDirectory, "other.json.old.tmp");
        foreach (var file in new[] { stale, recent, unrelated })
            File.WriteAllText(file, "temporary");
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddHours(-1));
        File.SetLastWriteTimeUtc(unrelated, DateTime.UtcNow.AddHours(-1));

        JsonFiles.Write(path, new[] { 42 });
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(unrelated));
    }
}
