using Microsoft.OData.Edm;
using Microsoft.OData.UriParser;
using ODataTests.Common;

namespace ODataTests;

public class QueryOptionParsingTests
{
    private static readonly Uri ServiceRoot = ODataTestModel.ServiceRoot;
    private static readonly IEdmModel Model = ODataTestModel.Build();

    private static ODataUriParser CreateParser(string relativeRequestUri)
    {
        return new ODataUriParser(Model, ServiceRoot, new Uri(ServiceRoot, relativeRequestUri));
    }

    [Fact]
    public void ParseFilter_ProducesFilterClauseMatchingWrittenExpression()
    {
        var parser = CreateParser("Products?$filter=Name eq 'Widget'");

        FilterClause filterClause = parser.ParseFilter();

        var comparison = Assert.IsType<BinaryOperatorNode>(filterClause.Expression);
        Assert.Equal(BinaryOperatorKind.Equal, comparison.OperatorKind);

        // Name is non-nullable, so the parser wraps the property access in a ConvertNode
        // to reconcile it with the nullable Edm.String type inferred for the 'Widget' literal.
        var left = comparison.Left is ConvertNode convertNode ? convertNode.Source : comparison.Left;
        var propertyAccess = Assert.IsType<SingleValuePropertyAccessNode>(left);
        Assert.Equal("Name", propertyAccess.Property.Name);

        var constant = Assert.IsType<ConstantNode>(comparison.Right);
        Assert.Equal("Widget", constant.Value);
    }

    [Fact]
    public void ParseOrderBy_ProducesOrderByClauseMatchingWrittenExpressionsAndDirections()
    {
        var parser = CreateParser("Products?$orderby=Name asc,Price desc");

        OrderByClause orderByClause = parser.ParseOrderBy();

        var firstProperty = Assert.IsType<SingleValuePropertyAccessNode>(orderByClause.Expression);
        Assert.Equal("Name", firstProperty.Property.Name);
        Assert.Equal(OrderByDirection.Ascending, orderByClause.Direction);

        Assert.NotNull(orderByClause.ThenBy);
        var secondProperty = Assert.IsType<SingleValuePropertyAccessNode>(orderByClause.ThenBy!.Expression);
        Assert.Equal("Price", secondProperty.Property.Name);
        Assert.Equal(OrderByDirection.Descending, orderByClause.ThenBy.Direction);
        Assert.Null(orderByClause.ThenBy.ThenBy);
    }

    [Fact]
    public void ParseTop_ProducesValueMatchingWrittenTop()
    {
        var parser = CreateParser("Products?$top=5");

        long? top = parser.ParseTop();

        Assert.Equal(5, top);
    }

    [Fact]
    public void ParseSkip_ProducesValueMatchingWrittenSkip()
    {
        var parser = CreateParser("Products?$skip=10");

        long? skip = parser.ParseSkip();

        Assert.Equal(10, skip);
    }

    [Fact]
    public void ParseSelectAndExpand_WithSelect_ProducesSelectExpandClauseMatchingWrittenProperty()
    {
        var parser = CreateParser("Products?$select=Name");

        SelectExpandClause selectExpandClause = parser.ParseSelectAndExpand();

        Assert.False(selectExpandClause.AllSelected);
        var selectItem = Assert.Single(selectExpandClause.SelectedItems);
        var pathSelectItem = Assert.IsType<PathSelectItem>(selectItem);
        var segment = Assert.IsType<PropertySegment>(Assert.Single(pathSelectItem.SelectedPath));
        Assert.Equal("Name", segment.Property.Name);
    }

    [Fact]
    public void ParseSelectAndExpand_WithExpand_ProducesSelectExpandClauseMatchingWrittenNavigationProperty()
    {
        var parser = CreateParser("Products?$expand=Category");

        SelectExpandClause selectExpandClause = parser.ParseSelectAndExpand();

        var selectItem = Assert.Single(selectExpandClause.SelectedItems);
        var expandedItem = Assert.IsType<ExpandedNavigationSelectItem>(selectItem);
        var navigationSegment = Assert.IsType<NavigationPropertySegment>(Assert.Single(expandedItem.PathToNavigationProperty));
        Assert.Equal("Category", navigationSegment.NavigationProperty.Name);
    }

    [Fact]
    public void ParseSearch_ProducesSearchClauseMatchingWrittenTerm()
    {
        var parser = CreateParser("Products?$search=Widget");

        SearchClause searchClause = parser.ParseSearch();

        var searchTerm = Assert.IsType<SearchTermNode>(searchClause.Expression);
        Assert.Equal("Widget", searchTerm.Text);
    }
}
