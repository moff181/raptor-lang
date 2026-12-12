using Raptor.Compilation.Ast;
using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen.Abstractions;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Meta;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.CodeGen;

public class EnumInitCodeGen : ICodeGen
{
    private readonly TypeRef _type;
    private readonly string _variantName;
    private readonly FieldInit[] _fieldInits;

    private readonly string _variableName;
    private readonly BuildState _buildState;

    public EnumInitCodeGen(TypeRef type, string variantName, FieldInit[] fieldInits, string variableName, BuildState buildState)
    {
        _type = type;
        _variantName = variantName;
        _fieldInits = fieldInits;
        _variableName = variableName;
        _buildState = buildState;
    }

    public ValueRef CodeGen(CodeGenContext context)
    {
        context.Builder.EmitLocation(_buildState.Location, context.DebugScope);

        context.Scope.AddVariable(_variableName, _buildState);

        Variable var = context.Scope[_variableName];
        if (var.Ptr != null)
        {
            return var.Ptr.Load(context.Builder);
        }

        Struct @struct = context.ModuleContext.GetStruct(_type)
            ?? throw new CompilerException("Enum initialiser for invalid.");

        EnumVariant variant = @struct.EnumItems[_variantName];

        ValueRef alloca = @struct.Type.Alloca(context.Builder, _variableName);

        ValueRef idGep = alloca.StructGep(context.Builder, 0, context.Primitives.I32);
        idGep.Store(context.Builder, ValueRef.ConstI32(variant.Value, context.LlvmInfo));

        if (_fieldInits.Length > 0)
        {
            string variantMangledName = Struct.GetVariantTypeName(@struct.Name, _variantName);
            Struct variantStruct =
                context.ModuleContext.GetStruct(variantMangledName, null, _buildState, context.GenericLookup.SourcePackage)
                ?? throw new CompilerException($"Could not find enum variant '{_variableName}' for enum {@struct.Name}.");

            ValueRef dataGep = alloca.StructGep(context.Builder, 1, variantStruct.Type);
            for (uint i = 0; i < _fieldInits.Length; i++)
            {
                FieldInit fieldInit = _fieldInits[i];
                ValueRef fieldVal = fieldInit.Value.CodeGen(context);

                TypeRef fieldType = fieldVal.Type;

                ValueRef fieldGep = dataGep.StructGep(context.Builder, i, fieldType);
                fieldGep.Store(context.Builder, fieldVal);
            }
        }

        context.Scope[_variableName].Ptr = alloca;

        return alloca.Load(context.Builder);
    }

    public ValueRef? GetAddress(CodeGenContext context)
    {
        if (!context.Scope.ContainsVariable(_variableName) || context.Scope[_variableName].Ptr == null)
        {
            CodeGen(context);
        }

        return context.Scope[_variableName].Ptr;
    }

    public TypeRef Type(AnalysisContext context)
    {
        return _type;
    }

    public VariableInfo? GetVarInfo(AnalysisContext context)
    {
        return context.VarInfos.Get(_variableName);
    }

    public CompTimeValue? AsCompTimeValue(AnalysisContext analysisContext)
    {
        if(_type.IsPointer())
        {
            return null;
        }

        Struct @struct = analysisContext.ModuleContext.GetStruct(_type)
            ?? throw new CompilerException("Enum initialiser for invalid.");

        if(@struct.EnumItems.Any(x => x.Value.Fields.Any()))
        {
            return null;
        }

        EnumVariant variant = @struct.EnumItems[_variantName];
        var fields = new Dictionary<string, CompTimeValue>();
        fields.Add(EnumExpr.InbuiltEnumValueFieldName, new CompTimeValue(variant.Value, analysisContext.Primitives.I32));

        return new CompTimeValue(fields, _type);
    }

    public bool Returns(Primitives primitives) => false;

    public bool Branches(Primitives primitives) => false;

    public bool IsAddressable() => true;

    public unsafe TypedExpression* AsTypedExpression(AnalysisContext context, MetaAllocator allocator, LlvmInfo llvmInfo)
    {
        TypedFieldInit* fieldInits = allocator.Alloc<TypedFieldInit>(_fieldInits.Length);
        for (int i = 0; i < _fieldInits.Length; i++)
        {
            FieldInit field = _fieldInits[i];
            fieldInits[i] = new TypedFieldInit
            {
                Name = new RaptorString(field.Name),
                Value = field.Value.AsTypedExpression(context, allocator, llvmInfo),
            };
        }

        var expr = new TypedEnumInitExpr
        {
            Type = context.Reflection.GetAnalysisType(_type, context.ModuleContext, allocator, llvmInfo),
            VariantName = new RaptorString(_variantName),
            FieldInits = new RaptorSlice<TypedFieldInit> { Ptr = fieldInits, Length = _fieldInits.Length },
        };

        return TypedExpression.Create(
            context,
            allocator,
            llvmInfo,
            Type(context),
            _buildState,
            expr,
            TypedExpr.TypedExprKind.EnumInit);
    }
}
