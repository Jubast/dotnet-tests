using Microsoft.OData.Edm;
using Microsoft.OData.UriParser;
using ODataTests.Common;

namespace ODataTests;

public class QueryParametersRebindingTests
{
    private static readonly IEdmModel ApiModel = CleanArchitectureModel.BuildApiModel();
    private static readonly IEdmModel PersistenceModel = CleanArchitectureModel.BuildPersistenceModel();
    private static readonly Uri ServiceRoot = CleanArchitectureModel.ServiceRoot;

    private static QueryParameters ParseApiQuery(string relativeRequestUri) =>
        QueryParametersParser.Parse(ApiModel, ServiceRoot, relativeRequestUri);

    private static QueryParameters RebindToEntityModel(QueryParameters apiQuery) =>
        QueryParametersRebinder.Rebind(apiQuery, PersistenceModel, CleanArchitectureModel.ApiToPersistenceSchemaMap);

    [Fact]
    public void Rebind_Filter_RemapsRenamedPropertyOntoEntityModel()
    {
        var apiQuery = ParseApiQuery("Products?$filter=Name eq 'Widget'");

        var entityQuery = RebindToEntityModel(apiQuery);

        var comparison = Assert.IsType<BinaryOperatorNode>(entityQuery.Filter!.Expression);
        var left = comparison.Left is ConvertNode convertNode ? convertNode.Source : comparison.Left;
        var propertyAccess = Assert.IsType<SingleValuePropertyAccessNode>(left);
        Assert.Equal("Title", propertyAccess.Property.Name);
        Assert.Equal("ProductEntity", ((IEdmSchemaElement)propertyAccess.Property.DeclaringType).Name);

        var constant = Assert.IsType<ConstantNode>(comparison.Right);
        Assert.Equal("Widget", constant.Value);

        Assert.Equal(
            "ProductEntity", ((IEdmSchemaElement)entityQuery.Filter.RangeVariable.TypeReference.Definition).Name);
    }

    [Fact]
    public void Rebind_Filter_PreservesFunctionCallsAndOperatorsWhileRemappingArguments()
    {
        var apiQuery = ParseApiQuery("Products?$filter=contains(Name, 'idg') and Price gt 10");

        var entityQuery = RebindToEntityModel(apiQuery);

        var and = Assert.IsType<BinaryOperatorNode>(entityQuery.Filter!.Expression);
        Assert.Equal(BinaryOperatorKind.And, and.OperatorKind);

        var containsCall = Assert.IsType<SingleValueFunctionCallNode>(and.Left);
        Assert.Equal("contains", containsCall.Name);
        var containsArgument = containsCall.Parameters.First();
        var unwrappedArgument = containsArgument is ConvertNode c ? c.Source : containsArgument;
        var containsProperty = Assert.IsType<SingleValuePropertyAccessNode>(unwrappedArgument);
        Assert.Equal("Title", containsProperty.Property.Name);

        var priceComparison = Assert.IsType<BinaryOperatorNode>(and.Right);
        Assert.Equal(BinaryOperatorKind.GreaterThan, priceComparison.OperatorKind);
        var priceAccess = Assert.IsType<SingleValuePropertyAccessNode>(priceComparison.Left);
        Assert.Equal("Price", priceAccess.Property.Name);
    }

    [Fact]
    public void Rebind_OrderBy_RemapsRenamedPropertyAcrossEveryThenByLevel()
    {
        var apiQuery = ParseApiQuery("Products?$orderby=Name asc,Price desc");

        var entityQuery = RebindToEntityModel(apiQuery);

        var firstProperty = Assert.IsType<SingleValuePropertyAccessNode>(entityQuery.OrderBy!.Expression);
        Assert.Equal("Title", firstProperty.Property.Name);
        Assert.Equal(OrderByDirection.Ascending, entityQuery.OrderBy.Direction);
        Assert.Equal("ProductEntity", ((IEdmSchemaElement)entityQuery.OrderBy.RangeVariable.TypeReference.Definition).Name);

        var secondProperty = Assert.IsType<SingleValuePropertyAccessNode>(entityQuery.OrderBy.ThenBy!.Expression);
        Assert.Equal("Price", secondProperty.Property.Name);
        Assert.Equal(OrderByDirection.Descending, entityQuery.OrderBy.ThenBy.Direction);
    }

    [Fact]
    public void Rebind_SelectAndExpand_RemapsPropertyAndNavigationAcrossModels()
    {
        var apiQuery = ParseApiQuery("Products?$select=Name&$expand=Category");

        var entityQuery = RebindToEntityModel(apiQuery);

        var selectItem = Assert.IsType<PathSelectItem>(
            entityQuery.SelectExpand!.SelectedItems.Single(i => i is PathSelectItem));
        var selectedSegment = Assert.IsType<PropertySegment>(Assert.Single(selectItem.SelectedPath));
        Assert.Equal("Title", selectedSegment.Property.Name);

        var expandItem = Assert.IsType<ExpandedNavigationSelectItem>(
            entityQuery.SelectExpand.SelectedItems.Single(i => i is ExpandedNavigationSelectItem));
        var navigationSegment = Assert.IsType<NavigationPropertySegment>(Assert.Single(expandItem.PathToNavigationProperty));
        Assert.Equal("Category", navigationSegment.NavigationProperty.Name);
        Assert.Equal("ProductEntity", ((IEdmSchemaElement)navigationSegment.NavigationProperty.DeclaringType).Name);
        Assert.Equal("CategoryEntity", ((IEdmSchemaElement)navigationSegment.NavigationProperty.Type.Definition).Name);
    }

    [Fact]
    public void Rebind_Search_PassesSearchTermThroughUnchanged()
    {
        var apiQuery = ParseApiQuery("Products?$search=Widget");

        var entityQuery = RebindToEntityModel(apiQuery);

        var searchTerm = Assert.IsType<SearchTermNode>(entityQuery.Search!.Expression);
        Assert.Equal("Widget", searchTerm.Text);
    }

    [Fact]
    public void Rebind_TopAndSkip_ArePassedThroughUnchanged()
    {
        var apiQuery = ParseApiQuery("Products?$top=5&$skip=10");

        var entityQuery = RebindToEntityModel(apiQuery);

        Assert.Equal(5, entityQuery.Top);
        Assert.Equal(10, entityQuery.Skip);
    }
}
