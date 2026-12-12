using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Parsing;

namespace Raptor.Compilation.Ast;

public class GenericStructExpr : ITopLevelExpr
{
    private readonly string _name;
    private readonly StructFieldDescription[] _fields;
    private readonly AccessModifier _access;

    private readonly string[] _genericArgumentDefinitions;
    private readonly GenericConstraint[] _genericConstraints;

    private readonly FunctionExpr[] _operatorOverloads;

    private readonly BuildState _buildState;
    private readonly LexerState[] _lexerStates;

    private readonly OutputType _outputType;
    private readonly bool _fromLibrary;
    private readonly string _sourcePackage;

    private GenericLookup? _genericLookup;
    private StructExpr? _structExprForAnalysis;

    public GenericStructExpr(
        string name,
        StructFieldDescription[] fields,
        AccessModifier access,
        string[] genericArgumentDefinitions,
        GenericConstraint[] genericConstraints,
        FunctionExpr[] operatorOverloads,
        BuildState buildState,
        LexerState[] lexerStates,
        OutputType outputType,
        bool fromLibrary,
        string sourcePackage)
    {
        _name = name;
        _fields = fields;
        _access = access;
        _genericArgumentDefinitions = genericArgumentDefinitions;
        _genericConstraints = genericConstraints;
        _operatorOverloads = operatorOverloads;
        _buildState = buildState;
        _lexerStates = lexerStates;
        _outputType = outputType;
        _fromLibrary = fromLibrary;
        _sourcePackage = sourcePackage;
    }

    public void RegisterTypes(ModuleContext moduleContext, GenericLookup genericLookup)
    {
        moduleContext.RegisterGenericStruct(
            _name,
            _fields,
            _access,
            _genericArgumentDefinitions,
            _genericConstraints,
            _operatorOverloads,
            StructType.Struct,
            new Dictionary<string, EnumVariantDescription>(),
            _buildState,
            _lexerStates,
            _fromLibrary,
            _sourcePackage);
    }

    public void ProcessDefinitions(ModuleContext moduleContext, GenericLookup redundantGenericLookup)
    {
        _genericLookup = GenericHelper.CreateGenericAnalysisLookup(
            _name,
            _genericArgumentDefinitions,
            moduleContext,
            _buildState,
            _genericConstraints,
            _sourcePackage);

        GenericHelper.ValidateConstraints(_access, _genericConstraints, moduleContext, _buildState, _sourcePackage);

        GenericArgument[] genericArgs = _genericLookup
            .Select(x => new GenericArgument(x.Value))
            .ToArray();

        string mangledName = NameMangler.MangleGeneric(_name, genericArgs);

        _structExprForAnalysis = new StructExpr(
            mangledName,
            _fields,
            _access,
            _buildState,
            _operatorOverloads.Select(x => x.CloneForGeneric(mangledName, true, _access == AccessModifier.Export, _sourcePackage)).ToArray(),
            true,
            _sourcePackage,
            false);

        _structExprForAnalysis.RegisterTypes(moduleContext, _genericLookup);
        _structExprForAnalysis.ProcessDefinitions(moduleContext, _genericLookup);
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        if (_genericLookup == null)
        {
            throw new CompilerException("GenericLookup wasn't generated for generic struct analysis.");
        }

        if (_structExprForAnalysis == null)
        {
            throw new CompilerException("StructExpr wasn't generated for generic struct analysis.");
        }

        ICodeGen codegen = _structExprForAnalysis.Analyse(
            new AnalysisContext(
                context.ModuleContext,
                context.VarInfos,
                context.UnsafeFlag,
                _genericLookup,
                context.ReturnType,
                context.Loop,
                context.UnsafeExtern,
                context.Reflection,
                context.Platform),
            false);

        return new AnalysisSerialisationOnlyCodeGen(
            new NoCodeGen(context.Primitives.Void),
            codegen);
    }
}
