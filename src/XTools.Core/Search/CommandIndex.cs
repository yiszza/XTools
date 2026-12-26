using XTools.Contracts;
using XTools.Core.Manifest;

namespace XTools.Core.Search;

/// <summary>
/// 命令索引：持有当前已加载插件的全部命令，并预先构建拼音索引。
/// Command index: holds all commands from the currently loaded plugins and prebuilds their pinyin indexes.
/// </summary>
public sealed class CommandIndex
{
    private IReadOnlyList<CommandEntry> _entries = [];

    /// <summary>
    /// 当前命令快照。读取无锁，替换是原子的。
    /// Current command snapshot. Reads are lock-free and replacement is atomic.
    /// </summary>
    public IReadOnlyList<CommandEntry> Entries => Volatile.Read(ref _entries);

    /// <summary>
    /// 用新的命令集合替换索引。
    /// Replaces the index with a new command set.
    /// </summary>
    /// <param name="entries">
    /// 全部命令。
    /// All commands.
    /// </param>
    public void Replace(IEnumerable<CommandEntry> entries)
    {
        var list = entries as IReadOnlyList<CommandEntry> ?? entries.ToList();
        var builder = new IndexBuilder();
        foreach (var entry in list)
        {
            builder.Build(entry);
        }

        Volatile.Write(ref _entries, list);
    }

    /// <summary>
    /// 清空索引。
    /// Clears the index.
    /// </summary>
    public void Clear() => Volatile.Write(ref _entries, []);

    /// <summary>
    /// 为单个命令构建拼音索引。
    /// Builds the pinyin indexes for a single command.
    /// </summary>
    /// <param name="entry">
    /// 命令。
    /// Command.
    /// </param>
    public static void Build(CommandEntry entry) => new IndexBuilder().Build(entry);

    // 缓存仅在一次重建期间有效，卸载插件后不会保留旧索引。
    // Scope reuse to one rebuild so no cache retains indexes after a plugin unload.
    private sealed class IndexBuilder
    {
        private readonly Dictionary<string, IndexedText> _texts = new(StringComparer.Ordinal);
        private IReadOnlyList<string> _pluginNames = [];
        private IndexedText[] _pluginIndexes = [];

        public void Build(CommandEntry entry)
        {
            entry.KeywordIndexes = BuildAll(ManifestLocalization.ResolveKeywords(entry.Match.Keywords, entry.Locales));
            if (entry.ReturnType == CommandReturnType.Results)
            {
                entry.NameIndexes = [];
                entry.PluginNameIndexes = [];
                return;
            }

            entry.NameIndexes = BuildAll(entry.NameVariants);
            if (!_pluginNames.SequenceEqual(entry.PluginNameVariants, StringComparer.Ordinal))
            {
                _pluginNames = entry.PluginNameVariants;
                _pluginIndexes = BuildAll(_pluginNames);
            }

            entry.PluginNameIndexes = _pluginIndexes;
        }

        private IndexedText[] BuildAll(IReadOnlyList<string> values)
        {
            if (values.Count == 0)
            {
                return [];
            }

            var indexes = new IndexedText[values.Count];
            for (var i = 0; i < values.Count; i++)
            {
                var value = values[i] ?? string.Empty;
                if (!_texts.TryGetValue(value, out var text))
                {
                    text = IndexedText.Build(value);
                    _texts.Add(value, text);
                }

                indexes[i] = text;
            }

            return indexes;
        }
    }
}
