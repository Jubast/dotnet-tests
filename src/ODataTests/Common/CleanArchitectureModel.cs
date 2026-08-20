using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace ODataTests.Common;

public class CategoryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ProductDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int CategoryId { get; set; }
    public CategoryDto? Category { get; set; }
}

public class CategoryEntity
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
}

public class ProductEntity
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int CategoryId { get; set; }
    public CategoryEntity? Category { get; set; }
}

/// <summary>
/// Represents an API layer (ProductDto/CategoryDto) and a persistence layer (ProductEntity/CategoryEntity)
/// that describe the same domain concept but diverge slightly, as they typically do in a clean-architecture
/// codebase: "Name" on the API layer is "Title" in the EF model.
/// </summary>
public static class CleanArchitectureModel
{
    public static readonly Uri ServiceRoot = new("http://localhost/odata/");

    public static IEdmModel BuildApiModel()
    {
        var builder = new ODataConventionModelBuilder();
        builder.EntitySet<ProductDto>("Products");
        builder.EntitySet<CategoryDto>("Categories");
        return builder.GetEdmModel();
    }

    public static IEdmModel BuildPersistenceModel()
    {
        var builder = new ODataConventionModelBuilder();
        builder.EntitySet<ProductEntity>("Products");
        builder.EntitySet<CategoryEntity>("Categories");
        return builder.GetEdmModel();
    }

    public static EdmSchemaMap ApiToPersistenceSchemaMap { get; } = new(
        typeNames: new Dictionary<string, string>
        {
            ["ProductDto"] = "ProductEntity",
            ["CategoryDto"] = "CategoryEntity",
        },
        propertyNames: new Dictionary<string, string>
        {
            ["Name"] = "Title",
        });
}
