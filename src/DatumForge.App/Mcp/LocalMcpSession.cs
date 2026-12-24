using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DatumForge.App.Views;

namespace DatumForge.App.Mcp;

/// <summary>The desktop owns the grant across successive visits to Settings.</summary>
internal sealed partial class LocalMcpSession : ObservableObject
{
    private CancellationTokenSource? _stop;

    [ObservableProperty] public partial bool AllowEdit { get; set; }
    [ObservableProperty] public partial bool AllowSave { get; set; }
    [ObservableProperty] public partial string Status { get; private set; } = "Off";
    [ObservableProperty] public partial bool IsStopping { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ActionLabel))]
    public partial bool IsRunning { get; private set; }
    public string ActionLabel => IsRunning ? "Stop access" : "Start local access";

    public void Stop()
    {
        if (_stop is null || IsStopping) return;
        IsStopping = true;
        Status = "Stopping…";
        _stop.Cancel();
    }

    public void ClearUnusedPermissions()
    {
        if (!IsRunning) AllowEdit = AllowSave = false;
    }

    public async Task StartAsync(MainWindow window)
    {
        if (_stop is not null) return;
        using var session = new CancellationTokenSource();
        _stop = session;
        var workspace = new McpWorkspace(window, AllowEdit, AllowSave, session.Token);
        IsRunning = true;
        Status = "Waiting for a local client";
        var status = "Off";
        try
        {
            await Task.Run(() => LocalMcpHost.ListenAsync(workspace, connected => Dispatcher.UIThread.Post(() =>
            {
                if (_stop != session || session.IsCancellationRequested) return;
                Status = connected ? "Local client connected" : "Waiting for a local client";
            }), session.Token));
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!session.IsCancellationRequested) status = $"Off · {error.Message}";
        }
        finally
        {
            session.Cancel();
            _stop = null;
            Status = status;
            IsRunning = IsStopping = false;
            ClearUnusedPermissions();
        }
    }
}
