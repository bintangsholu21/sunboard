using System.Windows.Input;
using Sunboard.Commands;
using Sunboard.Models;

namespace Sunboard.ViewModels;

/// <summary>
/// ViewModel representing one global or slot shortcut row in Settings.
/// </summary>
public sealed class ShortcutBindingViewModel : ViewModelBase
{
    private readonly Action<ShortcutBindingViewModel, bool> _toggleEnabledAction;
    private readonly Action<ShortcutBindingViewModel> _editAction;
    private bool _isEnabled;

    public ShortcutBindingViewModel(
        ShortcutBinding model,
        string actionLabel,
        string targetDescription,
        Action<ShortcutBindingViewModel, bool> toggleEnabledAction,
        Action<ShortcutBindingViewModel> editAction)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        ActionLabel = actionLabel;
        TargetDescription = targetDescription;
        _toggleEnabledAction = toggleEnabledAction ?? throw new ArgumentNullException(nameof(toggleEnabledAction));
        _editAction = editAction ?? throw new ArgumentNullException(nameof(editAction));
        _isEnabled = model.IsEnabled;

        EditCommand = new RelayCommand(() => _editAction(this));
    }

    public ShortcutBinding Model { get; }
    public string Id => Model.Id;
    public string ActionLabel { get; }
    public string TargetDescription { get; }
    public string DisplayText => string.IsNullOrWhiteSpace(Model.DisplayText) ? "Unassigned" : Model.DisplayText;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
            {
                return;
            }

            _toggleEnabledAction(this, value);
        }
    }

    public ICommand EditCommand { get; }

    public void SyncEnabledSilently(bool value)
    {
        if (SetProperty(ref _isEnabled, value, nameof(IsEnabled)))
        {
            OnPropertyChanged(nameof(DisplayText));
        }
    }
}
