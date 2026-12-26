using Avalonia;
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
        FitLayout(layout);
        await Task.Yield();
        if (_layoutSession != session || session.Closing is not null)
            return;

        if (_windowService.IsVisible)
            SearchBar.FocusSearchBox(selectAll: false);
    }

    private double LayoutInsets => WindowFrame.BorderThickness.Top + WindowFrame.BorderThickness.Bottom
        + LauncherRows.RowSpacing;

    private void OnLayoutWorkAreaChanged(object? sender, EventArgs e)
    {
        if (_layoutSession is { Closing: null } session)
            FitLayout(session.Layout);
    }

    private void FitLayout(ILayout layout)
    {
        // 挂载时确定宽度，避免异步文本变化时窗口横向跳动。
        // Pick a stable width at mount time so incoming text only changes the height.
        var border = WindowFrame.BorderThickness.Left + WindowFrame.BorderThickness.Right;
        var maxWidth = _windowService.ClampLayoutWidth(WindowService.MaxLayoutWidth);
        LayoutHost.MaxHeight = _windowService.MaxLayoutHeight - LayoutInsets;
        var root = layout.Root;
        root.Measure(new Size(maxWidth - border, LayoutHost.MaxHeight));
        var width = _windowService.ClampLayoutWidth(Math.Ceiling(root.DesiredSize.Width + border));
        root.Measure(new Size(width - border, LayoutHost.MaxHeight));
        _windowService.SetLayoutSize(width, Math.Ceiling(root.DesiredSize.Height + LayoutInsets), animate: false);
    }

    private void FitLayoutHeight(double height)
    {
        if (_layoutSession is not { Closing: null })
            return;

        var target = _windowService.ClampLayoutHeight(Math.Ceiling(height + LayoutInsets));
        if (Height != WindowService.SearchBarHeight + target)
            _windowService.SetLayoutSize(Width, target, animate: false);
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
