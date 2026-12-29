namespace XTools.Contracts;

/// <summary>
/// 契约版本。宿主与插件的主版本必须一致；契约只增不改，破坏性修改必须提升 <see cref="Major"/>。
/// Contract version. The host and plugins must share the same major version; the contract only grows, and breaking changes require bumping <see cref="Major"/>.
/// </summary>
public static class ContractVersion
{
    /// <summary>
    /// 契约主版本号。
    /// Major version of the contract.
    /// </summary>
    public const int Major = 2;

    /// <summary>
    /// 编译时的契约版本。此常量会内联到插件中。
    /// Contract version at compile time. This constant is inlined into plugins.
    /// </summary>
    public const string Current = "2.0.0";
}

/// <summary>
/// 命令返回类型，对应清单中的 <c>returnType</c>。
/// Command return type, corresponding to <c>returnType</c> in the manifest.
/// </summary>
public enum CommandReturnType
{
    /// <summary>
    /// 有界面命令：激活后在搜索框下方挂载布局。
    /// UI command: mounts a layout below the search box when activated.
    /// </summary>
    Ui = 0,

    /// <summary>
    /// 执行动作命令：激活后执行一次动作，没有界面。
    /// Action command: runs an action once when activated, without a UI.
    /// </summary>
    Action = 1,

    /// <summary>
    /// 返回结果命令：结果分组显示在结果列表中，不出现在命令条。
    /// Results command: results appear grouped in the result list, not in the command strip.
    /// </summary>
    Results = 2,
}

/// <summary>
/// 输入类型，对应清单中的 <c>match.inputTypes</c>。
/// Input type, corresponding to <c>match.inputTypes</c> in the manifest.
/// </summary>
public enum InputType
{
    /// <summary>
    /// 搜索框文本。
    /// Text in the search box.
    /// </summary>
    Text = 0,

    /// <summary>
    /// 内存或磁盘中的图片。
    /// An image in memory or on disk.
    /// </summary>
    Image = 1,

    /// <summary>
    /// 剪贴板中的文件。
    /// A file from the clipboard.
    /// </summary>
    File = 2,

    /// <summary>
    /// 仅用于识别旧输入，清单不接受此类型。
    /// Only for identifying legacy input. Invalid in manifests.
    /// </summary>
    Folder = 3,
}

/// <summary>
/// 图标类型。
/// Icon kind.
/// </summary>
public enum IconKind
{
    /// <summary>
    /// 没有图标，使用宿主提供的默认图标。
    /// No icon; the host supplies a default one.
    /// </summary>
    None = 0,

    /// <summary>
    /// 文件图标，值为文件路径。
    /// A file icon whose value is a file path.
    /// </summary>
    File = 1,

    /// <summary>
    /// 表情符号图标，值为一个或少量字符。
    /// An emoji icon whose value is one or a few characters.
    /// </summary>
    Emoji = 2,
}

/// <summary>
/// 图标描述。宿主负责把描述解析为图片并缓存，插件不应自行创建 <c>Bitmap</c>。
/// Icon description. The host resolves the description into an image and caches it; plugins should not create <c>Bitmap</c> objects themselves.
/// </summary>
public sealed record IconSpec
{
    private IconSpec(IconKind kind, string? value)
    {
        Kind = kind;
        Value = value;
    }

    /// <summary>
    /// 图标类型。
    /// The icon kind.
    /// </summary>
    public IconKind Kind { get; }

    /// <summary>
    /// 图标值：文件路径或表情符号；<see cref="IconKind.None"/> 时为 <see langword="null"/>。
    /// The icon value: a file path or emoji; <see langword="null"/> for <see cref="IconKind.None"/>.
    /// </summary>
    public string? Value { get; }

    /// <summary>
    /// 空图标，宿主将使用默认图标。
    /// An empty icon; the host uses its default icon.
    /// </summary>
    public static IconSpec None { get; } = new(IconKind.None, null);

    /// <summary>
    /// 从文件创建图标。<c>.png</c>/<c>.ico</c>/<c>.jpg</c>/<c>.svg</c> 直接作为图片；
    /// <c>.exe</c>/<c>.dll</c>/<c>.lnk</c> 由宿主提取关联图标。
    /// Creates an icon from a file. <c>.png</c>/<c>.ico</c>/<c>.jpg</c>/<c>.svg</c> are used as images directly;
    /// the host extracts the associated icon for <c>.exe</c>/<c>.dll</c>/<c>.lnk</c>.
    /// </summary>
    /// <param name="path">
    /// 文件路径，不能为空。
    /// The file path; must not be empty.
    /// </param>
    /// <returns>
    /// 文件图标描述。
    /// The file icon description.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> 为空或仅包含空白字符。
    /// <paramref name="path"/> is empty or contains only whitespace.
    /// </exception>
    public static IconSpec FromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("图标文件路径不能为空。", nameof(path));
        }

        return new IconSpec(IconKind.File, path);
    }

    /// <summary>
    /// 从表情符号创建图标。
    /// Creates an icon from an emoji.
    /// </summary>
    /// <param name="emoji">
    /// 表情符号，不能为空。
    /// The emoji; must not be empty.
    /// </param>
    /// <returns>
    /// 表情符号图标描述。
    /// The emoji icon description.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="emoji"/> 为空或仅包含空白字符。
    /// <paramref name="emoji"/> is empty or contains only whitespace.
    /// </exception>
    public static IconSpec FromEmoji(string emoji)
    {
        if (string.IsNullOrWhiteSpace(emoji))
        {
            throw new ArgumentException("表情符号不能为空。", nameof(emoji));
        }

        return new IconSpec(IconKind.Emoji, emoji);
    }
}

