using System.ComponentModel;
using TrayHider.Services;

namespace TrayHider.ViewModels;

/// <summary>快捷键编辑器始终保留当前绑定，录入时只临时切换显示文字。</summary>
public sealed class HotkeyRowViewModel(string action, HotkeyBinding binding) : INotifyPropertyChanged
{
    private string? _shortcut = binding.IsValid ? binding.ToString() : null;
    private bool _isRecording;

    public string Action { get; } = action;
    public string Title { get; } = HotkeyCatalog.Title(action);
    public string Description { get; } = HotkeyCatalog.Description(action);
    public string ClearTip { get; } = HotkeyCatalog.ClearButtonTip(action);
    public bool HasHotkey => _shortcut != null;

    public string ButtonText => IsRecording
        ? Loc.T("Hotkey.Button.Recording")
        : _shortcut ?? Loc.T("Hotkey.Button.Set");

    public bool IsRecording
    {
        get => _isRecording;
        set
        {
            if (_isRecording == value) return;
            _isRecording = value;
            Notify(nameof(IsRecording));
            Notify(nameof(ButtonText));
        }
    }

    public void UpdateBinding(HotkeyBinding current)
    {
        _shortcut = current.IsValid ? current.ToString() : null;
        Notify(nameof(HasHotkey));
        Notify(nameof(ButtonText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
