using Raptor.Compilation.Ast;
using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Meta;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.CodeGen
{
    public class EnumComparisonCodeGen : ICodeGen
    {
        private readonly ICodeGen _lhs;
        private readonly ICodeGen _rhs;
        private readonly int _op;
        private readonly BuildState _buildState;

        public EnumComparisonCodeGen(ICodeGen lhs, ICodeGen rhs, int op, BuildState buildState)
        {
            _lhs = lhs;
            _rhs = rhs;
            _op = op;
            _buildState = buildState;
        }

        public ValueRef CodeGen(CodeGenContext context)
        {
            ValueRef lhs = _lhs.CodeGen(context);
            ValueRef rhs = _rhs.CodeGen(context);

            if(lhs.Type.IsPointer())
            {
                lhs = lhs.Load(context.Builder);
            }

            if(rhs.Type.IsPointer())
            {
                rhs = rhs.Load(context.Builder);
            }

            ValueRef lhsEnumVal = lhs.ExtractValue(context.Builder, 0, context.Primitives.I32);
            ValueRef rhsEnumVal = rhs.ExtractValue(context.Builder, 0, context.Primitives.I32);

            return _op == Tokens.EqualsCheck
                ? lhsEnumVal.Equals(context.Builder, rhsEnumVal)
                : lhsEnumVal.NotEquals(context.Builder, rhsEnumVal);
        }

        public ValueRef? GetAddress(CodeGenContext context) => null;

        public TypeRef Type(AnalysisContext context) => context.Primitives.Bool;

        public VariableInfo? GetVarInfo(AnalysisContext context) => null;

        public CompTimeValue? AsCompTimeValue(AnalysisContext analysisContext)
        {
            CompTimeValue? lhs = _lhs.AsCompTimeValue(analysisContext);
            if(lhs == null)
            {
                return null;
            }

            CompTimeValue? rhs = _rhs.AsCompTimeValue(analysisContext);
            if (rhs == null)
            {
                return null;
            }

            if(lhs.Type.IsPointer() || rhs.Type.IsPointer())
            {
                return null;
            }

            CompTimeValue? lhsField = lhs.GetField(EnumExpr.InbuiltEnumValueFieldName);
            CompTimeValue? rhsField = rhs.GetField(EnumExpr.InbuiltEnumValueFieldName);
            if (lhsField == null || rhsField == null)
            {
                return null;
            }

            if(_op == Tokens.EqualsCheck)
            {
                return new CompTimeValue(
                    lhsField.AsValueType<int>() == rhsField.AsValueType<int>(),
                    analysisContext.Primitives.Bool);
            }
            else
            {
                return new CompTimeValue(
                    lhsField.AsValueType<int>() != rhsField.AsValueType<int>(),
                    analysisContext.Primitives.Bool);
            }
        }

        public bool Returns(Primitives primitives) => false;

        public bool Branches(Primitives primitives) => false;

        public bool IsAddressable() => false;

        public unsafe TypedExpression* AsTypedExpression(AnalysisContext context, MetaAllocator allocator, LlvmInfo llvmInfo)
        {

            var expr = new TypedEnumComparisonExpr
            {
                Lhs = _lhs.AsTypedExpression(context, allocator, llvmInfo),
                Rhs = _rhs.AsTypedExpression(context, allocator, llvmInfo),
                Operator = _op switch
                {
                    '+' => BinaryOperator.Plus,
                    '-' => BinaryOperator.Minus,
                    '*' => BinaryOperator.Multiply,
                    '/' => BinaryOperator.Divide,
                    Tokens.EqualsCheck => BinaryOperator.Equals,
                    Tokens.NotEqualsCheck => BinaryOperator.NotEquals,
                    '<' => BinaryOperator.LessThan,
                    '>' => BinaryOperator.GreaterThan,
                    Tokens.LessThanOrEqual => BinaryOperator.LessThanOrEqual,
                    Tokens.GreaterThanOrEqual => BinaryOperator.GreaterThanOrEqual,
                    Tokens.And => BinaryOperator.And,
                    Tokens.Or => BinaryOperator.Or,
                    '%' => BinaryOperator.Modulo,
                    Tokens.PlusEqual => BinaryOperator.PlusEqual,
                    Tokens.MinusEqual => BinaryOperator.MinusEqual,
                    Tokens.MultiplyEqual => BinaryOperator.MultiplyEqual,
                    Tokens.DivideEqual => BinaryOperator.DivideEqual,
                    _ => throw new CompilerException("Unexpected binary operator was passed through to analysis serialisation phase."),
                }
            };

            return TypedExpression.Create(
                context,
                allocator,
                llvmInfo,
                Type(context),
                _buildState,
                expr,
                TypedExpr.TypedExprKind.EnumComparison);
        }
    }
}
