using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.OData.UriParser;

namespace ODataTests.Common;

/// <summary>
/// Translates an OData filter/search node tree into a MongoDB-style JSON query object, e.g.
/// "Name eq 'Widget' and Price gt 10" becomes {"$and":[{"Name":{"$eq":"Widget"}},{"Price":{"$gt":10}}]}.
///
/// Unlike <see cref="ODataClauseRebinder"/> (which maps OData's generic AST onto another OData AST of the
/// same shape), Mongo's query language is field-keyed rather than tree-of-operators, so only a handful of
/// OData node kinds have a natural translation here: comparisons collapse into "{field: {$op: value}}",
/// $and/$or/not compose those, "in" maps directly to "$in", and contains/startswith/endswith map onto
/// "$regex" (the only OData string functions with a native single-field query-language equivalent — most
/// OData scalar functions, like tolower or year, have no non-aggregation Mongo equivalent and are rejected
/// with a clear message naming the function, rather than silently producing a wrong query).
/// </summary>
public static class JsonQlFilterTranslator
{
    private static readonly IReadOnlyDictionary<BinaryOperatorKind, string> ComparisonOperators = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.Equal] = "$eq",
        [BinaryOperatorKind.NotEqual] = "$ne",
        [BinaryOperatorKind.GreaterThan] = "$gt",
        [BinaryOperatorKind.GreaterThanOrEqual] = "$gte",
        [BinaryOperatorKind.LessThan] = "$lt",
        [BinaryOperatorKind.LessThanOrEqual] = "$lte",
    };

    private static readonly IReadOnlyDictionary<BinaryOperatorKind, BinaryOperatorKind> FlippedOperator = new Dictionary<BinaryOperatorKind, BinaryOperatorKind>
    {
        [BinaryOperatorKind.Equal] = BinaryOperatorKind.Equal,
        [BinaryOperatorKind.NotEqual] = BinaryOperatorKind.NotEqual,
        [BinaryOperatorKind.GreaterThan] = BinaryOperatorKind.LessThan,
        [BinaryOperatorKind.GreaterThanOrEqual] = BinaryOperatorKind.LessThanOrEqual,
        [BinaryOperatorKind.LessThan] = BinaryOperatorKind.GreaterThan,
        [BinaryOperatorKind.LessThanOrEqual] = BinaryOperatorKind.GreaterThanOrEqual,
    };

    public static JsonNode TranslateCondition(QueryNode node) => node switch
    {
        ConvertNode convert => TranslateCondition(convert.Source),
        BinaryOperatorNode { OperatorKind: BinaryOperatorKind.And or BinaryOperatorKind.Or } logical => TranslateLogical(logical),
        BinaryOperatorNode comparison => TranslateComparison(comparison),
        UnaryOperatorNode { OperatorKind: UnaryOperatorKind.Not } not => new JsonObject { ["$nor"] = new JsonArray(TranslateCondition(not.Operand)) },
        InNode inNode => TranslateIn(inNode),
        SingleValueFunctionCallNode function => TranslateFunctionPredicate(function),
        _ => throw new NotSupportedException($"Filter node '{node.GetType().Name}' is not supported by {nameof(JsonQlFilterTranslator)}."),
    };

    /// <summary>
    /// Flattens an $orderby clause's ThenBy chain into a single Mongo-style sort document, e.g.
    /// "Name asc,Price desc" becomes {"Name":1,"Price":-1}. Key order is preserved (JsonObject is
    /// insertion-ordered), matching Mongo's own tie-breaking-by-declaration-order semantics.
    /// </summary>
    public static JsonObject TranslateOrderBy(OrderByClause orderBy)
    {
        var sort = new JsonObject();
        for (OrderByClause? current = orderBy; current is not null; current = current.ThenBy)
        {
            var path = ExtractPropertyPath(current.Expression);
            sort[path] = current.Direction == OrderByDirection.Ascending ? 1 : -1;
        }

        return sort;
    }

    public static JsonNode TranslateSearch(SearchClause search) => search.Expression switch
    {
        SearchTermNode term => new JsonObject { ["$text"] = new JsonObject { ["$search"] = term.Text } },
        _ => throw new NotSupportedException($"Search expression '{search.Expression.GetType().Name}' is not supported by {nameof(JsonQlFilterTranslator)}."),
    };

    private static JsonNode TranslateLogical(BinaryOperatorNode node)
    {
        var mongoOperator = node.OperatorKind == BinaryOperatorKind.And ? "$and" : "$or";
        return new JsonObject { [mongoOperator] = new JsonArray(TranslateCondition(node.Left), TranslateCondition(node.Right)) };
    }

    private static JsonNode TranslateComparison(BinaryOperatorNode node)
    {
        if (!ComparisonOperators.TryGetValue(node.OperatorKind, out _))
            throw new NotSupportedException($"Operator '{node.OperatorKind}' is not supported by {nameof(JsonQlFilterTranslator)}.");

        var (propertyNode, valueNode, operatorKind) = IsPropertyAccess(node.Left)
            ? (node.Left, node.Right, node.OperatorKind)
            : IsPropertyAccess(node.Right)
                ? (node.Right, node.Left, FlippedOperator[node.OperatorKind])
                : throw UnsupportedComparisonOperand(node.Left, node.Right);

        var path = ExtractPropertyPath(propertyNode);
        var value = ExtractLiteral(valueNode);

        return new JsonObject { [path] = new JsonObject { [ComparisonOperators[operatorKind]] = value } };
    }

    private static JsonNode TranslateIn(InNode node)
    {
        var path = ExtractPropertyPath(node.Left);

        if (node.Right is not CollectionConstantNode collection)
            throw new NotSupportedException($"'in' over '{node.Right.GetType().Name}' is not supported by {nameof(JsonQlFilterTranslator)}.");

        var values = new JsonArray(collection.Collection.Select(ExtractLiteral).ToArray());
        return new JsonObject { [path] = new JsonObject { ["$in"] = values } };
    }

    private static JsonNode TranslateFunctionPredicate(SingleValueFunctionCallNode function)
    {
        var arguments = function.Parameters.ToList();

        if (arguments.Count == 2 && arguments[0] is not null)
        {
            var path = ExtractPropertyPath(arguments[0]);
            var literalText = ExtractLiteral(arguments[1])?.GetValue<string>()
                ?? throw new NotSupportedException($"Function '{function.Name}' requires a string literal argument.");
            var escaped = Regex.Escape(literalText);

            var pattern = function.Name switch
            {
                "contains" => escaped,
                "startswith" => "^" + escaped,
                "endswith" => escaped + "$",
                _ => null,
            };

            if (pattern is not null)
                return new JsonObject { [path] = new JsonObject { ["$regex"] = pattern } };
        }

        throw new NotSupportedException($"Function '{function.Name}' is not supported by {nameof(JsonQlFilterTranslator)}.");
    }

    private static NotSupportedException UnsupportedComparisonOperand(QueryNode left, QueryNode right)
    {
        var functionCall = ODataQueryNodeHelpers.Unwrap(left) as SingleValueFunctionCallNode
            ?? ODataQueryNodeHelpers.Unwrap(right) as SingleValueFunctionCallNode;
        if (functionCall is not null)
        {
            return new NotSupportedException(
                $"Function '{functionCall.Name}' is not supported by {nameof(JsonQlFilterTranslator)}: comparing its " +
                "result to a literal requires Mongo's $expr, which this translator does not produce.");
        }

        return new NotSupportedException(
            $"Comparisons between two literals or two properties require Mongo's $expr and are not supported by {nameof(JsonQlFilterTranslator)}.");
    }

    private static bool IsPropertyAccess(QueryNode node) => ODataQueryNodeHelpers.IsPropertyAccess(node);

    private static string ExtractPropertyPath(QueryNode node) => ODataQueryNodeHelpers.ExtractPropertyPath(node);

    private static JsonNode? ExtractLiteral(QueryNode node) => ODataQueryNodeHelpers.ExtractLiteral(node);
}
