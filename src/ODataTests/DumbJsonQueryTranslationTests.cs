using System.Text.Json.Nodes;
using Microsoft.OData.Edm;
using ODataTests.Common;

namespace ODataTests;

public class DumbJsonQueryTranslationTests
{
    private static readonly Uri ServiceRoot = ODataTestModel.ServiceRoot;
    private static readonly IEdmModel Model = ODataTestModel.Build();

    private static QueryParameters Parse(string relativeRequestUri) =>
        QueryParametersParser.Parse(Model, ServiceRoot, relativeRequestUri);

    [Fact]
    public void Translate_Equals_ProducesExactMatchValue()
    {
        var query = Parse("Products?$filter=Name eq 'Widget'");

        var json = DumbJsonQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"Name":"Widget"}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_Contains_ProducesSubstringMatchValueWithTheSameShapeAsEquals()
    {
        var query = Parse("Products?$filter=contains(Name, 'idg')");

        var json = DumbJsonQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"Name":"idg"}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_AndOfEqualsAndContains_ProducesOneFlatObjectMixingBothMatchKinds()
    {
        var query = Parse("Products?$filter=Price eq 10 and contains(Name, 'idg')");

        var json = DumbJsonQueryTranslator.Translate(query);

        var expected = JsonNode.Parse("""{"Price":10,"Name":"idg"}""");
        Assert.True(JsonNode.DeepEquals(expected, json), json.ToJsonString());
    }

    [Fact]
    public void Translate_NoFilter_ProducesEmptyObject()
    {
        var query = Parse("Products");

        var json = DumbJsonQueryTranslator.Translate(query);

        Assert.Empty(json);
    }

    [Fact]
    public void Translate_Or_ThrowsBecauseTheFormatHasNoLogicalOperators()
    {
        var query = Parse("Products?$filter=Name eq 'Widget' or Name eq 'Gadget'");

        var exception = Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(query));
        Assert.Contains("Or", exception.Message);
    }

    [Fact]
    public void Translate_UnsupportedOperator_ThrowsNamingTheOperator()
    {
        var query = Parse("Products?$filter=Price gt 10");

        var exception = Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(query));
        Assert.Contains("GreaterThan", exception.Message);
    }

    [Fact]
    public void Translate_UnsupportedFunction_ThrowsNamingTheFunction()
    {
        var query = Parse("Products?$filter=startswith(Name, 'Wid')");

        var exception = Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(query));
        Assert.Contains("startswith", exception.Message);
    }

    [Fact]
    public void Translate_DuplicateField_ThrowsBecauseTheFlatShapeWouldLoseACondition()
    {
        var query = Parse("Products?$filter=Name eq 'Widget' and contains(Name, 'idg')");

        var exception = Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(query));
        Assert.Contains("Name", exception.Message);
    }

    [Fact]
    public void Translate_OrderByPresent_ThrowsBecauseTheFormatCannotRepresentSorting()
    {
        var query = Parse("Products?$filter=Name eq 'Widget'&$orderby=Price desc");

        var exception = Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(query));
        Assert.Contains("$orderby", exception.Message);
    }

    [Fact]
    public void Translate_TopSkipSelectExpandSearchPresent_EachThrows()
    {
        Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(Parse("Products?$top=5")));
        Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(Parse("Products?$skip=5")));
        Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(Parse("Products?$select=Name")));
        Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(Parse("Products?$expand=Category")));
        Assert.Throws<NotSupportedException>(() => DumbJsonQueryTranslator.Translate(Parse("Products?$search=Widget")));
    }
}
