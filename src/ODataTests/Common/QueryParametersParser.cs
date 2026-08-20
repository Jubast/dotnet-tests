using Microsoft.OData.Edm;
using Microsoft.OData.UriParser;

namespace ODataTests.Common;

public static class QueryParametersParser
{
    public static QueryParameters Parse(IEdmModel model, Uri serviceRoot, Uri requestUri)
    {
        var parser = new ODataUriParser(model, serviceRoot, requestUri);

        return new QueryParameters
        {
            Filter = parser.ParseFilter(),
            OrderBy = parser.ParseOrderBy(),
            Top = parser.ParseTop(),
            Skip = parser.ParseSkip(),
            SelectExpand = parser.ParseSelectAndExpand(),
            Search = parser.ParseSearch(),
        };
    }

    public static QueryParameters Parse(IEdmModel model, Uri serviceRoot, string relativeRequestUri)
    {
        return Parse(model, serviceRoot, new Uri(serviceRoot, relativeRequestUri));
    }
}
