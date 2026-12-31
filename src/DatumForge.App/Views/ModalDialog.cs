using Avalonia.Controls;
using Avalonia.Input;

namespace DatumForge.App.Views;

/// <summary>One in-workspace dialog. Its result completes after the editor has been restored.</summary>
public class ModalDialog : UserControl
{
    private Action<object?>? _complete;
    protected MainWindow? Owner { get; private set; }
    protected event EventHandler? Opened;
    protected event EventHandler? Closed;
    protected virtual bool CanDismiss => true;
    public bool RequiresDecision { get; set; }

    public ModalDialog()
    {
        Focusable = true;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
    }

    public Task ShowDialog(Window owner) => ShowDialog<object?>(owner);

    public void Dismiss() => Close();

    public Task<T> ShowDialog<T>(Window owner)
    {
        if (owner is not MainWindow main || main.ActiveDialog != null || Owner != null)
            throw new InvalidOperationException("Finish the current dialog first.");
        var result = new TaskCompletionSource<T>();
        Owner = main;
        _complete = value => result.SetResult(value is T typed ? typed : default!);
        IsVisible = true;
        main.ShowModal(this);
        Opened?.Invoke(this, EventArgs.Empty);
        return result.Task;
    }

    public void Close(object? value = null)
    {
        if (!CanDismiss || Owner is not { } main) return;
        var complete = _complete;
        _complete = null;
        main.HideModal();
        IsVisible = false;
        Closed?.Invoke(this, EventArgs.Empty);
        Owner = null;
        complete?.Invoke(value);
    }
}
