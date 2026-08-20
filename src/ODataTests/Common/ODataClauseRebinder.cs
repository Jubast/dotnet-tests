using Microsoft.OData.Edm;
using Microsoft.OData.UriParser;

namespace ODataTests.Common;

/// <summary>
/// Rebinds the OData query-node trees produced by <see cref="FilterClause"/>, <see cref="OrderByClause"/>,
/// <see cref="SearchClause"/> and <see cref="SelectExpandClause"/> from one Edm model to another (e.g. an API
/// DTO model to an EF entity model).
///
/// This walks the tree and rebuilds each node with the *same shape*, resolving only the leaf property/navigation
/// references against the target model via <see cref="EdmSchemaMap"/>. Everything else (operator kinds, function
/// names, constant values) is copied through unchanged. Because OData functions (contains, startswith, toupper,
/// year, round, ...) all share the single <see cref="SingleValueFunctionCallNode"/> shape, this already covers
/// every function without per-function code — only its arguments need rebinding, not the function itself.
///
/// A node kind that isn't overridden here (e.g. any/all lambdas, open-type properties, casts) is intentionally
/// unsupported: the base <see cref="QueryNodeVisitor{QueryNode}"/> throws for it, surfacing the gap immediately
/// rather than silently mistranslating a query. Extending coverage is a single, isolated Visit override.
/// </summary>
public sealed class ODataClauseRebinder : QueryNodeVisitor<QueryNode>
{
    private readonly IEdmModel _targetModel;
    private readonly EdmSchemaMap _schemaMap;
    private readonly Dictionary<RangeVariable, RangeVariable> _rangeVariables = new();

    public ODataClauseRebinder(IEdmModel targetModel, EdmSchemaMap schemaMap)
    {
        _targetModel = targetModel;
        _schemaMap = schemaMap;
    }

    public FilterClause Rebind(FilterClause source)
    {
        var targetRangeVariable = RebindRangeVariable(source.RangeVariable);
        var expression = (SingleValueNode)source.Expression.Accept(this);
        return new FilterClause(expression, targetRangeVariable);
    }

    public OrderByClause Rebind(OrderByClause source)
    {
        var targetRangeVariable = RebindRangeVariable(source.RangeVariable);
        var expression = (SingleValueNode)source.Expression.Accept(this);
        var thenBy = source.ThenBy is null ? null : Rebind(source.ThenBy);
        return new OrderByClause(thenBy, expression, source.Direction, targetRangeVariable);
    }

    public SearchClause Rebind(SearchClause source)
    {
        var expression = (SingleValueNode)source.Expression.Accept(this);
        return new SearchClause(expression);
    }

    public SelectExpandClause Rebind(SelectExpandClause source)
    {
        var items = source.SelectedItems.Select(RebindSelectItem).ToList();
        return new SelectExpandClause(items, source.AllSelected);
    }

    private SelectItem RebindSelectItem(SelectItem item) => item switch
    {
        PathSelectItem pathSelectItem =>
            new PathSelectItem(new ODataSelectPath(pathSelectItem.SelectedPath.Select(RebindPathSegment))),
        ExpandedNavigationSelectItem expandItem => RebindExpandItem(expandItem),
        _ => throw new NotSupportedException(
            $"Select item '{item.GetType().Name}' is not supported by {nameof(ODataClauseRebinder)}."),
    };

    private ExpandedNavigationSelectItem RebindExpandItem(ExpandedNavigationSelectItem source)
    {
        var segments = source.PathToNavigationProperty.Select(RebindPathSegment).ToArray();
        var navigationSegment = (NavigationPropertySegment)segments[^1];
        var nestedSelectAndExpand = source.SelectAndExpand is null ? null : Rebind(source.SelectAndExpand);

        return new ExpandedNavigationSelectItem(
            new ODataExpandPath(segments), navigationSegment.NavigationSource, nestedSelectAndExpand);
    }

    private ODataPathSegment RebindPathSegment(ODataPathSegment segment) => segment switch
    {
        PropertySegment propertySegment => new PropertySegment(ResolveStructuralProperty(propertySegment.Property)),
        NavigationPropertySegment navigationSegment => new NavigationPropertySegment(
            ResolveNavigationProperty(navigationSegment.NavigationProperty),
            ResolveNavigationSource(navigationSegment.NavigationSource)),
        _ => throw new NotSupportedException(
            $"Path segment '{segment.GetType().Name}' is not supported by {nameof(ODataClauseRebinder)}."),
    };

    public override QueryNode Visit(BinaryOperatorNode nodeIn) =>
        new BinaryOperatorNode(
            nodeIn.OperatorKind, (SingleValueNode)nodeIn.Left.Accept(this), (SingleValueNode)nodeIn.Right.Accept(this));

    public override QueryNode Visit(UnaryOperatorNode nodeIn) =>
        new UnaryOperatorNode(nodeIn.OperatorKind, (SingleValueNode)nodeIn.Operand.Accept(this));

    public override QueryNode Visit(ConvertNode nodeIn) =>
        new ConvertNode((SingleValueNode)nodeIn.Source.Accept(this), nodeIn.TypeReference);

    public override QueryNode Visit(SingleValuePropertyAccessNode nodeIn) =>
        new SingleValuePropertyAccessNode(
            (SingleValueNode)nodeIn.Source.Accept(this), ResolveStructuralProperty(nodeIn.Property));

