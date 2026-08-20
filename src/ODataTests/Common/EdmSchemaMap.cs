namespace ODataTests.Common;

/// <summary>
/// Declares the (usually small) set of names that diverge between a source Edm model and a target Edm model
/// describing the same domain concept — e.g. an API DTO model and an EF entity model. Anything not registered
/// falls back to an identity mapping, since most fields keep the same name across layers; only the exceptions
/// need to be declared here.
/// </summary>
public sealed class EdmSchemaMap
{
    private readonly IReadOnlyDictionary<string, string> _typeNames;
    private readonly IReadOnlyDictionary<string, string> _propertyNames;
    private readonly IReadOnlyDictionary<string, string> _entitySetNames;

    public EdmSchemaMap(
        IReadOnlyDictionary<string, string>? typeNames = null,
        IReadOnlyDictionary<string, string>? propertyNames = null,
        IReadOnlyDictionary<string, string>? entitySetNames = null)
    {
        _typeNames = typeNames ?? new Dictionary<string, string>();
        _propertyNames = propertyNames ?? new Dictionary<string, string>();
        _entitySetNames = entitySetNames ?? new Dictionary<string, string>();
    }

    public string ResolveTypeName(string sourceTypeName) =>
        _typeNames.TryGetValue(sourceTypeName, out var target) ? target : sourceTypeName;

    public string ResolvePropertyName(string sourcePropertyName) =>
        _propertyNames.TryGetValue(sourcePropertyName, out var target) ? target : sourcePropertyName;

    public string ResolveEntitySetName(string sourceEntitySetName) =>
        _entitySetNames.TryGetValue(sourceEntitySetName, out var target) ? target : sourceEntitySetName;
}
