using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velopack.Exceptions;
using XTools.Localization;
using XTools.Platform;

namespace XTools.ViewModels;

public sealed partial class AboutPageViewModel
{
    private enum UpdateState { Idle, Checking, Current, Available, Downloading, Ready, Restarting }

    private readonly IAppUpdates? _updates;
    private UpdateState _state;
    private AppRelease? _target;
    private Exception? _error;
    private CancellationTokenSource? _download;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateStatus))]
    private int _downloadPercent;

    public string ReleaseNotes => _target?.Notes ?? string.Empty;
    public bool HasReleaseNotes => !string.IsNullOrWhiteSpace(ReleaseNotes);
    public bool CanUpdate => _updates is not null;
    public bool IsDownloading => _state == UpdateState.Downloading;

    public string UpdateAction => _state switch
    {
        UpdateState.Available => Strings.update_download.CurrentValue,
        UpdateState.Downloading => Strings.common_cancel.CurrentValue,
        UpdateState.Ready or UpdateState.Restarting => Strings.update_restart.CurrentValue,
        _ => Strings.update_check.CurrentValue,
    };

    public string UpdateStatus => _error switch
    {
        ChecksumFailedException => Strings.update_corrupt.CurrentValue,
        not null => string.Format(Strings.update_failed.CurrentValue, _error.Message),
        _ => _state switch
        {
            UpdateState.Checking => Strings.update_checking.CurrentValue,
            UpdateState.Current => Strings.update_current.CurrentValue,
            UpdateState.Available => string.Format(Strings.update_found.CurrentValue, _target?.Version),
            UpdateState.Downloading => string.Format(Strings.update_progress.CurrentValue, _target?.Version, DownloadPercent),
            UpdateState.Ready => string.Format(Strings.update_ready.CurrentValue, _target?.Version),
            UpdateState.Restarting => Strings.update_restarting.CurrentValue,
            _ => CanUpdate ? Strings.update_manual.CurrentValue : Strings.update_setup.CurrentValue,
        },
    };

    internal void CancelDownload() => _download?.Cancel();

    private bool CanExecuteUpdate() => CanUpdate && _state is not (UpdateState.Checking or UpdateState.Restarting);

    // During a download the same button becomes Cancel. No other operation can start in parallel.
    [RelayCommand(CanExecute = nameof(CanExecuteUpdate), AllowConcurrentExecutions = true)]
    private async Task UpdateAsync()
    {
        if (_updates is null || !CanExecuteUpdate())
        {
            return;
        }

        if (IsDownloading)
        {
            CancelDownload();
            return;
        }

        _error = null;
        try
        {
            switch (_state)
            {
                case UpdateState.Ready:
                    SetState(UpdateState.Restarting);
                    await _updates.RestartAsync();
                    break;
                case UpdateState.Available:
                    using (var download = new CancellationTokenSource())
                    {
                        _download = download;
                        DownloadPercent = 0;
                        SetState(UpdateState.Downloading);
                        IProgress<int> progress = new Progress<int>(value =>
                        {
                            if (_download == download)
                            {
                                DownloadPercent = value;
                            }
                        });
                        await _updates.DownloadAsync(progress.Report, download.Token);
                        SetState(UpdateState.Ready);
                    }

                    break;
                default:
                    SetState(UpdateState.Checking);
                    _target = await _updates.CheckAsync();
                    SetState(_target is null ? UpdateState.Current : UpdateState.Available);
                    break;
            }
        }
        catch (OperationCanceledException) when (_download?.IsCancellationRequested == true)
        {
            SetState(UpdateState.Available);
        }
        catch (Exception ex)
        {
            _error = ex;
            SetState(_state switch
            {
                UpdateState.Downloading => UpdateState.Available,
                UpdateState.Restarting when ex is not FileNotFoundException => UpdateState.Ready,
                _ => UpdateState.Idle,
            });
        }
        finally
        {
            _download = null;
        }
    }

    private void SetState(UpdateState state)
    {
        _state = state;
        NotifyUpdateState();
    }

    private void NotifyUpdateState()
    {
        OnPropertyChanged(nameof(ReleaseNotes));
        OnPropertyChanged(nameof(HasReleaseNotes));
        OnPropertyChanged(nameof(UpdateStatus));
        OnPropertyChanged(nameof(UpdateAction));
        OnPropertyChanged(nameof(IsDownloading));
        UpdateCommand.NotifyCanExecuteChanged();
    }
}
