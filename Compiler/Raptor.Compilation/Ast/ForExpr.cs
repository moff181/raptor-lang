using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Parsing;
using Raptor.Compilation.Utility;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.Ast;

public class ForExpr : IExpr, ILoop
{
    private readonly VariableDeclarationExpr _variableExpr;
    private readonly IExpr _start;
    private readonly IExpr _end;
    private readonly IExpr[] _body;

    private readonly BuildState _buildState;

    public ForExpr(
        VariableDeclarationExpr variableExpr,
        IExpr start,
        IExpr end,
        IExpr[] body,
        BuildState buildState)
    {
        _variableExpr = variableExpr;
        _start = start;
        _end = end;
        _body = body;
        _buildState = buildState;
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        VariableInfos varInfos = context.VarInfos.CloneForNewScope(false);
        AnalysisContext varInfosContext = context.WithVarInfos(varInfos);

        ICodeGen varCodeGen = _variableExpr.Analyse(varInfosContext, false);
        varCodeGen.GetVarInfo(varInfosContext)?.MarkInitialised();

        Dictionary<string, OldVarInfo> initStates =
            varInfos.ToDictionary(
                x => x.Key,
                x => new OldVarInfo(x.Value.Initialised));

        VariableInfos rangeVarInfos = varInfos.CloneForNewScope(false);
        AnalysisContext rangeContext = context.WithVarInfos(rangeVarInfos);

        ICodeGen startCodeGen = _start.Analyse(rangeContext, false);
        ICodeGen endCodeGen = _end.Analyse(rangeContext, false);

        VariableInfos bodyVarInfos = rangeVarInfos.CloneForNewScope(true);
        ICodeGen[] bodyCodeGens = BlockUtility.AnalyseBlock(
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

        TypeRef startType = startCodeGen.Type(varInfosContext);
        if (startType != context.ModuleContext.I32)
        {
            _buildState.Add(LogRepo.InvalidForRange, $"Start of 'for' loop must be an 'i32', but found {startType.DisplayString()}");
        }

        TypeRef endType = endCodeGen.Type(varInfosContext);
        if (endType != context.ModuleContext.I32)
        {
            _buildState.Add(LogRepo.InvalidForRange, $"End of 'for' loop must be an 'i32', but found {endType.DisplayString()}");
        }

        return new ForCodeGen(
            varCodeGen,
            startCodeGen,
            endCodeGen,
            bodyCodeGens,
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
