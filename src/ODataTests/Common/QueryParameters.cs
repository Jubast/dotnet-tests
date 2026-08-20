using Microsoft.OData.UriParser;

namespace ODataTests.Common;

public class QueryParameters
{
    public FilterClause? Filter { get; init; }
    public OrderByClause? OrderBy { get; init; }
    public long? Top { get; init; }
    public long? Skip { get; init; }
    public SelectExpandClause? SelectExpand { get; init; }
    public SearchClause? Search { get; init; }
}
