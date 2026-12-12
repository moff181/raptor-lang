using Raptor.Compilation.Ast;
using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.Modules;

public class PartiallyGeneratedGenericFunction
{
    private readonly FunctionExpr _expr;
    private readonly ModuleContext _moduleContext;
    private readonly GenericLookup _genericLookup;
    private readonly GenericConstraint[] _constraints;
    private readonly ModuleContext _originalModuleContext;
    private readonly BuildState _buildState;
    private readonly string _functionName;

    private ICodeGen? _codeGen;

    public PartiallyGeneratedGenericFunction(
        FunctionExpr expr,
        ModuleContext moduleContext,
        GenericLookup genericLookup,
        GenericConstraint[] constraints,
        ModuleContext originalModuleContext,
        BuildState buildState,
        string functionName)
    {
        _expr = expr;
        _moduleContext = moduleContext;
        _genericLookup = genericLookup;
        _constraints = constraints;
        _originalModuleContext = originalModuleContext;
        _buildState = buildState;
        _functionName = functionName;
    }

    public void Analyse(
        VariableInfos varInfos,
        UnsafeFlag unsafeFlag,
        bool unsafeExtern,
        ReflectionRepo reflectionRepo,
        TargetPlatform platform)
    {
        // Prevent logging it twice when chaining
        if(_moduleContext.ConstraintProvider.ConstraintsFailed)
        {
            return;
        }

        _moduleContext.ConstraintProvider.Validate();
        _codeGen = _expr.Analyse(
            new AnalysisContext(
                _moduleContext,
                varInfos,
                unsafeFlag,
                _genericLookup,
                null,
                null,
                unsafeExtern,
                reflectionRepo,
                platform),
            false);
    }

    public void CodeGen(
        IrBuilder builder,
        LlvmInfo llvmInfo,
        Scope scope,
        StringRepo stringRepo,
        ReflectionRepo reflectionRepo)
    {
        _codeGen?.CodeGen(new CodeGenContext(
            builder,
            _moduleContext,
            llvmInfo,
            scope,
            _genericLookup,
            _functionName,
            null,
            stringRepo,
            reflectionRepo));
    }
}
