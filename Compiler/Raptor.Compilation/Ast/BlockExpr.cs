using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.Parsing;

namespace Raptor.Compilation.Ast;

public class BlockExpr : IExpr
{
    private readonly IExpr[] _ast;
    private readonly bool _newScope;
    private readonly BuildState _buildState;

    public BlockExpr(IExpr[] ast, bool newScope, BuildState buildState)
    {
        _ast = ast;
        _newScope = newScope;
        _buildState = buildState;
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        var newVarInfos = _newScope ? context.VarInfos.CloneForNewScope(false) : context.VarInfos;

        ICodeGen[] codeGens = BlockUtility.AnalyseBlock(
            _ast,
            new AnalysisContext(
                context.ModuleContext,
                newVarInfos,
                context.UnsafeFlag,
                context.GenericLookup,
                context.ReturnType,
                context.Loop,
                context.UnsafeExtern,
                context.Reflection,
                context.Platform),
            _buildState);

        return new BlockCodeGen(codeGens, _buildState, _newScope);
    }
}
