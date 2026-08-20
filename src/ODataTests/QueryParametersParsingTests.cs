using Microsoft.OData.Edm;
using Microsoft.OData.UriParser;
using ODataTests.Common;

namespace ODataTests;

public class QueryParametersParsingTests
{
    private static readonly Uri ServiceRoot = ODataTestModel.ServiceRoot;
    private static readonly IEdmModel Model = ODataTestModel.Build();

    private static QueryParameters Parse(string relativeRequestUri)
    {
        return QueryParametersParser.Parse(Model, ServiceRoot, relativeRequestUri);
    }

    [Fact]
    public void Parse_WithAllQueryOptions_PopulatesEveryProperty()
    {
        var queryParameters = Parse(
            "Products?$filter=Name eq 'Widget'&$orderby=Name asc,Price desc&$top=5&$skip=10&$select=Name&$expand=Category&$search=Widget");

        var comparison = Assert.IsType<BinaryOperatorNode>(queryParameters.Filter!.Expression);
        Assert.Equal(BinaryOperatorKind.Equal, comparison.OperatorKind);
        var left = comparison.Left is ConvertNode convertNode ? convertNode.Source : comparison.Left;
        var propertyAccess = Assert.IsType<SingleValuePropertyAccessNode>(left);
        Assert.Equal("Name", propertyAccess.Property.Name);

        var firstOrderBy = Assert.IsType<SingleValuePropertyAccessNode>(queryParameters.OrderBy!.Expression);
        Assert.Equal("Name", firstOrderBy.Property.Name);
        Assert.Equal(OrderByDirection.Ascending, queryParameters.OrderBy.Direction);
        var secondOrderBy = Assert.IsType<SingleValuePropertyAccessNode>(queryParameters.OrderBy.ThenBy!.Expression);
        Assert.Equal("Price", secondOrderBy.Property.Name);
        Assert.Equal(OrderByDirection.Descending, queryParameters.OrderBy.ThenBy.Direction);

        Assert.Equal(5, queryParameters.Top);
        Assert.Equal(10, queryParameters.Skip);

        var selectItem = Assert.IsType<PathSelectItem>(
            queryParameters.SelectExpand!.SelectedItems.Single(i => i is PathSelectItem));
        var selectedSegment = Assert.IsType<PropertySegment>(Assert.Single(selectItem.SelectedPath));
        Assert.Equal("Name", selectedSegment.Property.Name);

        var expandItem = Assert.IsType<ExpandedNavigationSelectItem>(
            queryParameters.SelectExpand!.SelectedItems.Single(i => i is ExpandedNavigationSelectItem));
        var expandedSegment = Assert.IsType<NavigationPropertySegment>(Assert.Single(expandItem.PathToNavigationProperty));
        Assert.Equal("Category", expandedSegment.NavigationProperty.Name);

        var searchTerm = Assert.IsType<SearchTermNode>(queryParameters.Search!.Expression);
        Assert.Equal("Widget", searchTerm.Text);
    }

    [Fact]
    public void Parse_WithNoQueryOptions_LeavesEveryPropertyUnset()
    {
        var queryParameters = Parse("Products");

        Assert.Null(queryParameters.Filter);
        Assert.Null(queryParameters.OrderBy);
        Assert.Null(queryParameters.Top);
        Assert.Null(queryParameters.Skip);
        Assert.Null(queryParameters.SelectExpand);
        Assert.Null(queryParameters.Search);
    }
}
