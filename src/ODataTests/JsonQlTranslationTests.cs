using System.Text.Json.Nodes;
using Microsoft.OData.Edm;
using ODataTests.Common;

namespace ODataTests;

public class JsonQlTranslationTests
{
    private static readonly Uri ServiceRoot = ODataTestModel.ServiceRoot;
    private static readonly IEdmModel Model = ODataTestModel.Build();

    private static QueryParameters Parse(string relativeRequestUri) =>
        QueryParametersParser.Parse(Model, ServiceRoot, relativeRequestUri);

    [Fact]
    public void Translate_SimpleComparison_ProducesMongoStyleFieldOperator()
    {
        var query = Parse("Products?$filter=Name eq 'Widget'");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"filter":{"Name":{"$eq":"Widget"}}}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_ComparisonWithLiteralOnLeft_FlipsOperatorOntoTheProperty()
    {
        var query = Parse("Products?$filter=10 lt Price");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"filter":{"Price":{"$gt":10}}}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_AndOfComparisonAndFunctionCall_ProducesAndOfFieldOperators()
    {
        var query = Parse("Products?$filter=contains(Name, 'idg') and Price gt 10");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""
            {"filter":{"$and":[{"Name":{"$regex":"idg"}},{"Price":{"$gt":10}}]}}
            """);
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_In_ProducesMongoInOperator()
    {
        var query = Parse("Products?$filter=Price in (10,20,30)");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"filter":{"Price":{"$in":[10,20,30]}}}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_Not_ProducesMongoNorOperator()
    {
        var query = Parse("Products?$filter=not (Name eq 'Widget')");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"filter":{"$nor":[{"Name":{"$eq":"Widget"}}]}}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_NavigationPropertyComparison_ProducesDottedFieldPath()
    {
        var query = Parse("Products?$filter=Category/Name eq 'Tools'");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"filter":{"Category.Name":{"$eq":"Tools"}}}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_OrderBy_ProducesMongoSortDocumentInDeclaredOrder()
    {
        var query = Parse("Products?$orderby=Name asc,Price desc");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"sort":{"Name":1,"Price":-1}}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_UnsupportedFunction_ThrowsNamingTheFunction()
    {
        var query = Parse("Products?$filter=tolower(Name) eq 'widget'");

        var exception = Assert.Throws<NotSupportedException>(() => JsonQlQueryTranslator.Translate(query));
        Assert.Contains("tolower", exception.Message);
    }

    [Fact]
    public void Translate_FullQuery_ProducesOneJsonDocumentWithEveryQueryOption()
    {
        var query = Parse(
            "Products?$filter=Name eq 'Widget'&$orderby=Name asc,Price desc&$top=5&$skip=10&$select=Name&$expand=Category&$search=Widget");

        var json = JsonQlQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""
            {
              "filter": {"Name":{"$eq":"Widget"}},
              "sort": {"Name":1,"Price":-1},
              "search": {"$text":{"$search":"Widget"}},
              "select": ["Name"],
              "expand": ["Category"],
              "limit": 5,
              "skip": 10
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }
}
