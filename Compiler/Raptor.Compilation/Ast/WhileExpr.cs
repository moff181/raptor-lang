using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Parsing;
using Raptor.Compilation.Utility;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.Ast;

public class WhileExpr : IExpr, ILoop
{
    private readonly IExpr _cond;
    private readonly IExpr[] _body;

    private readonly BuildState _buildState;

    public WhileExpr(IExpr cond, IExpr[] body, BuildState buildState)
    {
        _cond = cond;
        _body = body;
        _buildState = buildState;
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        Dictionary<string, OldVarInfo> initStates =
            context.VarInfos.ToDictionary(
                x => x.Key,
                x => new OldVarInfo(x.Value.Initialised));

        VariableInfos condVarInfos = context.VarInfos.CloneForNewScope(false);
        ICodeGen cond = _cond.Analyse(context.WithVarInfos(condVarInfos), false);

        VariableInfos bodyVarInfos = condVarInfos.CloneForNewScope(true);
        ICodeGen[] body = BlockUtility.AnalyseBlock(
            _body,
            new AnalysisContext(
                context.ModuleContext,
                bodyVarInfos,
                context.UnsafeFlag,
                context.GenericLookup,
                context.ReturnType,
                this,
                context.UnsafeExtern,
                context.Reflection,
                context.Platform),
            _buildState);

        var maybes = new HashSet<string>();
        foreach (KeyValuePair<string, VariableInfo> pair in bodyVarInfos.Where(x => initStates.ContainsKey(x.Key)))
        {
            string variableName = pair.Key;
            VariableInfo varInfo = pair.Value;

            if (varInfo.Initialised == Possible.Yes && initStates[variableName].Initialised == Possible.No)
            {
                varInfo.Initialised = Possible.Maybe;
                maybes.Add(variableName);
            }
        }

        TypeRef type = cond.Type(context);
        if (type != context.Primitives.Bool)
        {
            _buildState.Add(
                LogRepo.InvalidWhileCondition,
                $"Expected while condition to be of type '{context.Primitives.Bool.DisplayString()}' but found {type.DisplayString()}.");
        }

        return new WhileCodeGen(
            cond,
            body,
            _buildState);
    }

    public void Continue(CodeGenContext context)
    {
        throw new NotImplementedException();
    }

    public void Break(CodeGenContext context)
    {
        throw new NotImplementedException();
    }
}
