using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Parsing;

namespace Raptor.Compilation.Ast;

internal class GenericFunctionExpr : ITopLevelExpr
{
    private readonly string _name;
    private readonly TypeDescription _returnType;
    private readonly FunctionArgumentDescription[] _args;
    private readonly OptionalFunctionArgumentDescription[] _optionalArgs;

    private readonly AccessModifier _access;
    private readonly bool _unsafe;

    private readonly string[] _genericArgDefinitions;
    private readonly GenericConstraint[] _genericConstraints;

    private readonly IExpr[] _body;

    private readonly BuildState _buildState;
    private readonly LexerState[] _lexerStates;
    private readonly ExternSource _externSource;
    private readonly string _sourcePackage;

    private GenericLookup? _genericLookup;
    private FunctionExpr? _funcExprForAnalysis;

    public GenericFunctionExpr(
        string name,
        TypeDescription returnType,
        FunctionArgumentDescription[] args,
        OptionalFunctionArgumentDescription[] optionalArgs,
        AccessModifier access,
        bool @unsafe,
        string[] genericArgDefinitions,
        GenericConstraint[] genericConstraints,
        IExpr[] body,
        BuildState buildState,
        LexerState[] lexerStates,
        ExternSource externSource,
        string sourcePackage)
    {
        _name = name;
        _returnType = returnType;
        _args = args;
        _optionalArgs = optionalArgs;
        _access = access;
        _unsafe = @unsafe;
        _genericArgDefinitions = genericArgDefinitions;
        _genericConstraints = genericConstraints;
        _body = body;
        _buildState = buildState;
        _lexerStates = lexerStates;
        _externSource = externSource;
        _sourcePackage = sourcePackage;
    }

    public void ProcessDefinitions(ModuleContext moduleContext, GenericLookup genericLookup)
    {
        moduleContext.RegisterGenericFunction(
            _name,
            _returnType,
            _args,
            _optionalArgs,
            _access,
            _unsafe,
            _genericArgDefinitions,
            _genericConstraints,
            _body,
            _buildState,
            _lexerStates,
            _externSource,
            _sourcePackage);

        if (_externSource != ExternSource.None)
        {
            return;
        }

        _genericLookup = GenericHelper.CreateGenericAnalysisLookup(
            _name,
            _genericArgDefinitions,
            moduleContext,
            _buildState,
            _genericConstraints,
            _sourcePackage);

        GenericHelper.ValidateConstraints(_access, _genericConstraints, moduleContext, _buildState, _sourcePackage);

        GenericArgument[] genericArgs = _genericLookup
            .Select(x => new GenericArgument(x.Value))
            .ToArray();

        string mangledName = NameMangler.MangleGeneric(_name, genericArgs);

        _funcExprForAnalysis = new FunctionExpr(
            mangledName,
            _returnType,
            _args,
            _optionalArgs,
            _access,
            _unsafe,
            null,
            _body,
            _buildState,
            true,
            _sourcePackage);

        _funcExprForAnalysis.ProcessDefinitions(moduleContext, _genericLookup);
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        if (_genericLookup == null)
        {
            throw new CompilerException("GenericLookup wasn't generated for generic function analysis.");
        }

        if(_funcExprForAnalysis == null)
        {
            throw new CompilerException("FunctionExpr wasn't generated for generic function analysis.");
        }

        ICodeGen codegen = _funcExprForAnalysis.Analyse(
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

    public void RegisterTypes(ModuleContext moduleContext, GenericLookup genericLookup)
    { }
}
