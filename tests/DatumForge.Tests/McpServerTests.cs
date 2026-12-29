using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DatumForge.Tests;

[Collection("Viewport input")]
public sealed class McpServerTests
{
    private static async Task<McpClient> Connect(CancellationToken token)
    {
        var app = Path.Combine(AppContext.BaseDirectory, "DatumForge.App");
        return await McpClient.CreateAsync(new StdioClientTransport(new()
        {
            Name = "DatumForge integration test",
            Command = OperatingSystem.IsWindows() ? app + ".exe" : "dotnet",
            Arguments = OperatingSystem.IsWindows() ? ["--mcp-stdio"] : [app + ".dll", "--mcp-stdio"]
        }), cancellationToken: token);
    }

    private static async Task InDesktop(bool edit, bool save,
        Func<McpClient, MainViewModel, string, CancellationToken, Task> test)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.Mcp.");
            var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(directory.FullName));
            var window = new MainWindow { DataContext = owner };
            window.Show();
            window.UpdateLayout();
            static void Click(Control target, string name) =>
                target.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SettingsWindow OpenMcp()
            {
                Click(window, "SettingsButton");
                Assert.Empty(window.OwnedWindows);
                var dialog = Assert.IsType<SettingsWindow>(window.ActiveDialog);
                // Finish opening the dialog before changing the initial section selection.
                Dispatcher.UIThread.RunJobs();
                dialog.FindControl<ListBoxItem>("McpPage")!.IsSelected = true;
                dialog.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var draft = Assert.IsType<SettingsViewModel>(dialog.DataContext);
                Assert.Equal(owner.IsArcEndSecond, draft.IsArcEndSecond);
                Assert.False(draft.HasChanges);
                Assert.True(dialog.FindControl<Button>("CloseMcpSettings")!.IsEffectivelyVisible);
                Assert.False(dialog.FindControl<Button>("SaveSettings")!.IsVisible);
                return dialog;
            }

            Assert.Null(window.FindControl<Button>("McpButton"));
            var settings = OpenMcp();
            var allowEdit = settings.FindControl<CheckBox>("McpEdit")!;
            var allowSave = settings.FindControl<CheckBox>("McpSave")!;
            Assert.Equal("Off", settings.FindControl<TextBlock>("McpStatus")!.Text);
            var configuration = settings.FindControl<TextBox>("McpConfiguration")!;
            Click(settings, "CopyMcpConfiguration");
            Assert.Equal(configuration.Text, await window.Clipboard!.TryGetTextAsync());
            var json = JsonSerializer.Deserialize<JsonElement>(configuration.Text!);
            Assert.Contains("--mcp-stdio", json.GetProperty("mcpServers").GetProperty("datumforge").GetProperty("args").ToString());
            Assert.False(allowEdit.IsChecked);
            Assert.False(allowSave.IsChecked);
            allowEdit.IsChecked = edit;
            allowSave.IsChecked = save;
            Click(settings, "McpToggle");
            Assert.False(allowEdit.IsEffectivelyEnabled);
            Click(settings, "CloseMcpSettings");
            try
            {
                await using var client = await Connect(timeout.Token);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                settings = OpenMcp();
                Assert.Equal("Local client connected", settings.FindControl<TextBlock>("McpStatus")!.Text);
                Assert.Equal(edit, settings.FindControl<CheckBox>("McpEdit")!.IsChecked);
                Assert.Equal(save, settings.FindControl<CheckBox>("McpSave")!.IsChecked);
                Assert.Equal("Stop access", settings.FindControl<Button>("McpToggle")!.Content);
                Click(settings, "CloseMcpSettings");
                await test(client, owner, directory.FullName, timeout.Token);
                settings = OpenMcp();
                var toggle = settings.FindControl<Button>("McpToggle")!;
                Click(settings, "McpToggle");
                while (!toggle.IsEnabled) await Task.Delay(10, timeout.Token);
                Assert.Equal("Off", settings.FindControl<TextBlock>("McpStatus")!.Text);
                Assert.False(settings.FindControl<CheckBox>("McpEdit")!.IsChecked);
                Assert.False(settings.FindControl<CheckBox>("McpSave")!.IsChecked);
                Click(settings, "CloseMcpSettings");
            }
            finally
            {
                owner.DiscardRecoveryCopies();
                foreach (var tab in owner.DrawingTabs.ToArray()) owner.CloseStandaloneDrawing(tab, discard: true);
                window.Close();
                directory.Delete(true);
            }
            return true;
        }, timeout.Token);
    }

    private static async Task<JsonElement> Call(McpClient client, CancellationToken token, string name,
        Dictionary<string, object?>? args = null, bool error = false)
    {
        var result = await client.CallToolAsync(name, args, cancellationToken: token);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True(error == (result.IsError == true), name + " · " + text);
        Assert.NotNull(result.StructuredContent);
        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    [Fact]
    public Task ReadOnlySessionExposesNoEditsAndCannotConsumePendingInput() =>
        InDesktop(false, false, async (client, owner, _, token) =>
        {
            var tools = await client.ListToolsAsync(cancellationToken: token);
            Assert.Equal(new[] { "drawing.inspect", "drawing.list", "entity.query", "geometry.intersect", "selection.get", "viewport.capture" },
                tools.Select(t => t.Name).Order());
            var list = await Call(client, token, "drawing.list");
            Assert.Equal(0, list.GetProperty("drawings").GetArrayLength());
            await Call(client, token, "drawing.inspect", error: true);
            owner.NewTemporaryDrawing();
            owner.RunScript("CIRCLE 0,0 5\nLINE 0,1 0,3\nSELECT #001");
            var tab = owner.SelectedDrawingTab!;
            try
            {
                var denied = await client.CallToolAsync("script.execute", new Dictionary<string, object?>
                {
                    ["drawingId"] = tab.Document.Id,
                    ["script"] = "SELECT ALL\nERASE"
                }, cancellationToken: token);
                Assert.True(denied.IsError);
            }
            catch (McpProtocolException) { /* Unregistered tools can return a protocol error. */ }
            var circle = tab.Document.Entities[0];
            var selection = await Call(client, token, "selection.get");
            Assert.Equal(circle.Id, selection.GetProperty("entities")[0].GetProperty("entity").GetProperty("id").GetGuid());
            var page = await Call(client, token, "entity.query", new() { ["limit"] = 1 });
            Assert.True(page.GetProperty("hasMore").GetBoolean());
            var intersection = await Call(client, token, "geometry.intersect",
                new() { ["first"] = "#001", ["second"] = "XAXIS", ["side"] = "LEFT" });
            Assert.Equal("(-5,0)", intersection.GetProperty("point").GetString());
            owner.Commands.Execute("TEXT");
            owner.Commands.Execute("1,2");
            foreach (var command in new[] { "ERASE", "VALIDATE\nERASE", "LINE 0,0 3,4" })
                await Call(client, token, "drawing.inspect", new() { ["command"] = command }, error: true);
            var report = await Call(client, token, "drawing.inspect", new() { ["command"] = "INSPECT #001" });
            Assert.Contains("Radius 5", report.GetProperty("report").GetString());
            Assert.True(owner.Commands.IsAwaitingText);
            Assert.Equal(2, tab.Document.Entities.Count);
        });

    [Fact]
    public Task SavingCanBeGrantedWithoutEditsAndClientsCanReconnect() =>
        InDesktop(false, true, async (client, owner, directory, token) =>
        {
            owner.NewTemporaryDrawing();
            var tools = await client.ListToolsAsync(cancellationToken: token);
            Assert.Contains(tools, item => item.Name == "drawing.save");
            Assert.DoesNotContain(tools, item => item.Name == "script.execute");
            await client.DisposeAsync();
            await using var reconnected = await Connect(token);
            var info = await Call(reconnected, token, "drawing.inspect");
            Assert.Equal(owner.ActiveDrawing!.Id, info.GetProperty("drawing").GetProperty("drawingId").GetGuid());
            var path = Path.Combine(directory, "saved.dfdraw");
            owner.RequestSavePathAsync = _ => Task.FromResult<string?>(path);
            await Call(reconnected, token, "drawing.save", new() { ["drawingId"] = owner.ActiveDrawing.Id });
            Assert.True(File.Exists(path));
        });

    [Fact]
    public Task LiveEditsShareTheDesktopJournalAndProduceAPng() =>
        InDesktop(true, false, async (client, owner, _, token) =>
        {
            var tools = await client.ListToolsAsync(cancellationToken: token);
            Assert.DoesNotContain(tools, item => item.Name == "drawing.save");
            var created = await Call(client, token, "drawing.create");
            var id = created.GetProperty("drawingId").GetGuid();
            Assert.Equal(id, owner.ActiveDrawing!.Id);
            Dictionary<string, object?> Args() => new() { ["drawingId"] = id };
            var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "regular-pentagon.dfscript"), token);
            var args = Args();
            args["script"] = script;
            var result = await Call(client, token, "script.execute", args);
            Assert.Contains("CHECK ANGLES Pentagon passed", result.GetProperty("report").GetString());
            var count = owner.EntityCount;
            Assert.True(owner.HasUnsavedWork);
            await Call(client, token, "viewport.fit", Args());
            Assert.True(owner.SelectedLayout!.Zoom > 0);
            var capture = await client.CallToolAsync("viewport.capture", cancellationToken: token);
            var image = Assert.IsType<ImageContentBlock>(Assert.Single(capture.Content));
            Assert.Equal("image/png", image.MimeType);
            Assert.True(image.DecodedData.Span.StartsWith(new byte[] { 137, 80, 78, 71 }));
            await Call(client, token, "history.undo", Args());
            Assert.Empty(owner.ActiveDrawing.Entities);
            args["script"] = "LINE 0,0 1,1\nCHECK CLOSED #001";
            var failed = await Call(client, token, "script.execute", args, error: true);
            Assert.True(failed.GetProperty("rolledBack").GetBoolean());
            Assert.Equal(2, failed.GetProperty("error").GetProperty("lineNumber").GetInt32());
            Assert.True(owner.RedoCommand.CanExecute(null));
            await Call(client, token, "history.redo", Args());
            Assert.Equal(count, owner.EntityCount);
            owner.UndoCommand.Execute(null);
            Assert.Empty(owner.ActiveDrawing.Entities);
            args["script"] = "LINE 0,0 40,0\nLINE 0,0 0,40\nFILLET #001 #002 5 1,1";
            await Call(client, token, "script.execute", args);
            Assert.Equal(3, owner.EntityCount);
            Assert.Equal(EntityKind.Arc, owner.ActiveDrawing.Entities[2].Kind);
            await Call(client, token, "history.undo", Args());
            Assert.Empty(owner.ActiveDrawing.Entities);
            args["script"] = "RECT 0,0 40,30\nFILLET #001 5 0,0";
            await Call(client, token, "script.execute", args);
            Assert.Equal(EntityKind.Polyline, owner.ActiveDrawing.Entities[0].Kind);
            Assert.Equal(EntityKind.Arc, owner.ActiveDrawing.Entities[1].Kind);
            await Call(client, token, "history.undo", Args());
            Assert.Empty(owner.ActiveDrawing.Entities);
            args["script"] = "RECT 0,0 40,30\nCHAMFER #001 5x3 0,0";
            await Call(client, token, "script.execute", args);
            var outline = Assert.Single(owner.ActiveDrawing.Entities);
            Assert.Equal(EntityKind.Polyline, outline.Kind);
            Assert.Equal(new CadPoint(0, 5), outline.Points[0]);
            Assert.Equal(new CadPoint(3, 0), outline.Points[1]);
            var modify = Args();
            modify["entityId"] = outline.Id;
            modify["command"] = "EXPLODE #001";
            await Call(client, token, "entity.modify", modify, error: true);
            modify["command"] = "EXPLODE";
            await Call(client, token, "entity.modify", modify);
            Assert.Equal(5, owner.ActiveDrawing.Entities.Count);
            args["script"] = "SELECT ALL\nJOIN";
            await Call(client, token, "script.execute", args);
            Assert.Equal(EntityKind.Polyline, Assert.Single(owner.ActiveDrawing.Entities).Kind);
            await Call(client, token, "history.undo", Args());
            Assert.Equal(5, owner.ActiveDrawing.Entities.Count);
            await Call(client, token, "history.undo", Args());
            Assert.Equal(outline.Id, Assert.Single(owner.ActiveDrawing.Entities).Id);
            await Call(client, token, "history.undo", Args());
            Assert.Empty(owner.ActiveDrawing.Entities);
        });

    [Fact]
    public Task EditingTargetsTheActiveDrawingAndEnforcesSingleCommandBoundaries() =>
        InDesktop(true, true, async (client, owner, directory, token) =>
        {
            owner.NewTemporaryDrawing();
            var original = owner.ActiveDrawing!;
            var id = original.Id;
            var args = new Dictionary<string, object?> { ["drawingId"] = id, ["command"] = "LINE 0,0 3,4" };
            await Call(client, token, "drawing.create");
            await Call(client, token, "entity.create", args, error: true);
            Assert.Empty(owner.ActiveDrawing!.Entities);
            await Call(client, token, "drawing.activate", new() { ["drawingId"] = id });
            var layer = new Dictionary<string, object?> { ["drawingId"] = id, ["name"] = "MCP\nERASE" };
            await Call(client, token, "layer.create", layer, error: true);
            layer["name"] = "MCP layer";
            layer["color"] = "#123456";
            layer["weight"] = .3;
            await Call(client, token, "layer.create", layer);
            Assert.Equal("MCP layer", original.GetActiveLayer()!.Name);
            args["command"] = "POL 5 EDGE 0,0 10,0";
            await Call(client, token, "entity.create", args);
            var polygon = Assert.Single(original.Entities);
            Assert.Equal(EntityKind.Polyline, polygon.Kind);
            Assert.Equal(6, polygon.Points.Count);
            Assert.Equal(polygon.Points[0], polygon.Points[^1]);
            await Call(client, token, "history.undo", new() { ["drawingId"] = id });
            args["command"] = "EL 0,0 8 3 30";
            await Call(client, token, "entity.create", args);
            Assert.Equal(EntityKind.Ellipse, Assert.Single(original.Entities).Kind);
            await Call(client, token, "history.undo", new() { ["drawingId"] = id });
            args["command"] = "EA 0,0 8 3 90 -120 30";
            await Call(client, token, "entity.create", args);
            Assert.Equal(EntityKind.EllipticalArc, Assert.Single(original.Entities).Kind);
            await Call(client, token, "history.undo", new() { ["drawingId"] = id });
            args["command"] = "LINE 0,0 3,4";
            await Call(client, token, "entity.create", args);
            var entity = Assert.Single(original.Entities);
            args["command"] = "LINE 1,1 2,2\nERASE";
            await Call(client, token, "entity.create", args, error: true);
            args["entityId"] = entity.Id;
            args["command"] = "MOVE @2,1";
            original.GetActiveLayer()!.IsLocked = true;
            await Call(client, token, "entity.modify", args, error: true);
            original.Layers[^1].IsLocked = false;
            await Call(client, token, "entity.modify", args);
            Assert.Equal(new CadPoint(2, 1), Assert.Single(original.Entities).Points[0]);
            args["command"] = "ARRAY LINEAR 3 @5,0";
            await Call(client, token, "entity.modify", args);
            Assert.Equal(3, original.Entities.Count);
            Assert.Equal(new CadPoint(12, 1), original.Entities[2].Points[0]);
            args["command"] = "STRETCH 0,0 30,30 @1,2";
            await Call(client, token, "entity.modify", args);
            Assert.Equal(new CadPoint(3, 3), entity.Points[0]);
            Assert.Equal(new CadPoint(12, 1), original.Entities[2].Points[0]);
            await Call(client, token, "history.undo", new() { ["drawingId"] = id });
            await Call(client, token, "history.undo", new() { ["drawingId"] = id });
            Assert.Same(entity, Assert.Single(original.Entities));
            args["command"] = "SET LENGTH 2 * 5";
            await Call(client, token, "entity.modify", args);
            Assert.Equal(8, entity.Points[1].X, 9);
            Assert.Equal(9, entity.Points[1].Y, 9);
            var editor = owner.PropertyEditor!;
            editor.Fields.Single(f => f.Property.Key == "LENGTH").Value = "13";
            args["command"] = "SET LENGTH 1";
            await Call(client, token, "entity.modify", args, error: true);
            Assert.True(editor.Pending);
            editor.Cancel();
            args["command"] = "SET LENGTH -5";
            await Call(client, token, "entity.modify", args, error: true);
            args["command"] = "SET LENGTH 2\nERASE";
            await Call(client, token, "entity.modify", args, error: true);
            Assert.Same(entity, Assert.Single(original.Entities));
            Assert.Equal(8, entity.Points[1].X, 9);
            args["command"] = "SPLIT 2,1";
            await Call(client, token, "entity.modify", args, error: true);
            args["command"] = "SPLIT 5,5";
            await Call(client, token, "entity.modify", args);
            Assert.Equal(2, original.Entities.Count);
            Assert.Equal(entity.Id, original.Entities[0].Id);
            Assert.Equal(original.Entities[0].Points[^1], original.Entities[1].Points[0]);
            Assert.Equal(5, original.Entities[0].Points[^1].X, 9);
            await Call(client, token, "entity.create", new() { ["drawingId"] = id, ["command"] = "LINE 3.5,0 3.5,6" });
            args["command"] = "TRIM 2.75,2\nERASE";
            await Call(client, token, "entity.modify", args, error: true);
            args["command"] = "TRIM 2.75,2 BY #003";
            await Call(client, token, "entity.modify", args);
            Assert.Equal(3.5, entity.Points[0].X, 9);
            Assert.Equal(3, entity.Points[0].Y, 9);
            await Call(client, token, "entity.create", new() { ["drawingId"] = id, ["command"] = "LINE 2,-2 2,6" });
            args["command"] = "EXTEND END TO #004";
            await Call(client, token, "entity.modify", args, error: true);
            args["command"] = "EXTEND START TO #004";
            await Call(client, token, "entity.modify", args);
            Assert.Equal(2, entity.Points[0].X, 9);
            Assert.Equal(1, entity.Points[0].Y, 9);
            await Call(client, token, "entity.create", new() { ["drawingId"] = id, ["command"] = "DHO 0,0 40,30 0,-10" });
            Assert.Equal(0, original.Entities[^1].DimensionAxisDegrees);
            Assert.Equal(-10, original.Entities[^1].DimensionOffset);
            await Call(client, token, "entity.create", new() { ["drawingId"] = id, ["command"] = "CIRCLE 20,0 5" });
            await Call(client, token, "entity.create", new() { ["drawingId"] = id, ["command"] = "DIMRADIUS #006 30,10" });
            Assert.Equal(DimensionKind.Radius, original.Entities[^1].DimensionKind);
            await Call(client, token, "entity.create", new() { ["drawingId"] = id, ["command"] = "DDI #006 10,10" });
            Assert.Equal(DimensionKind.Diameter, original.Entities[^1].DimensionKind);
            await Call(client, token, "entity.create", new() { ["drawingId"] = id, ["command"] = "DAN 10,0 0,0 0,10 5,5" });
            Assert.Equal(DimensionKind.Angular, original.Entities[^1].DimensionKind);
            args["command"] = "OFFSET 5 2,10";
            await Call(client, token, "entity.modify", args);
            Assert.NotEqual(entity.Id, original.Entities[^1].Id);
            Assert.Equal(-2, original.Entities[^1].Points[0].X, 9);
            Assert.Equal(4, original.Entities[^1].Points[0].Y, 9);
            Assert.Equal(2, entity.Points[0].X, 9);
            var path = Path.Combine(directory, "approved.dfdraw");
            owner.RequestSavePathAsync = _ => Task.FromResult<string?>(null);
            await Call(client, token, "drawing.save", new() { ["drawingId"] = id }, error: true);
            Assert.False(File.Exists(path));
            owner.RequestSavePathAsync = _ => Task.FromResult<string?>(path);
            await Call(client, token, "drawing.save", new() { ["drawingId"] = id });
            Assert.True(File.Exists(path));
            Assert.False(owner.SelectedDrawingTab!.IsDirty);
        });
}
