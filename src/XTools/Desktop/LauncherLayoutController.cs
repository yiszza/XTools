using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Core.Plugins;
using XTools.Core.Search;
using XTools.Desktop.Views;
using XTools.Localization;
using XTools.ViewModels;

namespace XTools.Desktop;

/// <summary>Owns the single launcher layout, from activation through unmount and disposal.</summary>
internal sealed class LauncherLayoutController
{
    private readonly MainViewModel _model;
    private readonly PluginManager _plugins;
    private readonly LauncherView _view;
    private readonly IUiDispatcher _dispatcher;
    private readonly IWindowActions _actions;
    private readonly ILogger _logger;
    private bool _stopped;

    internal LauncherLayoutController(MainViewModel model, PluginManager plugins, LauncherView view,
        IUiDispatcher dispatcher, IWindowActions actions, ILogger logger)
    {
        _model = model;
        _plugins = plugins;
        _view = view;
        _dispatcher = dispatcher;
        _actions = actions;
        _logger = logger;
        model.UiCommandRequested += OnUiCommandRequested;
        plugins.CloseLayoutsAsync = CloseForPluginAsync;
    }

    internal ILayout? Current => _layoutSession?.Layout;

    internal async Task StopAsync()
    {
        _stopped = true;
        _model.UiCommandRequested -= OnUiCommandRequested;
        try { await CloseAsync(true, false, forced: true); }
        finally
        {
            if (_plugins.CloseLayoutsAsync == CloseForPluginAsync) _plugins.CloseLayoutsAsync = null;
        }
    }

    private LayoutSession? _layoutSession;

    private void RequestCloseLayout(LayoutContext context, CommandAction action)
    {
        _dispatcher.Post(async () =>
        {
            if (_layoutSession is not { Closing: null } session || !ReferenceEquals(session.Context, context)) return;
            await CloseAsync(restoreText: true, refresh: false).ConfigureAwait(true);
            if (!session.ForcedClose && _layoutSession is null && !_stopped)
                await _actions.ApplyActionAsync(action).ConfigureAwait(true);
        });
    }

    internal async Task CloseAsync(bool restoreText, bool refresh, bool forced = false)
    {
        var session = _layoutSession;
        if (session is null) return;
        session.ForcedClose |= forced;
        if (session.Closing is { } closing)
        {
            await closing.Task.ConfigureAwait(true);
            return;
        }

        session.Closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            try { session.Cancellation.Cancel(); }
            catch (AggregateException ex) { _logger.LogWarning(ex, "取消布局回调失败"); }

            _model.EndLayout(restoreText, refresh);
            try { await _view.WaitForLayoutDetachAsync(); }
            catch (Exception ex) { _logger.LogWarning(ex, "等待布局卸载失败: {PluginId}", session.Entry.PluginId); }
        }
        finally
        {
            try { await session.Layout.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(true); }
            catch (Exception ex) { _logger.LogError(ex, "结束扩展布局失败: {PluginId}", session.Entry.PluginId); }
            session.Cancellation.Dispose();
            _layoutSession = null;
            session.Closing.SetResult();
        }
        if (!_stopped) _view.FocusSearch();
    }

    private async void OnUiCommandRequested(object? sender, UiCommandRequestedEventArgs e)
    {
        if (_layoutSession is not null || _stopped) return;
        var cancellation = new CancellationTokenSource();
        ILayout? layout = null;
        try
        {
            var context = new LayoutContext(this, e.Entry, cancellation.Token);
            layout = _plugins.CreateLayout(e.Entry, context, e.Input);
            if (layout is null)
            {
                cancellation.Dispose();
                return;
            }
            if (layout.Root is null) throw new InvalidOperationException("ILayout.Root 不能为 null。");
            var session = _layoutSession = new LayoutSession(e.Entry, layout, context, cancellation);
            _model.BeginLayout(e.Entry, layout);
            await Task.Yield();
            if (ReferenceEquals(session, _layoutSession) && _model.IsLayoutOpen) _view.FocusSearch(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "创建扩展布局失败: {PluginId}", e.Entry.PluginId);
            if (_layoutSession is { } failed && ReferenceEquals(failed.Cancellation, cancellation))
                await CloseAsync(true, false, forced: true);
            else
            {
                cancellation.Dispose();
                if (layout is not null)
                {
                    try { await layout.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)); }
                    catch (Exception error) { _logger.LogWarning(error, "释放未挂载布局失败"); }
                }
            }
            _actions.ShowToast(new(string.Format(Strings.toast_plugin_error.CurrentValue, e.Entry.PluginName), ToastSeverity.Error));
        }
    }

    private async Task CloseForPluginAsync(string pluginId)
    {
        Task close = Task.CompletedTask;
        await _dispatcher.InvokeAsync(() =>
        {
            if (_layoutSession?.Entry.PluginId == pluginId)
                close = CloseAsync(restoreText: true, refresh: false, forced: true);
        }).ConfigureAwait(false);
        await close.ConfigureAwait(false);
    }

    private sealed class LayoutSession(CommandEntry entry, ILayout layout, LayoutContext context, CancellationTokenSource cancellation)
    {
        public CommandEntry Entry { get; } = entry;
        public ILayout Layout { get; } = layout;
        public LayoutContext Context { get; } = context;
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public TaskCompletionSource? Closing { get; set; }
        public bool ForcedClose { get; set; }
    }

    private sealed class LayoutContext : ILayoutContext
    {
        private readonly LauncherLayoutController _owner;
        private int _closed;
        public LayoutContext(LauncherLayoutController owner, CommandEntry entry, CancellationToken cancellationToken)
        {
            _owner = owner;
            Plugin = entry.PluginContext ?? throw new InvalidOperationException("扩展上下文不可用。");
            CommandId = entry.CommandId;
            CancellationToken = cancellationToken;
            Dispatcher = owner._dispatcher;
        }
        public IPluginContext Plugin { get; }
        public string CommandId { get; }
        public CancellationToken CancellationToken { get; }
        public IUiDispatcher Dispatcher { get; }
        public string ResolveThemeColor(string token, string fallback)
        {
            try
            {
                var value = _owner._view.ThemeValue(token);
                return string.IsNullOrWhiteSpace(value) ? fallback : value;
            }
            catch
            {
                return fallback;
            }
        }

        public void Close(CommandAction action)
        {
            if (Interlocked.Exchange(ref _closed, 1) == 0) _owner.RequestCloseLayout(this, action);
        }
    }
}
