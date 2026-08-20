using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Query.Validator;
using Microsoft.OData;
using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;
using Microsoft.OData.UriParser;

namespace ODataTests;

/// <summary>
/// Verifies that a property can be restricted from exactly one query option at a time — e.g. usable in
/// $filter but not $orderby — rather than excluded from the model entirely (compare
/// <see cref="ExcludedPropertyParsingTests"/>, where the property doesn't exist in the model at all).
///
/// This restriction is NOT enforced by the raw <see cref="ODataUriParser"/> used everywhere else in this
/// project (confirmed empirically: ParseFilter() happily parses a filter over a property marked
/// IsNotFilterable()). It only exists as Org.OData.Capabilities.V1 vocabulary annotations on the Edm model,
/// and is enforced by Microsoft.AspNetCore.OData's separate query-option-validator layer
/// (FilterQueryOption/OrderByQueryOption/SelectExpandQueryOption + their Validate(ODataValidationSettings)),
/// which is why this file constructs those types instead of just calling parser.ParseFilter() etc.
///
/// Also note: ODataQueryContext built by hand (outside ASP.NET Core's DI-driven AddOData() pipeline) starts
/// with every DefaultQueryConfigurations.EnableXxx flag false, which independently rejects every property —
/// this must be turned on explicitly per option or every test fails regardless of restrictions.
/// </summary>
public class PerClauseRestrictionTests
{
    private class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private class Product
    {
        public int Id { get; set; }

        // Restricted from $filter only.
        public string Name { get; set; } = string.Empty;

        // Restricted from $orderby only.
        public decimal Price { get; set; }

        // Restricted from $select only (see the SelectAndExpand test for why this restriction is never enforced).
        public string InternalCode { get; set; } = string.Empty;

        public int CategoryId { get; set; }

        // Restricted from $expand only.
        public Category? Category { get; set; }
    }

    private static readonly IEdmModel Model = BuildModel();

    private static IEdmModel BuildModel()
    {
        var builder = new ODataConventionModelBuilder();
        builder.EntitySet<Product>("Products");
        builder.EntitySet<Category>("Categories");

        builder.EntityType<Product>().Property(p => p.Name).IsNotFilterable();
        builder.EntityType<Product>().Property(p => p.Price).IsNotSortable();
        builder.EntityType<Product>().Property(p => p.InternalCode).Select(SelectExpandType.Disabled);
        builder.EntityType<Product>().HasOptional(p => p.Category).IsNotExpandable();

        return builder.GetEdmModel();
    }

    private static ODataQueryContext CreateContext()
    {
        var entitySet = Model.EntityContainer.FindEntitySet("Products");
        var path = new ODataPath(new EntitySetSegment(entitySet));
        var context = new ODataQueryContext(Model, typeof(Product), path)
        {
            DefaultQueryConfigurations =
            {
                EnableFilter = true,
                EnableOrderBy = true,
                EnableSelect = true,
                EnableExpand = true,
            },
        };
        return context;
    }

    private static ODataQueryOptionParser CreateOptionParser(IDictionary<string, string> options)
    {
        var entitySet = Model.EntityContainer.FindEntitySet("Products");
        var entityType = Model.SchemaElements.OfType<IEdmEntityType>().Single(t => t.Name == "Product");
        return new ODataQueryOptionParser(Model, entityType, entitySet, options);
    }

    private static void ValidateFilter(string filter) =>
        new FilterQueryOption(filter, CreateContext(), CreateOptionParser(new Dictionary<string, string> { ["$filter"] = filter }))
            .Validate(new ODataValidationSettings());

    private static void ValidateOrderBy(string orderby) =>
        new OrderByQueryOption(orderby, CreateContext(), CreateOptionParser(new Dictionary<string, string> { ["$orderby"] = orderby }))
            .Validate(new ODataValidationSettings());

    private static void ValidateSelectExpand(string? select, string? expand)
    {
        var options = new Dictionary<string, string>();
        if (select is not null) options["$select"] = select;
        if (expand is not null) options["$expand"] = expand;

        new SelectExpandQueryOption(select, expand, CreateContext(), CreateOptionParser(options))
            .Validate(new ODataValidationSettings());
    }

    [Fact]
    public void Filter_OnNotFilterableProperty_ThrowsODataException()
    {
        var exception = Assert.Throws<ODataException>(() => ValidateFilter("Name eq 'Widget'"));
        Assert.Contains("Name", exception.Message);
        Assert.Contains("$filter", exception.Message);
    }

    [Fact]
    public void Filter_OnPropertyRestrictedFromOrderByOnly_StillWorks()
    {
        // Price is IsNotSortable(), which must not leak into $filter.
        ValidateFilter("Price gt 10");
    }

    [Fact]
    public void OrderBy_OnNotSortableProperty_ThrowsODataException()
    {
        var exception = Assert.Throws<ODataException>(() => ValidateOrderBy("Price desc"));
        Assert.Contains("Price", exception.Message);
        Assert.Contains("$orderby", exception.Message);
    }

    [Fact]
    public void OrderBy_OnPropertyRestrictedFromFilterOnly_StillWorks()
    {
        // Name is IsNotFilterable(), which must not leak into $orderby.
        ValidateOrderBy("Name asc");
    }

    [Fact]
    public void Expand_OnNotExpandableNavigationProperty_ThrowsODataException()
    {
        var exception = Assert.Throws<ODataException>(() => ValidateSelectExpand(select: null, expand: "Category"));
        Assert.Contains("Category", exception.Message);
        Assert.Contains("$expand", exception.Message);
    }

    [Fact]
    public void Filter_ThroughNotExpandableNavigationProperty_StillWorks()
    {
        // IsNotExpandable() blocks $expand=Category specifically; it must not block dotting into
        // Category/Name from within $filter, which is a different query option entirely.
        ValidateFilter("Category/Name eq 'Tools'");
    }

    [Fact]
    public void Select_HasNoEnforcedPerPropertyRestriction_UnlikeFilterOrderByAndExpand()
    {
        // Unlike IsNotFilterable/IsNotSortable/IsNotExpandable, Property(...).Select(SelectExpandType.Disabled)
        // only feeds the Capabilities vocabulary annotations used for metadata/CSDL generation - it is not
        // consulted by SelectExpandQueryValidator, so an explicitly "disabled" property still validates fine.
        // This asymmetry across $filter/$orderby/$expand vs $select is a real limitation of this library
        // version, not a gap in this test: there is no ISelectQueryValidator-level rejection to assert on.
        ValidateSelectExpand(select: "InternalCode", expand: null);
    }
}
