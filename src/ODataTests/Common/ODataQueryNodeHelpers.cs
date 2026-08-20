using System.Text.Json.Nodes;
using Microsoft.OData.UriParser;

namespace ODataTests.Common;

/// <summary>
/// Tree-walking primitives shared by the JSON-producing filter translators (<see cref="JsonQlFilterTranslator"/>,
/// <see cref="DumbJsonQueryTranslator"/>): unwrapping a property/navigation access chain into a dotted field
/// path, and pulling the literal value out of a constant node. Kept separate from the translators themselves
/// because these are generic to "walk an OData node tree", not specific to any one output format's semantics.
/// </summary>
internal static class ODataQueryNodeHelpers
{
    public static QueryNode Unwrap(QueryNode node) => node is ConvertNode convert ? Unwrap(convert.Source) : node;

    public static bool IsPropertyAccess(QueryNode node) => node switch
    {
        ConvertNode convert => IsPropertyAccess(convert.Source),
        SingleValuePropertyAccessNode or SingleNavigationNode => true,
        _ => false,
    };

    public static string ExtractPropertyPath(QueryNode node) => node switch
    {
        ConvertNode convert => ExtractPropertyPath(convert.Source),
        SingleValuePropertyAccessNode property => Prefix(property.Source) + property.Property.Name,
        SingleNavigationNode navigation => Prefix(navigation.Source) + navigation.NavigationProperty.Name,
        _ => throw new NotSupportedException($"'{node.GetType().Name}' is not a property path."),
    };

    private static string Prefix(QueryNode source) =>
        source is ResourceRangeVariableReferenceNode ? string.Empty : ExtractPropertyPath(source) + ".";

    public static JsonNode? ExtractLiteral(QueryNode node) => node switch
    {
        ConvertNode convert => ExtractLiteral(convert.Source),
        ConstantNode constant => JsonValue.Create(constant.Value),
        _ => throw new NotSupportedException($"Expected a literal value but found '{node.GetType().Name}'."),
    };
}