    public override QueryNode Visit(CollectionPropertyAccessNode nodeIn) =>
        new CollectionPropertyAccessNode(
            (SingleValueNode)nodeIn.Source.Accept(this), ResolveStructuralProperty(nodeIn.Property));

    public override QueryNode Visit(SingleNavigationNode nodeIn) =>
        new SingleNavigationNode(
            (SingleResourceNode)nodeIn.Source.Accept(this),
            ResolveNavigationProperty(nodeIn.NavigationProperty),
            RebindBindingPath(nodeIn.NavigationProperty));

    public override QueryNode Visit(CollectionNavigationNode nodeIn) =>
        new CollectionNavigationNode(
            (SingleResourceNode)nodeIn.Source.Accept(this),
            ResolveNavigationProperty(nodeIn.NavigationProperty),
            RebindBindingPath(nodeIn.NavigationProperty));

    public override QueryNode Visit(SingleValueFunctionCallNode nodeIn) =>
        new SingleValueFunctionCallNode(nodeIn.Name, nodeIn.Parameters.Select(p => p.Accept(this)), nodeIn.TypeReference);

    public override QueryNode Visit(InNode nodeIn) =>
        new InNode((SingleValueNode)nodeIn.Left.Accept(this), (CollectionNode)nodeIn.Right.Accept(this));

    public override QueryNode Visit(ConstantNode nodeIn) => nodeIn;

    public override QueryNode Visit(CollectionConstantNode nodeIn) => nodeIn;

    public override QueryNode Visit(SearchTermNode nodeIn) => nodeIn;

    public override QueryNode Visit(ResourceRangeVariableReferenceNode nodeIn)
    {
        var targetRangeVariable = (ResourceRangeVariable)RebindRangeVariable(nodeIn.RangeVariable);
        return new ResourceRangeVariableReferenceNode(targetRangeVariable.Name, targetRangeVariable);
    }

    private RangeVariable RebindRangeVariable(RangeVariable source)
    {
        if (_rangeVariables.TryGetValue(source, out var cached))
            return cached;

        if (source is not ResourceRangeVariable resourceRangeVariable)
            throw new NotSupportedException(
                $"Range variable '{source.GetType().Name}' is not supported by {nameof(ODataClauseRebinder)}.");

        var targetType = (IEdmEntityType)ResolveStructuredType(resourceRangeVariable.StructuredTypeReference.StructuredDefinition());
        var targetTypeReference = new EdmEntityTypeReference(targetType, resourceRangeVariable.StructuredTypeReference.IsNullable);
        var targetNavigationSource = resourceRangeVariable.NavigationSource is null
            ? null
            : ResolveNavigationSource(resourceRangeVariable.NavigationSource);

        var rebound = new ResourceRangeVariable(resourceRangeVariable.Name, targetTypeReference, targetNavigationSource);
        _rangeVariables[source] = rebound;
        return rebound;
    }

    private IEdmPathExpression RebindBindingPath(IEdmNavigationProperty sourceNavigationProperty) =>
        new EdmPathExpression(_schemaMap.ResolvePropertyName(sourceNavigationProperty.Name));

    private IEdmNavigationSource ResolveNavigationSource(IEdmNavigationSource source)
    {
        var targetName = _schemaMap.ResolveEntitySetName(source.Name);
        return _targetModel.EntityContainer.FindEntitySet(targetName)
            ?? throw new InvalidOperationException(
                $"Target model has no entity set named '{targetName}' (mapped from '{source.Name}').");
    }

    private IEdmStructuralProperty ResolveStructuralProperty(IEdmProperty sourceProperty)
    {
        var targetType = ResolveStructuredType(sourceProperty.DeclaringType);
        var targetName = _schemaMap.ResolvePropertyName(sourceProperty.Name);
        return targetType.FindProperty(targetName) as IEdmStructuralProperty
            ?? throw new InvalidOperationException(
                $"Target type '{TypeName(targetType)}' has no structural property named '{targetName}' (mapped from '{sourceProperty.Name}').");
    }

    private IEdmNavigationProperty ResolveNavigationProperty(IEdmNavigationProperty sourceProperty)
    {
        var targetType = ResolveStructuredType(sourceProperty.DeclaringType);
        var targetName = _schemaMap.ResolvePropertyName(sourceProperty.Name);
        return targetType.FindProperty(targetName) as IEdmNavigationProperty
            ?? throw new InvalidOperationException(
                $"Target type '{TypeName(targetType)}' has no navigation property named '{targetName}' (mapped from '{sourceProperty.Name}').");
    }

    private IEdmStructuredType ResolveStructuredType(IEdmStructuredType sourceType)
    {
        var sourceName = TypeName(sourceType);
        var targetName = _schemaMap.ResolveTypeName(sourceName);

        return _targetModel.SchemaElements
            .OfType<IEdmStructuredType>()
            .FirstOrDefault(t => TypeName(t) == targetName)
            ?? throw new InvalidOperationException(
                $"Target model has no structured type named '{targetName}' (mapped from '{sourceName}').");
    }

    private static string TypeName(IEdmStructuredType type) => ((IEdmSchemaElement)type).Name;
}
