using XTools.Contracts;
using XTools.Core.Manifest;
using XTools.Core.Search;

namespace XTools.Core.Tests;

internal static class TestCommands
{
    public static CommandEntry Create(
        string name,
        CommandReturnType returnType = CommandReturnType.Ui,
        string pluginName = "测试扩展",
        string pluginId = "test-plugin",
        string? commandId = null,
        string[]? keywords = null,
        InputType[]? inputTypes = null,
        IInputMatcher? matcher = null,
        string? regex = null,
        string[]? fileExtensions = null)
    {
        var entry = new CommandEntry
        {
            PluginId = pluginId,
            PluginName = pluginName,
            PluginNameVariants = [pluginName],
            CommandId = commandId ?? name,
            Name = name,
            NameVariants = [name],
            ReturnType = returnType,
            Handler = matcher,
            Match = new MatchRule
            {
                InputTypes = inputTypes ?? [InputType.Text],
                Keywords = keywords ?? [],
                Regex = regex is null
                    ? null
                    : new System.Text.RegularExpressions.Regex(
                        regex,
                        System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                        TimeSpan.FromMilliseconds(100)),
                FileExtensions = fileExtensions ?? [],
            },
        };

        CommandIndex.Build(entry);
        return entry;
    }
}

internal sealed class TestMatcher(Func<LauncherInput, bool> matches, bool fallback = false) : IInputMatcher
{
    public bool IsFallback => fallback;
    public bool CanMatch(LauncherInput input) => matches(input);
}
