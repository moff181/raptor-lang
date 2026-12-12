using Raptor.Compilation.Ast;
using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.Modules;

public class PartiallyGeneratedGenericType
{
    private readonly ITopLevelExpr _expr;
    private readonly ModuleContext _moduleContext;
    private readonly GenericLookup _genericLookup;
    private readonly BuildState _buildState;

    private ICodeGen? _codeGen;

    public PartiallyGeneratedGenericType(
        ITopLevelExpr expr,
        ModuleContext moduleContext,
        GenericLookup genericLookup,
        BuildState buildState)
    {
        _expr = expr;
        _moduleContext = moduleContext;
        _genericLookup = genericLookup;
        _buildState = buildState;
    }

    public void FinishGeneration()
    {
        int originalErrorCount = _buildState.BuildLogs.ErrorCount();

        _expr.ProcessDefinitions(_moduleContext, _genericLookup);
        if (_buildState.BuildLogs.ErrorCount() != originalErrorCount)
        {
            return;
        }

        _moduleContext.ModuleRegistry.RegisterPartiallyGeneratedGenericStruct(this);
    }

    public void Analyse(
        VariableInfos varInfos,
        UnsafeFlag unsafeFlag,
        bool unsafeExtern,
        ReflectionRepo reflectionRepo,
        TargetPlatform platform)
    {
        // Prevent logging it twice when chaining
        if (_moduleContext.ConstraintProvider.ConstraintsFailed)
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
            null,
            null,
            stringRepo,
            reflectionRepo));
    }
}
