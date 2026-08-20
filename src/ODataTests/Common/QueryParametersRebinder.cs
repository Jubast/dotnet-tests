using Microsoft.OData.Edm;

namespace ODataTests.Common;

/// <summary>
/// Rebinds a whole <see cref="QueryParameters"/> instance from a source Edm model to a target Edm model.
/// $top and $skip are plain scalars and pass through unchanged; $filter, $orderby, $select/$expand and $search
/// are rebuilt against the target model via <see cref="ODataClauseRebinder"/>.
/// </summary>
public static class QueryParametersRebinder
{
    public static QueryParameters Rebind(QueryParameters source, IEdmModel targetModel, EdmSchemaMap schemaMap)
    {
        var rebinder = new ODataClauseRebinder(targetModel, schemaMap);

        return new QueryParameters
        {
            Filter = source.Filter is null ? null : rebinder.Rebind(source.Filter),
            OrderBy = source.OrderBy is null ? null : rebinder.Rebind(source.OrderBy),
            Top = source.Top,
            Skip = source.Skip,
            SelectExpand = source.SelectExpand is null ? null : rebinder.Rebind(source.SelectExpand),
            Search = source.Search is null ? null : rebinder.Rebind(source.Search),
        };
    }
}
