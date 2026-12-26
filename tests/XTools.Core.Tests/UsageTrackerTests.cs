using XTools.Core.Usage;
using Xunit;

namespace XTools.Core.Tests;

public sealed class UsageTrackerTests
{
    [Fact]
    public async Task DisposeFlushesPendingCountsAndTimestampsWithoutWaitingForDebounce()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.UsageFile;
        DateTimeOffset? last;
        await using (var tracker = new UsageTracker(path))
        {
            tracker.Load();
            Assert.Equal(0, tracker.GetCount("a:run"));
            Assert.Null(tracker.GetLastUsed("a:run"));
            var notifications = new List<int>();
            tracker.Changed += (_, _) => notifications.Add(tracker.GetCount("a:run"));

            tracker.Record("a:run");
            await tracker.FlushAsync();
            tracker.Record("a:run");
            last = tracker.GetLastUsed("a:run");
            Assert.NotNull(last);
            Assert.Equal([1, 2], notifications);
        }

        await using var reopened = new UsageTracker(path);
        reopened.Load();
        Assert.Equal(2, reopened.GetCount("a:run"));
        Assert.Equal(last, reopened.GetLastUsed("a:run"));
        Assert.Equal(0, reopened.GetCount("A:run"));
        Assert.Null(reopened.GetLastUsed("a:other"));
    }

    [Fact]
    public async Task ConcurrentActivationsKeepEachPluginCountAndNotifyOncePerCall()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.UsageFile;
        await using var tracker = new UsageTracker(path);
        var notifications = 0;
        tracker.Changed += (_, _) => Interlocked.Increment(ref notifications);

        Parallel.For(0, 1000, i => tracker.Record(i % 4 == 0 ? "a:run" : "b:run"));
        await tracker.FlushAsync();

        Assert.Equal(1000, notifications);
        await using var reader = new UsageTracker(path);
        reader.Load();
        Assert.Equal(250, reader.GetCount("a:run"));
        Assert.Equal(750, reader.GetCount("b:run"));
        Assert.Equal(2, reader.Snapshot().Count);
    }

    [Fact]
    public async Task LoadClampsNegativeCountsAndPreservesValidNeighbors()
    {
        using var profile = new TestProfile();
        var path = profile.Paths.UsageFile;
        File.WriteAllText(path, """
            {"commands":{
                "bad:run":{"count":-42},
                "ok:run":{"count":7,"lastUsed":"2025-07-01T12:34:56+08:00"}
            }}
            """);
        await using var tracker = new UsageTracker(path);
        tracker.Load();
        Assert.Equal(0, tracker.GetCount("bad:run"));
        Assert.Equal(7, tracker.GetCount("ok:run"));
        Assert.Equal(new DateTimeOffset(2025, 7, 1, 4, 34, 56, TimeSpan.Zero), tracker.GetLastUsed("ok:run"));
        tracker.Record("bad:run");
        Assert.Equal(1, tracker.GetCount("bad:run"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public async Task InvalidKeysNeverPublishOrMutateUsage(string? key)
    {
        using var profile = new TestProfile();
        await using var tracker = new UsageTracker(profile.Paths.UsageFile);
        var notified = false;
        tracker.Changed += (_, _) => notified = true;
        Assert.ThrowsAny<ArgumentException>(() => tracker.Record(key!));
        Assert.Empty(tracker.Snapshot());
        Assert.False(notified);
    }
}
