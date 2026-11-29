using Bunit;
using Farmsley.Tests.Services;
using Farmsley.Web.Components.Pages.Paddocks;
using Farmsley.Web.Domain;

namespace Farmsley.Tests.Components;

/// <summary>
/// The paddock pages around the map. The map itself runs in the browser, so these tests stand in for it
/// by raising the same events it sends back to Blazor.
/// </summary>
public class PaddockMapPagesTests : ComponentTestBase
{
    private static readonly string Square = PaddockBoundaryTests.Polygon((149, -35), (149.01, -35), (149.01, -35.01), (149, -35.01));

    public PaddockMapPagesTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Fact]
    public void Detail_HasNoHandTypedAreaField()
    {
        var cut = RenderDetail(AddPaddock("North"));

        Assert.DoesNotContain("type=\"number\"", cut.Markup);
        Assert.Contains("Draw the boundary below", cut.Find("#paddock-area").TextContent);
    }

    [Fact]
    public async Task DrawingABoundary_SavesItAndWorksOutTheArea()
    {
        var id = AddPaddock("North");
        var cut = RenderDetail(id);

        await DrawAsync(cut, Square);

        var saved = Db().Paddocks.Single();
        Assert.Equal(Square, saved.Boundary);
        Assert.Equal(101.50m, saved.AreaHectares);
        Assert.Contains("Boundary saved: 101.5 ha.", cut.Markup);
        Assert.Contains("101.5 ha", cut.Find("#paddock-area").TextContent);
    }

    [Fact]
    public async Task RemovingTheBoundary_ClearsTheArea()
    {
        var id = AddPaddock("North", Square, 101.5m);
        var cut = RenderDetail(id);

        await DrawAsync(cut, null);

        var saved = Db().Paddocks.Single();
        Assert.Null(saved.Boundary);
        Assert.Null(saved.AreaHectares);
        Assert.Contains("Boundary removed.", cut.Markup);
    }

    [Fact]
    public async Task UnusableBoundary_IsNotSaved()
    {
        var id = AddPaddock("North", Square, 101.5m);
        var cut = RenderDetail(id);

        await DrawAsync(cut, "{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,1],[0,0]]]}");

        Assert.Equal(Square, Db().Paddocks.Single().Boundary);
        Assert.Contains("at least three corners", cut.Markup);
    }

    [Fact]
    public async Task SavingTheFormAfterDrawing_KeepsTheBoundary()
    {
        var id = AddPaddock("North");
        var cut = RenderDetail(id);
        await DrawAsync(cut, Square);

        cut.Find("label:contains('Notes') + textarea").Change("Good feed");
        cut.Find("form").Submit();

        var saved = Db().Paddocks.Single();
        Assert.Equal("Good feed", saved.Notes);
        Assert.Equal(Square, saved.Boundary);
        Assert.Equal(101.50m, saved.AreaHectares);
    }

    [Fact]
    public void Detail_ExplainsHandEnteredAreas()
    {
        var cut = RenderDetail(AddPaddock("Old", boundary: null, area: 12m));

        Assert.Contains("entered by hand", cut.Find("#paddock-area").TextContent);
    }

    [Fact]
    public void List_ShowsTheFarmMapOnceABoundaryExists()
    {
        AddPaddock("North");
        Assert.Empty(Render<PaddockList>().FindComponents<PaddockMap>());

        AddPaddock("South", Square, 101.5m);
        var cut = Render<PaddockList>();

        var map = cut.FindComponent<PaddockMap>();
        Assert.Null(map.Instance.EditId);
        Assert.Equal(2, map.Instance.Paddocks.Count);
        Assert.Contains("<td>101.5</td>", cut.Markup);
    }

    [Fact]
    public void List_AddPaddockHasNoAreaField()
    {
        Assert.DoesNotContain("Area (ha)\"", Render<PaddockList>().Find("form").OuterHtml);
    }

    private int AddPaddock(string name, string? boundary = null, decimal? area = null)
    {
        using var db = Db();
        var paddock = new Paddock { Name = name, Boundary = boundary, AreaHectares = area };
        db.Paddocks.Add(paddock);
        db.SaveChanges();
        return paddock.Id;
    }

    private IRenderedComponent<PaddockDetail> RenderDetail(int id) => Render<PaddockDetail>(p => p.Add(x => x.Id, id));

    /// <summary>Sends an outline from the map, as the browser does after drawing, editing or removing it.</summary>
    private static Task DrawAsync(IRenderedComponent<PaddockDetail> cut, string? geoJson)
    {
        var map = cut.FindComponent<PaddockMap>();
        return cut.InvokeAsync(() => map.Instance.OnBoundaryChanged(geoJson));
    }
}
