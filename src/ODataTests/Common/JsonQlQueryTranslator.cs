using System.Text.Json.Nodes;
using Microsoft.OData.UriParser;

namespace ODataTests.Common;

/// <summary>
/// Translates a whole <see cref="QueryParameters"/> into a single MongoDB-flavored JSON document:
/// { "filter": {...}, "sort": {...}, "search": {...}, "select": [...], "expand": [...], "limit": n, "skip": n }.
/// $top/$skip are named "limit"/"skip" to match Mongo driver conventions. $select/$expand become plain
/// string arrays of property names (Mongo's own $project pipeline stage is a different, more complex
/// concept than a simple field list, so a plain array keeps this envelope self-explanatory).
/// </summary>
public static class JsonQlQueryTranslator
{
    public static JsonObject Translate(QueryParameters query)
    {
        var document = new JsonObject();

        if (query.Filter is not null)
            document["filter"] = JsonQlFilterTranslator.TranslateCondition(query.Filter.Expression);

        if (query.OrderBy is not null)
            document["sort"] = JsonQlFilterTranslator.TranslateOrderBy(query.OrderBy);

        if (query.Search is not null)
            document["search"] = JsonQlFilterTranslator.TranslateSearch(query.Search);

        if (query.SelectExpand is not null)
        {
            var selectPaths = SelectedPropertyPaths(query.SelectExpand);
            if (selectPaths.Count > 0)
                document["select"] = new JsonArray(selectPaths.Select(p => (JsonNode)p).ToArray());

            var expandPaths = ExpandedNavigationPaths(query.SelectExpand);
            if (expandPaths.Count > 0)
                document["expand"] = new JsonArray(expandPaths.Select(p => (JsonNode)p).ToArray());
        }

        if (query.Top is not null)
            document["limit"] = query.Top.Value;

        if (query.Skip is not null)
            document["skip"] = query.Skip.Value;

        return document;
    }

    private static List<string> SelectedPropertyPaths(SelectExpandClause selectExpand) =>
        selectExpand.SelectedItems
            .OfType<PathSelectItem>()
            .Select(item => string.Join(".", item.SelectedPath.OfType<PropertySegment>().Select(s => s.Property.Name)))
            .ToList();

    private static List<string> ExpandedNavigationPaths(SelectExpandClause selectExpand) =>
        selectExpand.SelectedItems
            .OfType<ExpandedNavigationSelectItem>()
            .Select(item => string.Join(".", item.PathToNavigationProperty.OfType<NavigationPropertySegment>().Select(s => s.NavigationProperty.Name)))
            .ToList();
}
