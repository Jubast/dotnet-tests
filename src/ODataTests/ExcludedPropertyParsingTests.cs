using Microsoft.OData;
using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;
using Microsoft.OData.UriParser;

namespace ODataTests;

/// <summary>
/// Verifies that a property excluded from the Edm model via ODataConventionModelBuilder's Ignore() becomes
/// genuinely unusable in every query option that references properties by name.
///
/// $search and $top/$skip are deliberately not covered here: $search's grammar is a free-text expression that
/// never names a model property, and $top/$skip are plain integers — exclusion has no observable effect on
/// either, so there is nothing meaningful to assert.
/// </summary>
public class ExcludedPropertyParsingTests
{
    private class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private class Product
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string InternalNotes { get; set; } = string.Empty;
        public int CategoryId { get; set; }
        public Category? Category { get; set; }
    }

    private static readonly Uri ServiceRoot = new("http://localhost/odata/");
    private static readonly IEdmModel Model = BuildModelWithExclusions();

    private static IEdmModel BuildModelWithExclusions()
    {
        var builder = new ODataConventionModelBuilder();
        builder.EntitySet<Product>("Products");
        builder.EntitySet<Category>("Categories");

        // InternalNotes is a real CLR property but must never be reachable through OData.
        builder.EntityType<Product>().Ignore(p => p.InternalNotes);
        // Excluded here specifically to prove $expand rejects an excluded navigation property too.
        builder.EntityType<Product>().Ignore(p => p.Category);

        return builder.GetEdmModel();
    }

    private static ODataUriParser CreateParser(string relativeRequestUri) =>
        new(Model, ServiceRoot, new Uri(ServiceRoot, relativeRequestUri));

    [Fact]
    public void ExcludedProperty_IsNotPresentOnTheEdmEntityType()
    {
        var entityType = Model.SchemaElements.OfType<IEdmEntityType>().Single(t => t.Name == "Product");

        Assert.Null(entityType.FindProperty("InternalNotes"));
        Assert.Null(entityType.FindProperty("Category"));
    }

    [Fact]
    public void Filter_OnExcludedProperty_ThrowsODataException()
    {
        var parser = CreateParser("Products?$filter=InternalNotes eq 'x'");

        var exception = Assert.Throws<ODataException>(() => parser.ParseFilter());
        Assert.Contains("InternalNotes", exception.Message);
    }

    [Fact]
    public void OrderBy_OnExcludedProperty_ThrowsODataException()
    {
        var parser = CreateParser("Products?$orderby=InternalNotes");

        var exception = Assert.Throws<ODataException>(() => parser.ParseOrderBy());
        Assert.Contains("InternalNotes", exception.Message);
    }

    [Fact]
    public void Select_OnExcludedProperty_ThrowsODataException()
    {
        var parser = CreateParser("Products?$select=InternalNotes");

        var exception = Assert.Throws<ODataException>(() => parser.ParseSelectAndExpand());
        Assert.Contains("InternalNotes", exception.Message);
    }

    [Fact]
    public void Expand_OnExcludedNavigationProperty_ThrowsODataException()
    {
        var parser = CreateParser("Products?$expand=Category");

        var exception = Assert.Throws<ODataException>(() => parser.ParseSelectAndExpand());
        Assert.Contains("Category", exception.Message);
    }

    [Fact]
    public void Filter_OnRemainingProperty_StillParsesSuccessfully()
    {
        var parser = CreateParser("Products?$filter=Name eq 'Widget'");

        var filterClause = parser.ParseFilter();

        Assert.NotNull(filterClause);
    }
}
