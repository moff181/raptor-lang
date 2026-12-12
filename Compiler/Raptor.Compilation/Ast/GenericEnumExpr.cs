using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Parsing;

namespace Raptor.Compilation.Ast;

public class GenericEnumExpr : ITopLevelExpr
{
    private readonly string _name;
    private readonly Dictionary<string, EnumVariantDescription> _items;
    private readonly AccessModifier _access;

    private readonly string[] _genericArgumentDefinitions;
    private readonly GenericConstraint[] _genericConstraints;

    private readonly BuildState _buildState;
    private readonly LexerState[] _lexerStates;
    
    private readonly OutputType _outputType;
    private readonly bool _fromLibrary;
    private readonly string _sourcePackage;

    private GenericLookup? _genericLookup;
    private EnumExpr? _enumExprForAnalysis;

    public GenericEnumExpr(
        string name,
        Dictionary<string, EnumVariantDescription> items,
        AccessModifier access,
        string[] genericArgumentDefinitions,
        GenericConstraint[] genericConstraints,
        BuildState buildState,
        LexerState[] lexerStates,
        OutputType outputType,
        bool fromLibrary,
        string sourcePackage)
    {
        _name = name;
        _items = items;
        _access = access;

        _genericArgumentDefinitions = genericArgumentDefinitions;
        _genericConstraints = genericConstraints;

        _buildState = buildState;
        _lexerStates = lexerStates;

        _genericLookup = null;
        _enumExprForAnalysis = null;

        _outputType = outputType;
        _fromLibrary = fromLibrary;
        _sourcePackage = sourcePackage;
    }

    public void RegisterTypes(ModuleContext moduleContext, GenericLookup genericLookup)
    {
        moduleContext.RegisterGenericStruct(
            _name,
            new StructFieldDescription[0],
            _access,
            _genericArgumentDefinitions,
            _genericConstraints,
            new FunctionExpr[0],
            StructType.Enum,
            _items,
            _buildState,
            _lexerStates,
            _fromLibrary,
            _sourcePackage);
    }

    public void ProcessDefinitions(ModuleContext moduleContext, GenericLookup genericLookup)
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

        _enumExprForAnalysis = new EnumExpr(
            mangledName,
            _items,
            _access,
            _buildState,
            true,
            _sourcePackage,
            false);

        _enumExprForAnalysis.RegisterTypes(moduleContext, _genericLookup);
        _enumExprForAnalysis.ProcessDefinitions(moduleContext, _genericLookup);
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        if (_genericLookup == null)
        {
            throw new CompilerException("GenericLookup wasn't generated for generic enum analysis.");
        }

        if(_enumExprForAnalysis == null)
        {
            throw new CompilerException("EnumExpr wasn't generated for generic enum analysis.");
        }

        ICodeGen codegen = _enumExprForAnalysis.Analyse(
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
