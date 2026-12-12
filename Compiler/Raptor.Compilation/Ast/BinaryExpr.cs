using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Parsing;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.Ast;

public class BinaryExpr : IExpr
{
    private readonly IExpr _lhs;
    private readonly IExpr _rhs;
    private readonly int _op;

    private readonly BuildState _buildState;

    public BinaryExpr(IExpr lhs, IExpr rhs, int op, BuildState buildState)
    {
        _lhs = lhs;
        _rhs = rhs;
        _op = op;
        _buildState = buildState;
    }

    public bool IsIndexExpr()
    {
        return _op == Tokens.EmptyIndex;
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        ICodeGen lhsCodeGen = _lhs.Analyse(context, false);
        ICodeGen rhsCodeGen = _rhs.Analyse(context, false);

        if(!IsValidToken())
        {
            _buildState.Add(
                LogRepo.InvalidBinaryOperation,
                $"Unsupported binary operator: '{Tokens.ToString(_op)}'.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        TypeRef lhsType = lhsCodeGen.Type(context);
        TypeRef rhsType = rhsCodeGen.Type(context);

        if (_op == Tokens.And || _op == Tokens.Or)
        {
            if (lhsType != context.Primitives.Bool || rhsType != context.Primitives.Bool)
            {
                _buildState.Add(
                    LogRepo.InvalidBinaryOperation,
                    $"Both sides of '{Tokens.ToString(_op)}' must be booleans.");
            }

            return new BinaryCodeGen(lhsCodeGen, rhsCodeGen, _op, _buildState, false);
        }

        if(Tokens.IsCompoundAssignment(_op))
        {
            StoreExpr.Analyse(context, _lhs, lhsCodeGen, rhsCodeGen, _buildState);
        }

        bool isLhsBasePrimitive = lhsType.BaseType().IsPrimitive();
        bool isRhsBasePrimitive = rhsType.BaseType().IsPrimitive();

        if (!lhsType.IsSlice() && lhsType.DereferenceType()?.IsSlice() != true && isLhsBasePrimitive && isRhsBasePrimitive)
        {
            return AnalysePrimitives(context, lhsCodeGen, rhsCodeGen, lhsType, rhsType);
        }
        else if(lhsType.IsSlice() || lhsType.DereferenceType()?.IsSlice() == true)
        {
            // TODO: Could probably pull this out and detect it during parsing?
            return AnalyseSlice(context, lhsCodeGen, rhsCodeGen, lhsType, rhsType);
        }
        else
        {
            return AnalyseCustomTypes(context, forStore, lhsCodeGen, rhsCodeGen, lhsType, rhsType);
        }
    }

    private ICodeGen AnalyseCustomTypes(
        AnalysisContext context,
        bool forStore,
        ICodeGen lhsCodeGen,
        ICodeGen rhsCodeGen,
        TypeRef lhsType,
        TypeRef rhsType)
    {
        if (lhsType.PointerLevel() > 1 || rhsType.PointerLevel() > 1)
        {
            _buildState.Add(
                LogRepo.InvalidBinaryOperation,
                "Binary operators are not supported for pointer types with more than 1 level of indirection.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        TypeRef lhsBaseType = lhsType.BaseType();
        TypeRef rhsBaseType = rhsType.BaseType();
        if (lhsBaseType == rhsBaseType)
        {
            Struct? structType = context.ModuleContext.GetStruct(lhsBaseType);
            if(structType == null)
            {
                _buildState.Add(
                    LogRepo.InvalidBinaryOperation,
                    $"Binary operators are not supported for type '{lhsBaseType.DisplayString()}'.");
                return new NoCodeGen(context.Primitives.Unknown);
            }

            if(structType.StructType == StructType.Enum)
            {
                return AnalyseEnum(context, lhsCodeGen, rhsCodeGen, structType);
            }
        }

        (IExpr, ICodeGen) lhsOpOverload = AdjustForCustomType(lhsType, _lhs, lhsCodeGen);
        (IExpr, ICodeGen) rhsOpOverload = AdjustForCustomType(rhsType, _rhs, rhsCodeGen);

        var op = _op switch
        {
            Tokens.NotEqualsCheck => Tokens.EqualsCheck,
            Tokens.PlusEqual => '+',
            Tokens.MinusEqual => '-',
            Tokens.MultiplyEqual => '*',
            Tokens.DivideEqual => '/',
            _ => _op,
        };

        IExpr[] args;
        ICodeGen[] codeGen;
        if (_op == Tokens.EmptyIndex)
        {
            args = [lhsOpOverload.Item1, rhsOpOverload.Item1, new BoolExpr(forStore, _buildState)];
            codeGen = [lhsOpOverload.Item2, rhsOpOverload.Item2, new BoolCodeGen(forStore, _buildState)];
        }
        else
        {
            args = [lhsOpOverload.Item1, rhsOpOverload.Item1];
            codeGen = [lhsOpOverload.Item2, rhsOpOverload.Item2];
        }

        var callExpr = new CallExpr($"operator{op}", args, [], _buildState, null);

        return new OperatorOverloadCodeGen(
            lhsCodeGen,
            _op,
            callExpr.Analyse(context, codeGen),
            lhsCodeGen.Type(context).IsPointer(),
            _buildState);
    }

    private ICodeGen AnalyseEnum(
        AnalysisContext context,
        ICodeGen lhsCodeGen,
        ICodeGen rhsCodeGen,
        Struct structType)
    {
        if(structType.EnumItems.Any(x => x.Value.Fields.Any()))
        {
            _buildState.Add(
                LogRepo.InvalidBinaryOperation,
                $"Comparison is not supported for tagged unions.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        if(_op != Tokens.EqualsCheck && _op != Tokens.NotEqualsCheck)
        {
            _buildState.Add(
                LogRepo.InvalidBinaryOperation,
                $"Only equality and inequality operators are supported for enum types but found '{Tokens.ToString(_op)}'.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        return new EnumComparisonCodeGen(lhsCodeGen, rhsCodeGen, _op, _buildState);
    }

    private ICodeGen AnalysePrimitives(AnalysisContext context, ICodeGen lhsCodeGen, ICodeGen rhsCodeGen, TypeRef lhsType, TypeRef rhsType)
    {
        if (lhsType != rhsType)
        {
            _buildState.Add(LogRepo.InvalidBinaryOperation, "Types must match for primitive binary operation.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        // Since it's already been checked that lhs and rhs are the same, only need to check lhs
        if (!lhsType.IsInt() && !lhsType.IsFloat())
        {
            _buildState.Add(
                LogRepo.InvalidBinaryOperation,
                $"Expected numeric types for primitive binary operation but found '{lhsType.DisplayString()}'.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        // Since it's already been checked that lhs and rhs are the same, only need to check lhs
        if (!lhsType.IsInt() && _op == '%')
        {
            _buildState.Add(LogRepo.InvalidBinaryOperation, "Modulo operator is only supported for integer types.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        return new BinaryCodeGen(lhsCodeGen, rhsCodeGen, _op, _buildState, lhsType.IsPointer());
    }

    private ICodeGen AnalyseSlice(AnalysisContext context, ICodeGen lhsCodeGen, ICodeGen rhsCodeGen, TypeRef lhsType, TypeRef rhsType)
    {
        if (_op != Tokens.EmptyIndex)
        {
            _buildState.Add(
                LogRepo.InvalidBinaryOperation,
                $"Only indexing operator is supported for slice types but found '{Tokens.ToString(_op)}'.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        if (rhsType != context.ModuleContext.I32)
        {
            _buildState.Add(
                LogRepo.InvalidBinaryOperation,
                $"Slice index must be of type 'i32' but found '{rhsType.DisplayString()}'.");
            return new NoCodeGen(context.Primitives.Unknown);
        }

        TypeRef? elementType = lhsType.IsPointer() ? lhsType.DereferenceType()?.DereferenceType() : lhsType.DereferenceType();
        if (elementType == null)
        {
            throw new CompilerException("Slice did not have element type.");
        }

        bool sliceOnPointer = lhsType.IsPointer();
        string sliceIndexVariableName = Guid.NewGuid().ToString();
        context.VarInfos.Add(
            sliceIndexVariableName,
            new VariableInfo(sliceIndexVariableName, elementType.PointerType(), context.ModuleContext.ModuleName(), context.ModuleRegistry, context.UnsafeFlag)
                .MarkInitialised(),
            _buildState);

        return new SliceAccessCodeGen(lhsCodeGen, rhsCodeGen, sliceOnPointer, sliceIndexVariableName, _buildState);
    }

    private (IExpr, ICodeGen) AdjustForCustomType(TypeRef type, IExpr expr, ICodeGen codeGen)
    {
        if (type.IsPointer())
        {
            return (expr, codeGen);
        }

        if (!codeGen.IsAddressable())
        {
            string newVariable = Guid.NewGuid().ToString().Replace("-", "");
            var newExpr = 
                new GetPtrExpr(
                    new StoreExpr(
                        new VariableDeclarationExpr(newVariable, new TypeDescription(type, _buildState), _buildState),
                        expr,
                        _buildState),
                    _buildState);

            var newCodeGen =
                new GetPtrCodeGen(
                    new StoreCodeGen(
                        new VariableDeclarationCodeGen(newVariable, type, _buildState),
                        codeGen,
                        _buildState),
                    _buildState);

            return (newExpr, newCodeGen);
        }

        return (new GetPtrExpr(expr, _buildState), new GetPtrCodeGen(codeGen, _buildState));
    }

    private bool IsValidToken()
    {
        switch (_op)
        {
            case '+':
            case '-':
            case '*':
            case '/':
            case Tokens.EqualsCheck:
            case Tokens.NotEqualsCheck:
            case '<':
            case '>':
            case Tokens.LessThanOrEqual:
            case Tokens.GreaterThanOrEqual:
            case Tokens.And:
            case Tokens.Or:
            case Tokens.EmptyIndex:
            case '%':
            case Tokens.PlusEqual:
            case Tokens.MinusEqual:
            case Tokens.MultiplyEqual:
            case Tokens.DivideEqual:
                return true;
            default:
                return false;
        }
    }
}
