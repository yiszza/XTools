using CommunityToolkit.Mvvm.ComponentModel;

namespace XTools.ViewModels;

public enum ToastSeverity { Info, Success, Warning, Error }

// Each operation gets its own identity so repeating the same message restarts its lifetime.
public sealed class ToastMessage(string text, ToastSeverity severity = ToastSeverity.Info)
{
    public string Text { get; } = text;
    public ToastSeverity Severity { get; } = severity;
}

public abstract partial class StatusViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusMessage))]
    private ToastMessage? _status;

    public string StatusMessage => Status?.Text ?? string.Empty;

    internal void Dismiss(ToastMessage message)
    {
        if (ReferenceEquals(Status, message)) Status = null;
    }
}