/// <summary>
/// 非文本输入项。
/// A non-text input item.
/// </summary>
public abstract record InputItem;

/// <summary>
/// 剪贴板图片。图片数据保存在内存中；磁盘路径构造方式保留给需要持久文件的调用方。
/// A clipboard image. Image data is kept in memory; the disk-path constructor remains for callers that need a persistent file.
/// </summary>
public sealed record ImageItem : InputItem
{
    private readonly byte[]? _png;

    /// <summary>
    /// 从磁盘图片创建输入项。
    /// Creates an input item from an image on disk.
    /// </summary>
    /// <param name="imagePath">
    /// 图片绝对路径。
    /// The absolute path of the image.
    /// </param>
    public ImageItem(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            throw new ArgumentException("图片路径不能为空。", nameof(imagePath));
        }

        ImagePath = imagePath;
    }

    /// <summary>
    /// 从内存中的 PNG 数据创建输入项。
    /// Creates an input item from in-memory PNG data.
    /// </summary>
    /// <param name="pngData">
    /// PNG 字节；不会写入磁盘。
    /// The PNG bytes; they are never written to disk.
    /// </param>
    public ImageItem(ReadOnlyMemory<byte> pngData)
    {
        if (pngData.IsEmpty)
        {
            throw new ArgumentException("图片数据不能为空。", nameof(pngData));
        }

        ImagePath = string.Empty;
        _png = pngData.ToArray();
    }

    /// <summary>
    /// 磁盘图片路径；内存图片时为空字符串。
    /// The path of an on-disk image; an empty string for an in-memory image.
    /// </summary>
    public string ImagePath { get; }

    /// <summary>
    /// 构造时复制的 PNG 数据，只读共享。磁盘图片时为空。
    /// Shared read-only PNG bytes copied at construction. Empty for an on-disk image.
    /// </summary>
    public ReadOnlyMemory<byte> PngData => _png;

    /// <summary>
    /// 是否为内存图片。
    /// Whether the image data is held in memory.
    /// </summary>
    public bool HasInMemoryData => !PngData.IsEmpty;

    /// <summary>
    /// 图片字节长度。
    /// The length of the image in bytes.
    /// </summary>
    public long Length => HasInMemoryData ? PngData.Length : new FileInfo(ImagePath).Length;

    /// <summary>
    /// 打开图片读取流。
    /// Opens a read stream over the image.
    /// </summary>
    /// <returns>
    /// 可读取的流，由调用方释放。
    /// A readable stream, to be disposed by the caller.
    /// </returns>
    public Stream OpenRead() => _png is not null
        ? new MemoryStream(_png, writable: false)
        : File.OpenRead(ImagePath);
}

/// <summary>
/// 文件或文件夹。
/// A file or a folder.
/// </summary>
/// <param name="Path">
/// 文件或文件夹的绝对路径。
/// The absolute path of the file or folder.
/// </param>
/// <param name="IsDirectory">
/// 是否为文件夹。
/// Whether the path denotes a folder.
/// </param>
public sealed record FileItem(string Path, bool IsDirectory) : InputItem;

/// <summary>
/// 搜索框输入：一段文本，加上可选的图片或文件。
/// Search box input: a piece of text plus optional images or files.
/// </summary>
public sealed class LauncherInput
{
    private static readonly InputItem[] EmptyItems = [];

    private LauncherInput(string text, InputItem[] items)
    {
        Text = text;
        Items = items.Length == 0 ? EmptyItems : Array.AsReadOnly(items);
    }

    /// <summary>
    /// 输入文本，粘贴的多行原文保留首尾空白。
    /// Input text. Verbatim pasted text retains its surrounding whitespace.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// 当前输入的非文本项只读快照，供多个处理器共享，可能为空。
    /// Read-only snapshot shared by handlers for this input. May be empty.
    /// </summary>
    public IReadOnlyList<InputItem> Items { get; }

    /// <summary>
    /// 是否只有文本（没有任何非文本输入项）。
    /// Whether the input contains text only, with no non-text items.
    /// </summary>
    public bool IsTextOnly => Items.Count == 0;

