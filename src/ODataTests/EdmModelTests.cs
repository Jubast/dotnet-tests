using Microsoft.OData.Edm;
using Microsoft.OData.ModelBuilder;

namespace ODataTests;

public class EdmModelTests
{
    private class Product
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    [Fact]
    public void ODataModelBuilder_BuildsEdmModelWithEntitySet()
    {
        var builder = new ODataConventionModelBuilder();
        builder.EntitySet<Product>("Products");

        IEdmModel model = builder.GetEdmModel();

        var entityType = model.SchemaElements.OfType<IEdmEntityType>().Single(t => t.Name == "Product");
        Assert.Equal(2, entityType.Properties().Count());

        var entitySet = model.EntityContainer.FindEntitySet("Products");
        Assert.NotNull(entitySet);
    }
}
