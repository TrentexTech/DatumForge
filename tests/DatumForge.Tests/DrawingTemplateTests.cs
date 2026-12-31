using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class DrawingTemplateTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly ProjectStore _store = new();
    private string FileName => Path.Combine(_root.FullName, "Fixture.dftemplate");
    public void Dispose() => _root.Delete(true);

    private static DrawingTemplate Capture()
    {
        var source = ProjectStore.NewStandaloneDrawing(new DrawingLettering("Arial"));
        source.DimensionStyle = DimensionStyle.Technical;
        source.Name = "Original";
        source.Revision = 8;
        source.ProjectId = Guid.NewGuid();
        source.Units = DrawingUnits.Inches;
        source.Sheets.Add(new());
        var layer = new DrawingLayer { Name = "Axes", LineType = CadLineType.Center, LineWeightMm = .18 };
        source.Layers.Add(layer);
        source.ActiveLayerId = layer.Id;
        var line = new DrawingEntity
        {
            Kind = EntityKind.Line,
            LayerId = layer.Id,
            Points = [new(0, 0), new(1, 2)],
            View = new DrawingView(Guid.NewGuid(), "Side")
        };
        source.Entities.Add(line);
        source.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Line,
            LayerId = layer.Id,
            Points = [new(1, 2), new(1, 4)],
            Attachment = new(new(line.Id, 1))
        });
        var layout = new LayoutDefinition { GridSpacing = .25, SnapToGrid = false, Zoom = 5, Name = "Other" };
        var template = DrawingTemplate.Capture(source, layout, "  Imperial jig  ");
        Assert.Equal(8, source.Revision);
        Assert.NotNull(source.ProjectId);
        Assert.Single(source.Sheets);
        Assert.NotEqual(source.Id, template.Drawing.Id);
        layer.Name = "Changed";
        line.Points.Clear();
        layout.GridSpacing = 10;
        return template;
    }

    [Fact]
    public async Task TemplateRoundTripsIndependentDrawingsAndLocalReferences()
    {
        await _store.SaveTemplateAsync(FileName, Capture());
        var template = await _store.LoadTemplateAsync(FileName);
        Assert.Equal("Imperial jig", template.Description);
        var a = template.Instantiate();
        var b = template.Instantiate();
        Assert.NotEqual(a.Id, b.Id);
        Assert.NotEqual(a.ModelLayout!.Id, b.ModelLayout!.Id);
        Assert.Equal(a.Id, a.ModelLayout.ActiveDrawingId);
        Assert.Empty(a.Sheets);
        Assert.Null(a.ProjectId);
        Assert.Equal(0, a.Revision);
        Assert.Equal("", a.Name);
        Assert.Equal("Model", a.ModelLayout.Name);
        Assert.Equal(1, a.ModelLayout.Zoom);
        Assert.False(a.ModelLayout.SnapToGrid);
        Assert.Equal(.25, a.ModelLayout.GridSpacing);
        Assert.Equal(DrawingUnits.Inches, a.Units);
        Assert.Equal("Arial", a.LetteringFont);
        Assert.Equal(DimensionStyle.Technical, a.DimensionStyle);
        Assert.Equal("Axes", a.GetActiveLayer()!.Name);
        Assert.Equal(.18, a.GetActiveLayer()!.LineWeightMm);
        Assert.Equal(a.Entities[0].Id, a.Entities[1].Attachment!.First.Source);
        Assert.Equal(a.Entities[0].Id, Assert.Single(Assert.Single(a.Views).MemberIds));
        a.Entities[0].Points.Clear();
        a.Layers.Clear();
        a.ModelLayout.GridSpacing = 2;
        Assert.Equal(2, b.Entities[0].Points.Count);
        Assert.Equal(2, b.Layers.Count);
        Assert.Equal(.25, b.ModelLayout.GridSpacing);
        var path = Path.Combine(_root.FullName, "Instance.dfdraw");
        await _store.SaveNewDrawingAsync(path, b);
        var reopened = await _store.LoadDrawingAsync(path);
        Assert.Equal(21, reopened.FormatVersion);
        Assert.Equal(.25, reopened.ModelLayout!.GridSpacing);
        var detached = ProjectStore.DetachedCopy(reopened);
        Assert.Equal(detached.Id, detached.ModelLayout!.ActiveDrawingId);
        new DocumentSnapshot(null, [detached]).Validate();
    }

    [Fact]
    public async Task ProjectOwnsCopiedLayoutAndKeepsItsOwnDefaults()
    {
        var workspace = await _store.CreateAsync(_root.FullName, "Test");
        var template = Capture();
        var drawing = workspace.AddFromTemplate("Part", template);
        Assert.Throws<ArgumentException>(() => workspace.AddFromTemplate("part", template));
        Assert.Null(drawing.ModelLayout);
        Assert.Equal(workspace.Project.Id, drawing.ProjectId);
        Assert.Equal(2, workspace.Project.Drawings.Count);
        await _store.SaveAsync(workspace);
        var opened = await _store.LoadProjectAsync(workspace.ProjectFilePath);
        Assert.Equal(.25, opened.Project.Layouts.Single(l => l.ActiveDrawingId == drawing.Id).GridSpacing);
        Assert.Equal(DrawingUnits.Inches, opened.Drawings[drawing.Id].Units);
        Assert.Equal(DrawingUnits.Millimeters, opened.AddDrawing("Blank").Units);
        Assert.Equal(25, opened.Project.Layouts.Last().GridSpacing);
    }

    [Fact]
    public async Task RejectsInvalidTemplatesAndProtectsExistingFiles()
    {
        var template = Capture();
        await _store.SaveTemplateAsync(FileName, template);
        var original = await File.ReadAllBytesAsync(FileName);
        await Assert.ThrowsAsync<IOException>(() => _store.SaveTemplateAsync(FileName, Capture()));
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.LoadDrawingAsync(FileName));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.SaveDrawingAsync(FileName, template.Drawing));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.SaveTemplateAsync(FileName + ".dfdraw", template));
        template.Drawing.Entities[0].LayerId = Guid.NewGuid();
        Assert.Throws<InvalidDataException>(() => template.Instantiate());
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.SaveTemplateAsync(FileName, template, true));
        Assert.Equal(original, await File.ReadAllBytesAsync(FileName));
        await File.WriteAllTextAsync(FileName, """{"formatVersion":2}""");
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.LoadTemplateAsync(FileName));
        await File.WriteAllTextAsync(FileName, """{"formatVersion":1,"description":"Missing drawing"}""");
        await Assert.ThrowsAsync<InvalidDataException>(() => _store.LoadTemplateAsync(FileName));
    }
}