    /// <summary>
    /// 创建纯文本输入，文本会被去除首尾空白。
    /// Creates a text-only input, trimming leading and trailing whitespace.
    /// </summary>
    /// <param name="text">
    /// 输入文本，<see langword="null"/> 视为空字符串。
    /// The input text; <see langword="null"/> is treated as an empty string.
    /// </param>
    /// <returns>
    /// 输入对象。
    /// The input object.
    /// </returns>
    public static LauncherInput FromText(string text) =>
        new(text?.Trim() ?? string.Empty, EmptyItems);

    /// <summary>
    /// 创建带一张磁盘图片的输入。
    /// Creates an input with one image loaded from disk.
    /// </summary>
    /// <param name="text">
    /// 输入文本。
    /// The input text.
    /// </param>
    /// <param name="imagePath">
    /// 图片路径。
    /// The image path.
    /// </param>
    /// <returns>
    /// 输入对象。
    /// The input object.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="imagePath"/> 为空。
    /// <paramref name="imagePath"/> is empty.
    /// </exception>
    public static LauncherInput FromImage(string text, string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            throw new ArgumentException("图片路径不能为空。", nameof(imagePath));
        }

        return new LauncherInput(text?.Trim() ?? string.Empty, (InputItem[])[new ImageItem(imagePath)]);
    }

    /// <summary>
    /// 创建带一张内存图片的输入，不产生磁盘文件。
    /// Creates an input with one in-memory image, without producing a disk file.
    /// </summary>
    /// <param name="text">
    /// 输入文本。
    /// The input text.
    /// </param>
    /// <param name="pngData">
    /// PNG 字节。
    /// The PNG bytes.
    /// </param>
    /// <returns>
    /// 输入对象。
    /// The input object.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="pngData"/> 为空。
    /// <paramref name="pngData"/> is empty.
    /// </exception>
    public static LauncherInput FromImage(string text, ReadOnlyMemory<byte> pngData)
    {
        if (pngData.IsEmpty)
        {
            throw new ArgumentException("图片数据不能为空。", nameof(pngData));
        }

        return new LauncherInput(text?.Trim() ?? string.Empty, (InputItem[])[new ImageItem(pngData)]);
    }

    /// <summary>
    /// 创建带一个或多个文件、文件夹的输入。
    /// Creates an input with one or more files or folders.
    /// </summary>
    /// <param name="text">
    /// 输入文本。
    /// The input text.
    /// </param>
    /// <param name="files">
    /// 文件或文件夹列表，不能为空集合。
    /// The list of files or folders; must not be empty.
    /// </param>
    /// <returns>
    /// 输入对象。
    /// The input object.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="files"/> 为空集合。
    /// <paramref name="files"/> is an empty collection.
    /// </exception>
    public static LauncherInput FromFiles(string text, IReadOnlyList<FileItem> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            throw new ArgumentException("文件列表不能为空。", nameof(files));
        }

        var items = new InputItem[files.Count];
        for (var i = 0; i < files.Count; i++)
        {
            items[i] = files[i] ?? throw new ArgumentException("文件列表不能包含 null。", nameof(files));
        }

        return new LauncherInput(text?.Trim() ?? string.Empty, items);
    }

    /// <summary>
    /// 创建可同时包含图片和普通文件的输入。
    /// Creates an input containing images and regular files in any order.
    /// </summary>
    public static LauncherInput FromItems(string text, IReadOnlyList<InputItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return FromPastedText(text?.Trim() ?? string.Empty, items);
    }

    /// <summary>
    /// 保留粘贴原文的缩进和换行，并复制可选的图片及文件列表。
    /// Keeps pasted indentation and line endings and snapshots any accompanying images and files.
    /// </summary>
    public static LauncherInput FromPastedText(string text, IReadOnlyList<InputItem>? items = null)
    {
        var copy = items?.ToArray() ?? EmptyItems;
        if (copy.Any(item => item is not (ImageItem or FileItem { IsDirectory: false })))
        {
            throw new ArgumentException("输入项只能是图片或文件。", nameof(items));
        }

        return new LauncherInput(text ?? string.Empty, copy);
    }

    /// <summary>
    /// 判断输入中是否含有指定类型的非文本项。
    /// Checks whether the input contains a non-text item of the given type.
    /// </summary>
    /// <param name="type">
    /// 输入类型。
    /// The input type.
    /// </param>
    /// <returns>
    /// 存在该类型的非文本项时为 <see langword="true"/>。
    /// <see langword="true"/> when a non-text item of that type is present.
    /// </returns>
    public bool HasItem(InputType type) => type switch
    {
        InputType.Image => Items.Any(static item => item is ImageItem),
        InputType.File => Items.Any(static item => item is FileItem { IsDirectory: false }),
        InputType.Folder => Items.Any(static item => item is FileItem { IsDirectory: true }),
        _ => false,
    };
}
