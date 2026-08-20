using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace ODataTests.Common;

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
}

public static class ODataTestModel
{
    public static readonly Uri ServiceRoot = new("http://localhost/odata/");

    public static IEdmModel Build()
    {
        var builder = new ODataConventionModelBuilder();
        builder.EntitySet<Product>("Products");
        builder.EntitySet<Category>("Categories");
        return builder.GetEdmModel();
    }
}
