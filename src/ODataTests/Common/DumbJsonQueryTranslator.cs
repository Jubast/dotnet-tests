using System.Text.Json.Nodes;
using Microsoft.OData.UriParser;

namespace ODataTests.Common;

/// <summary>
/// Translates a <see cref="QueryParameters"/> into the "dumb" flat JSON query format: { "Field1": "value",
/// "Field2": "substring" }. There is no operator syntax at all — a key's value means an exact match if the
/// original query used "eq" for that field, or a "contains" (substring) match if it used the contains(...)
/// function. Both produce the exact same JSON shape; the format simply does not carry that distinction, which
/// is the whole point of it being "dumb" — the two example keys in the spec ("value represents an exact match
/// in the case of key1 and a contains search in the case of key2") describe exactly that: different fields in
/// the same object, each with whichever semantics its own $filter condition used.
///
/// Because the format has no way to express AND/OR/NOT, ordering, paging, projection, or search, this
/// translator only accepts a $filter that is a flat AND-chain of "property eq constant" / "contains(property,
/// constant)" conditions, each on a distinct field, and rejects (loudly, naming the offending construct)
/// anything else: OrderBy/Top/Skip/SelectExpand/Search being set at all, any operator other than eq, any
/// function other than contains, OR/NOT, property-vs-property comparisons, or two conditions on the same field
/// (which the flat shape would silently collapse into one).
/// </summary>
public static class DumbJsonQueryTranslator
{
    public static JsonObject Translate(QueryParameters query)
    {
        RejectUnrepresentableOptions(query);

        var document = new JsonObject();
        if (query.Filter is not null)
        {
            foreach (var (field, value) in FlattenConditions(query.Filter.Expression))
            {
                if (!document.TryAdd(field, value))
                {
                    throw new NotSupportedException(
                        $"Field '{field}' appears more than once in the filter; the dumb JSON format can only hold one value per field.");
                }
            }
        }

        return document;
    }

    private static void RejectUnrepresentableOptions(QueryParameters query)
    {
        if (query.OrderBy is not null)
            throw new NotSupportedException("$orderby has no representation in the dumb JSON query format.");

        if (query.Top is not null)
            throw new NotSupportedException("$top has no representation in the dumb JSON query format.");

        if (query.Skip is not null)
            throw new NotSupportedException("$skip has no representation in the dumb JSON query format.");

        if (query.SelectExpand is not null)
            throw new NotSupportedException("$select/$expand have no representation in the dumb JSON query format.");

        if (query.Search is not null)
            throw new NotSupportedException("$search has no representation in the dumb JSON query format.");
    }

    private static IEnumerable<(string Field, JsonNode? Value)> FlattenConditions(QueryNode node)
    {
        switch (node)
        {
            case ConvertNode convert:
                foreach (var pair in FlattenConditions(convert.Source))
                    yield return pair;
                break;

            case BinaryOperatorNode { OperatorKind: BinaryOperatorKind.And } and:
                foreach (var pair in FlattenConditions(and.Left))
                    yield return pair;
                foreach (var pair in FlattenConditions(and.Right))
                    yield return pair;
                break;

            default:
                yield return TranslateCondition(node);
                break;
        }
    }

    private static (string Field, JsonNode? Value) TranslateCondition(QueryNode node) => node switch
    {
        BinaryOperatorNode { OperatorKind: BinaryOperatorKind.Equal } equal => TranslateEquals(equal),
        SingleValueFunctionCallNode { Name: "contains" } contains => TranslateContains(contains),
        BinaryOperatorNode binary => throw new NotSupportedException(
            $"Operator '{binary.OperatorKind}' is not supported by the dumb JSON query format; only 'eq' and 'contains(...)' are."),
        SingleValueFunctionCallNode function => throw new NotSupportedException(
            $"Function '{function.Name}' is not supported by the dumb JSON query format; only 'contains' is."),
        _ => throw new NotSupportedException($"Filter node '{node.GetType().Name}' is not supported by the dumb JSON query format."),
    };

    private static (string, JsonNode?) TranslateEquals(BinaryOperatorNode node)
    {
        var (propertyNode, valueNode) = ODataQueryNodeHelpers.IsPropertyAccess(node.Left)
            ? (node.Left, node.Right)
            : ODataQueryNodeHelpers.IsPropertyAccess(node.Right)
                ? (node.Right, node.Left)
                : throw new NotSupportedException(
                    "Comparisons between two literals or two properties are not supported by the dumb JSON query format.");

        return (ODataQueryNodeHelpers.ExtractPropertyPath(propertyNode), ODataQueryNodeHelpers.ExtractLiteral(valueNode));
    }

    private static (string, JsonNode?) TranslateContains(SingleValueFunctionCallNode function)
    {
        var arguments = function.Parameters.ToList();
        if (arguments.Count != 2 || !ODataQueryNodeHelpers.IsPropertyAccess(arguments[0]))
        {
            throw new NotSupportedException(
                "contains(...) must compare a property to a literal to be supported by the dumb JSON query format.");
        }

        return (ODataQueryNodeHelpers.ExtractPropertyPath(arguments[0]), ODataQueryNodeHelpers.ExtractLiteral(arguments[1]));
    }
}
