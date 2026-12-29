using System.Text.Json;
using System.Text.Json.Nodes;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class DrawingViewTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    private void Run(params string[] commands)
    {
        foreach (var command in commands)
        {
            var result = _engine.Execute(command);
            Assert.True(result.Success, $"{command} — {result.Message}");
        }
    }

    [Fact]
    public void LegacyMembersBecomeOneOwnedViewAndBadReferencesAreRejected()
    {
        Run("RECT 0,0 30,15", "C 10,10 1");
        var json = JsonSerializer.SerializeToNode(Drawing)!;
        json.AsObject().Remove("Views");
        json["FormatVersion"] = 16;
        var id = Guid.NewGuid();
        foreach (var member in json["Entities"]!.AsArray())
            member!["view"] = JsonSerializer.SerializeToNode(new { Id = id, Name = "Lug", Scale = 3 });
        var drawing = json.Deserialize<DrawingDocument>()!;
        var view = Assert.Single(drawing.Views);
        Assert.Equal(id, view.Id);
        Assert.Equal(3, view.Scale);
        Assert.Equal(drawing.Entities.Select(e => e.Id), view.MemberIds);
        Assert.All(drawing.Entities, e => Assert.Same(view, e.View));
        var saved = JsonSerializer.SerializeToNode(drawing)!;
        Assert.All(saved["Entities"]!.AsArray(), e => Assert.Null(e!["view"]));
        saved["Views"]![0]!["MemberIds"]![0] = Guid.NewGuid();
        Assert.Throws<JsonException>(() => saved.Deserialize<DrawingDocument>());
    }

    [Fact]
    public void CopiesAndHistoryKeepIndependentViewsWithoutDanglingMembers()
    {
        Run("RECT 0,0 30,15", "SELECT LAST", "DRAFT VIEW Lug", "COPY 0,0 40,0");
        Assert.Equal(["Lug", "Lug 2"], Drawing.Views.Select(v => v.Name));
        var copy = Drawing.Views[1];
        Run("SELECT VIEW \"Lug 2\"", "ERASE");
        Assert.Single(Drawing.Views);
        Run("UNDO");
        Assert.Equal(copy.Id, Drawing.Views[1].Id);
        Run("REDO");
        Assert.Single(Drawing.Views);
    }
}
