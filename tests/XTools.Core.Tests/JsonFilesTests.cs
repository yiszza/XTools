using System.Text.Json;
using XTools.Core;
using Xunit;

namespace XTools.Core.Tests;

public sealed class JsonFilesTests : IDisposable
{
    private readonly string _directory;

    public JsonFilesTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "XTools.JsonTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void 覆盖写入会把上一份有效文件保存为备份()
    {
        var path = Path.Combine(_directory, "settings.json");

        JsonFiles.Write(path, new Sample { Name = "first", Value = 1 });
        JsonFiles.Write(path, new Sample { Name = "second", Value = 2 });

        var current = JsonFiles.Read<Sample>(path);
        Assert.NotNull(current);
        Assert.Equal("second", current.Name);

        var backup = JsonSerializer.Deserialize<Sample>(File.ReadAllText(path + ".bak"), JsonFiles.Options);
        Assert.NotNull(backup);
        Assert.Equal("first", backup.Name);
    }

    [Fact]
    public void 损坏文件会被隔离并从备份恢复()
    {
        var path = Path.Combine(_directory, "settings.json");
        JsonFiles.Write(path, new Sample { Name = "first", Value = 1 });
        JsonFiles.Write(path, new Sample { Name = "second", Value = 2 });
        File.WriteAllText(path, "{ 这不是 JSON");

        var recovered = JsonFiles.Read<Sample>(path);

        Assert.NotNull(recovered);
        Assert.Equal("first", recovered.Name);
        Assert.True(File.Exists(path), "恢复后主文件应重新存在");
        Assert.Single(Directory.GetFiles(_directory, "settings.json.corrupt-*"));

        // 恢复后的主文件必须可用，第二次读取不能又退回默认值。
        var again = JsonFiles.Read<Sample>(path);
        Assert.NotNull(again);
        Assert.Equal("first", again.Name);
    }

    [Fact]
    public void 没有备份时损坏文件只隔离并返回空()
    {
        var path = Path.Combine(_directory, "usage.json");
        File.WriteAllText(path, "not json at all");

        var result = JsonFiles.Read<Sample>(path);

        Assert.Null(result);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(_directory, "usage.json.corrupt-*"));
    }

    [Fact]
    public void 空文件按损坏处理()
    {
        var path = Path.Combine(_directory, "empty.json");
        File.WriteAllText(path, string.Empty);

        Assert.Null(JsonFiles.Read<Sample>(path));
        Assert.Single(Directory.GetFiles(_directory, "empty.json.corrupt-*"));
    }

    [Fact]
    public async Task 并发写入同一文件不会留下临时文件或半截内容()
    {
        var path = Path.Combine(_directory, "concurrent.json");

        await Task.WhenAll(
            Enumerable.Range(0, 16).Select(index => Task.Run(() =>
                JsonFiles.Write(path, new Sample { Name = "n" + index, Value = index }))));

        var value = JsonFiles.Read<Sample>(path);
        Assert.NotNull(value);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task 异步写入与同步写入共用同一把锁()
    {
        var path = Path.Combine(_directory, "mixed.json");

        var writes = new List<Task>
        {
            Task.Run(() => JsonFiles.Write(path, new Sample { Name = "sync", Value = 1 })),
            JsonFiles.WriteAsync(path, new Sample { Name = "async", Value = 2 }),
        };
        await Task.WhenAll(writes);

        Assert.NotNull(JsonFiles.Read<Sample>(path));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    private sealed class Sample
    {
        public string Name { get; set; } = string.Empty;

        public int Value { get; set; }
    }
}
