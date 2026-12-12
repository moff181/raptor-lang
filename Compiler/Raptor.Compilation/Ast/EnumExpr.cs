using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Parsing;

namespace Raptor.Compilation.Ast;

public class EnumExpr : ITopLevelExpr
{
    public const string InbuiltEnumValueFieldName = "!!inbuilt_enum_value";

    private readonly string _name;
    private readonly Dictionary<string, EnumVariantDescription> _items;
    private readonly AccessModifier _access;

    private readonly BuildState _buildState;
    private readonly bool _forGenericAnalysis;
    private readonly string _sourcePackage;

    private readonly bool _mayNeedFinishing;

    private TypeRef? _typeRef;
    private Struct? _struct;

    public EnumExpr(
        string name,
        Dictionary<string, EnumVariantDescription> items,
        AccessModifier access,
        BuildState buildState,
        bool forGenericAnalysis,
        string sourcePackage,
        bool mayNeedFinishing)
    {
        _name = name;
        _items = items;
        _access = access;
        _buildState = buildState;
        _forGenericAnalysis = forGenericAnalysis;
        _sourcePackage = sourcePackage;
        _mayNeedFinishing = mayNeedFinishing;
    }

    public void RegisterTypes(ModuleContext moduleContext, GenericLookup genericLookup)
    {
        _typeRef = TypeRef.Struct(_name, moduleContext.ModuleName());
        _struct = moduleContext.RegisterStruct(
            _name,
            _typeRef,
            _access,
            _buildState,
            StructType.Enum,
            _forGenericAnalysis,
            true,
            false,
            _sourcePackage,
            _mayNeedFinishing ? new PartiallyGeneratedGenericType(this, moduleContext, genericLookup, _buildState) : null);
    }

    public void ProcessDefinitions(ModuleContext moduleContext, GenericLookup genericLookup)
    {
        if (_typeRef == null)
        {
            throw new CompilerException("Struct type not set on enum after types pass.");
        }

        var fields = new List<StructField>
        {
            new StructField(InbuiltEnumValueFieldName, moduleContext.I32, AccessModifier.Public, (IExpr?)null),
        };

        Dictionary<string, EnumVariant> items = _items.ToDictionary(
            x => x.Key,
            x => x.Value.ToEnumVariant(moduleContext, genericLookup));

        GenerateEnumVariantTypes(
            moduleContext,
            _items,
            _name,
            _buildState,
            _access,
            genericLookup);

        var fieldsArr = fields.ToArray();
        _typeRef.AddStructFields(fieldsArr);
        moduleContext.AddStructFields(_name, fieldsArr);
        moduleContext.AddEnumItems(_name, items);
    }

    private void GenerateEnumVariantTypes(
        ModuleContext moduleContext,
        Dictionary<string, EnumVariantDescription> items,
        string enumName,
        BuildState buildState,
        AccessModifier accessModifier,
        GenericLookup genericLookup)
    {
        foreach (KeyValuePair<string, EnumVariantDescription> variant in items)
        {
            if (variant.Value.Fields.Length == 0)
            {
                continue;
            }

            GenerateStructForVariant(
                enumName,
                variant.Key,
                variant.Value.Fields,
                moduleContext,
                buildState,
                accessModifier,
                genericLookup);
        }
    }

    private TypeRef GenerateStructForVariant(
        string enumName,
        string baseVariantName,
        StructFieldDescription[] fieldDescriptions,
        ModuleContext moduleContext,
        BuildState buildState,
        AccessModifier accessModifier,
        GenericLookup genericLookup)
    {
        if(_typeRef == null)
        {
            throw new CompilerException("TypeRef not set when generating enum variants.");
        }

        StructField[] fields = fieldDescriptions.Select(x => x.ToStructField(moduleContext, genericLookup)).ToArray();

        string variantName = Struct.GetVariantTypeName(enumName, baseVariantName);

        TypeRef structType = TypeRef.Struct(variantName, moduleContext.ModuleName());
        structType.AddStructFields(fields);

        Struct c = moduleContext.RegisterStruct(
            variantName,
            structType,
            accessModifier,
            buildState,
            StructType.Struct,
            _forGenericAnalysis,
            true,
            false,
            _sourcePackage,
            null);
        moduleContext.AddStructFields(variantName, fields);

        return structType;
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        if (_struct == null)
        {
            throw new CompilerException("Struct was not set during EnumExpr analysis");
        }

        foreach (KeyValuePair<string, EnumVariant> pair in _struct.EnumItems)
        {
            string baseVariantName = pair.Key;
            EnumVariant variant = pair.Value;
            foreach (StructField field in variant.Fields)
            {
                DataTypeHelper.ValidateStoredData(
                    _name,
                    _struct.Type,
                    _access == AccessModifier.Export,
                    $"{baseVariantName}.{field.Name}",
                    field.Type,
                    _access,
                    _buildState,
                    context.ModuleContext,
                    StructType.Enum);
            }
        }

        return new EnumCodeGen(_struct.Type, _buildState);
    }
}
