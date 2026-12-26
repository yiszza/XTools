using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using XTools.Contracts;
using XTools.Localization;
using XTools.Platform;
using XTools.ViewModels;
using XTools.Views.Main;
using LayoutContext = XTools.Views.Main.LayoutContext;

namespace XTools;

public partial class MainWindow
{
    private LayoutSession? _layoutSession;

    /// <summary>
    /// 插件请求调整当前布局的尺寸；宽度或高度为 <see langword="null"/> 时沿用当前值。
    /// A plugin requests a size change for the active layout; a null width or height keeps the current value.
    /// </summary>
    /// <param name="context">
    /// 发起请求的布局上下文。
    /// The layout context that made the request.
    /// </param>
    /// <param name="width">
    /// 目标宽度，或 <see langword="null"/>。
    /// The target width, or <see langword="null"/>.
    /// </param>
    /// <param name="height">
    /// 目标高度，或 <see langword="null"/>。
    /// The target height, or <see langword="null"/>.
    /// </param>
    internal void ResizeLayout(LayoutContext context, double? width, double? height)
    {
        if (_layoutSession is not { Closing: null } session || !ReferenceEquals(session.Context, context))
        {
            return;
        }

        var targetWidth = _windowService.ClampLayoutWidth(width ?? session.Width);
        var targetHeight = _windowService.ClampLayoutHeight(height ?? session.Height);
        session.Width = targetWidth;
        session.Height = targetHeight;
        _windowService.SetLayoutSize(targetWidth, targetHeight, animate: true);
    }

    /// <summary>
    /// 插件请求结束布局。
    /// A plugin requests to close the layout.
    /// </summary>
    /// <param name="context">请求关闭的布局。 The requesting layout.</param>
    /// <param name="action">
    /// 结束后的动作。
    /// The action to run after closing.
    /// </param>
    internal void RequestCloseLayout(LayoutContext context, CommandAction action)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (_layoutSession is not { Closing: null } session || session.Context != context)
                return;

            await CloseLayoutAsync(restoreText: true, refresh: false).ConfigureAwait(true);
            if (!session.ForcedClose && _layoutSession is null && !_preparedForExit)
                await ApplyActionAsync(action).ConfigureAwait(true);
        });
    }

    /// <summary>
    /// 结束当前布局。
    /// Closes the current layout.
    /// </summary>
    /// <param name="restoreText">
    /// 是否恢复进入前的文本。
    /// Whether to restore the text from before entering the layout.
    /// </param>
    /// <param name="refresh">
    /// 是否重新查询。
    /// Whether to re-run the query.
    /// </param>
    /// <param name="forced">
    /// 插件卸载时阻止执行关闭动作。
    /// Skip the close action during plugin unload.
    /// </param>
    /// <returns>
    /// 表示结束完成的任务。
    /// A task that represents closing completion.
    /// </returns>
    public async Task CloseLayoutAsync(bool restoreText, bool refresh, bool forced = false)
    {
        var session = _layoutSession;
        if (session is null)
        {
            return;
        }

        session.ForcedClose |= forced;
        if (session.Closing is { } closing)
        {
            await closing.Task.ConfigureAwait(true);
            return;
        }

        // 在调用插件代码前登记关闭任务，卸载和重入的关闭请求都要等待同一次释放。
        // Publish before calling plugin code so unload and reentrant closes await the same disposal.
        session.Closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await DisposeLayoutAsync(session, restoreText, refresh).ConfigureAwait(true);
        }
        finally
        {
            _layoutSession = null;
            session.Closing.SetResult();
        }

        UpdateWindowHeight();
        if (_windowService.IsVisible)
            SearchBar.FocusSearchBox(selectAll: true);
    }

    private async Task DisposeLayoutAsync(LayoutSession session, bool restoreText, bool refresh)
    {
        var pluginId = session.Entry.PluginId;
        LayoutHost.Unmount();
        try
        {
            session.Cancellation.Cancel();
        }
        catch (AggregateException ex)
        {
            _logger.LogWarning(ex, "扩展 {PluginId} 的布局取消回调失败。", pluginId);
        }

        try
        {
            await session.Layout.DisposeAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "结束扩展 {PluginId} 的布局时发生错误。", pluginId);
        }
        finally
        {
            session.Cancellation.Dispose();
        }

        _viewModel.EndLayout(restoreText, refresh);
    }

    private async void OnUiCommandRequested(object? sender, UiCommandRequestedEventArgs e)
    {
        if (_layoutSession is not null || _preparedForExit)
            return;

        var cancellation = new CancellationTokenSource();
        LayoutContext context;
        ILayout? layout;
        try
        {
            context = new LayoutContext(this, e.Entry, cancellation.Token);
            layout = _plugins.CreateLayout(e.Entry, context, e.Input);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "创建扩展 {PluginId} 的布局失败。", e.Entry.PluginId);
            ShowToast(string.Format(Strings.toast_plugin_error.CurrentValue, e.Entry.PluginName));
            cancellation.Dispose();
            return;
        }

        if (layout is null)
        {
            cancellation.Dispose();
            return;
        }

        var session = new LayoutSession(e.Entry, layout, context, cancellation);
        _layoutSession = session;
        _viewModel.BeginLayout(e.Entry, layout);
        LayoutHost.Mount(layout.Root);
        FitLayout(layout, animate: true);
        await Task.Yield();
        if (_layoutSession != session || session.Closing is not null)
            return;

        FitLayout(layout, animate: false);
        if (_windowService.IsVisible)
            SearchBar.FocusSearchBox(selectAll: false);
    }

    /// <summary>
    /// 按插件请求的宽高与布局实测高度应用窗口尺寸；请求超过宿主上限时按上限处理。
    /// Applies the window size from the plugin's requested width/height and the measured layout height;
    /// requests above the host limits are reduced to those limits.
    /// </summary>
    private void FitLayout(ILayout layout, bool animate)
    {
        var requestedWidth = _layoutSession?.Context.RequestedWidth ?? layout.InitialWidth;
        var width = _windowService.ClampLayoutWidth(requestedWidth ?? WindowService.WindowWidth);
        var measured = LayoutHost.MeasureContentHeight(width);
        var requestedHeight = _layoutSession?.Context.RequestedHeight;
        var height = requestedHeight ?? (measured > 0 ? measured : layout.InitialHeight);
        var clampedHeight = _windowService.ClampLayoutHeight(height);

        if (_layoutSession is { } session)
        {
            session.Width = width;
            session.Height = clampedHeight;
        }

        _windowService.SetLayoutSize(width, clampedHeight, animate);
    }

    private Task CloseLayoutsForPluginAsync(string pluginId)
    {
        Task CloseIfActive() => _layoutSession?.Entry.PluginId == pluginId
            ? CloseLayoutAsync(restoreText: true, refresh: false, forced: true)
            : Task.CompletedTask;

        return Dispatcher.UIThread.CheckAccess()
            ? CloseIfActive()
            : Dispatcher.UIThread.InvokeAsync(CloseIfActive);
    }
}
