using Raptor.Compilation.Ast;
using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Modules;

namespace Raptor.Compilation.Meta;

public unsafe struct TypedAst
{
    // TypedFileAst*
    public RaptorSlice<IntPtr> Files;
}

public unsafe struct TypedFileAst
{
    public RaptorString File;

    // TypedExpression*
    public RaptorSlice<IntPtr> Body;

    public RaptorString Module;

    public RaptorSlice<RaptorString> Usings;
}

public unsafe struct TypedExpression
{
    public TypedExpr* Expr;

    public RaptorType* Type;

    public RaptorCodeLocation Location;

    public static TypedExpression* Create<T>(
        AnalysisContext context,
        MetaAllocator allocator,
        LlvmInfo llvmInfo,
        TypeRef type,
        CodeLocation codeLocation,
        T expr,
        TypedExpr.TypedExprKind kind) where T : unmanaged
    {
        TypedExpression* result = allocator.Alloc<TypedExpression>();
        result->Type = context.Reflection.GetAnalysisType(type, context.ModuleContext, allocator, llvmInfo);
        result->Location = new RaptorCodeLocation(codeLocation);

        T* exprPtr = allocator.Alloc<T>();
        *exprPtr = expr;

        TypedExpr* typedExpr = allocator.Alloc<TypedExpr>();
        *typedExpr = new TypedExpr
        {
            Kind = kind,
            Data = exprPtr,
        };
        result->Expr = typedExpr;

        return result;
    }

    public static TypedExpression* Create<T>(
        AnalysisContext context,
        MetaAllocator allocator,
        LlvmInfo llvmInfo,
        TypeRef type,
        BuildState buildState,
        T expr,
        TypedExpr.TypedExprKind kind) where T : unmanaged
    {
        return Create<T>(context, allocator, llvmInfo, type, buildState.Location, expr, kind);
    }
}

public unsafe struct RaptorTypeKind
{
    public TypeKind Value;

    private int _padding;

    private fixed long _vals[4];

    public static RaptorTypeKind Create<T>(TypeKind variety, T val) where T : unmanaged
    {
        var result = new RaptorTypeKind { Value = variety };

        T* funcKind = (T*)&result._vals[0];
        *funcKind = val;

        return result;
    }

    public static RaptorTypeKind Create(TypeKind variety)
    {
        return Create<byte>(variety, 0);
    }
}

public unsafe struct RaptorTypeKindFunction
{
    public RaptorType* ReturnType;
    // IntPtr -> RaptorType* (C# generics don't like pointers annoyingly)
    public RaptorSlice<IntPtr> Args;
    public bool IsVarArgs;
}

public unsafe struct RaptorTypeKindPointer
{
    public RaptorType* DerefeType;
    public bool DerefMut;
}

public unsafe struct RaptorStructField
{
    public RaptorString Name;
    public RaptorType* Type;
    public AccessModifier Access;
}

public struct RaptorTypeKindStruct
{
    public RaptorSlice<RaptorStructField> Fields;
}

public struct RaptorEnumVariant
{
    public RaptorString Name;
    public int Value;
    public RaptorSlice<RaptorStructField> Fields;
}

public struct RaptorTypeKindEnum
{
    public RaptorSlice<RaptorEnumVariant> Variants;
}

public unsafe struct RaptorTypeKindArray
{
    public RaptorType* ElementType;
    public int Length;
    public bool ElementTypeMut;
}

public unsafe struct RaptorTypeKindSlice
{
    public RaptorType* ElementType;
    public bool ElementTypeMut;
}

public struct RaptorType
{
    public long Id;
    public RaptorString Name;
    public RaptorString ModuleName;
    public RaptorString FullName;
    public AccessModifier AccessModifier;
    public RaptorTypeKind Kind;
    public int Size;
    public bool IsExported;
}

public enum RaptorMaybeKind
{
    None = 0,
    Some = 1,
}

public unsafe struct RaptorMaybe<T>
{
    public RaptorMaybe(RaptorMaybeKind kind, T value)
    {
        Kind = kind;
        Value = value;
        _padding = 0;
    }

    public RaptorMaybeKind Kind;
    private int _padding;
    public T Value;
}

public unsafe struct TypedExpr
{
    public TypedExpr(TypedExprKind kind, void* data)
    {
        Kind = kind;
        Data = data;
        _padding = 0;
    }

    public TypedExprKind Kind;

    // For alignment purposes, add a padding field to ensure the struct is aligned correctly in memory.
    private readonly int _padding;

    public void* Data;

    public enum TypedExprKind
    {
        NoCodeGen = 0,
        ArrayBulkInit = 1,
        ArrayDirectInit = 2,
        BinaryBitwise = 3,
        Binary = 4,
        BitwiseNot = 5,
        Block = 6,
        Bool = 7,
        Break = 8,
        Call = 9,
        Cast = 10,
        Continue = 11,
        Default = 12,
        Defer = 13,
        Dereference = 14,
        Enum = 15,
        EnumInit = 16,
        Float = 17,
        For = 18,
        Function = 19,
        FunctionLookup = 20,
        GetPtr = 21,
        GlobalVariable = 22,
        If = 23,
        Integer = 24,
        Invert = 25,
        MetaFunctionName = 26,
        Negation = 27,
        OperatorOverload = 28,
        Panic = 29,
        Reflection = 30,
        Return = 31,
        SizeOf = 32,
        SliceAccess = 33,
        Slice = 34,
        Store = 35,
        String = 36,
        StructAccess = 37,
        Struct = 38,
        StructInit = 39,
        Switch = 40,
        Unsafe = 41,
        Using = 42,
        Variable = 43,
        VariableDeclaration = 44,
        While = 45,
        Constraint = 46,
        EnumComparison = 47,
    }
}

public unsafe struct TypedFieldInit
{
    public RaptorString Name;
    public TypedExpression* Value;
}

public unsafe struct TypedFunctionArgument
{
    public RaptorString Name;
    public RaptorType* Type;
}

public unsafe struct TypedFunction
{
    public RaptorString Name;
    public RaptorString ModuleName;
    public RaptorType* ReturnType;
    public RaptorSlice<TypedFunctionArgument> Args;
    public AccessModifier AccessModifier;
    public ExternSource ExternSource;
    public bool IsUnsafe;
    public RaptorString SourcePackage;
    public RaptorCodeLocation Location;
}

public struct TypedNoCodeGenExpr
{ }

public unsafe struct TypedArrayBulkInitExpr
{
    public int Length;
    public TypedExpression* Element;
    public RaptorType* ElementsType;
    public RaptorType* ArrType;
}

public unsafe struct TypedArrayDirectInitExpr
{
    // Should be TypedExpression*
    public RaptorSlice<IntPtr> Element;
    public RaptorType* ElementsType;
    public RaptorType* ArrType;
}

public enum BinaryBitwiseOperator
{
    BitAnd = 0,
    BitOr = 1,
    BitXor = 2,
    BitShiftLeft = 3,
    BitShiftRight = 4,
}

public unsafe struct TypedBinaryBitwiseExpr
{
    public TypedExpression* Left;
    public TypedExpression* Right;
    public BinaryBitwiseOperator Operator;
}

public enum BinaryOperator
{
    Plus = 0,
    Minus = 1,
    Multiply = 2,
    Divide = 3,
    Equals = 4,
    NotEquals = 5,
    LessThan = 6,
    GreaterThan = 7,
    LessThanOrEqual = 8,
    GreaterThanOrEqual = 9,
    And = 10,
    Or = 11,
    EmptyIndex = 12,
    Modulo = 13,
    PlusEqual = 14,
    MinusEqual = 15,
    MultiplyEqual = 16,
    DivideEqual = 17,
}

public unsafe struct TypedBinaryExpr
{
    public TypedExpression* Lhs;
    public TypedExpression* Rhs;
    public BinaryOperator Operator;
}

public unsafe struct TypedBitwiseNotExpr
{
    public TypedExpression* Expr;
}

public struct TypedBlockExpr
{
    // TypedExpression*
    public RaptorSlice<IntPtr> Body;
    public bool IsNewScope;
}

public struct TypedBoolExpr
{
    public bool Value;
}

public struct TypedBreakExpr
{}

public unsafe struct TypedCallProvider
{
    public TypedCallProvider(TypedCallProviderKind kind, void* data)
    {
        Kind = kind;
        Data = data;
        _padding = 0;
    }

    public TypedCallProviderKind Kind;
    private int _padding;
    public void* Data;

    public enum TypedCallProviderKind
    {
        Function = 0,
        FunctionPtr = 1,
    }
}

public struct TypedCallExpr
{
    public TypedCallProvider Provider;
    // TypedExpression*
    public RaptorSlice<IntPtr> Args;
}

public unsafe struct TypedCastExpr
{
    public TypedExpression* Expr;
    public RaptorType* ToCastTo;
}

public struct TypedContinueExpr
{}

public unsafe struct TypedDefaultExpr
{
    public RaptorType* Type;
}

public unsafe struct TypedDeferExpr
{
    public TypedExpression* ToRun;
}

public unsafe struct TypedDereferenceExpr
{
    public TypedExpression* Expr;
}

public unsafe struct TypedEnumExpr
{
    public RaptorType* Type;
}

public unsafe struct TypedEnumInitExpr
{
    public RaptorType* Type;
    public RaptorString VariantName;
    public RaptorSlice<TypedFieldInit> FieldInits;
}

public struct TypedFloatExpr
{
    public float Value;
}

public unsafe struct TypedForExpr
{
    public TypedExpression* Variable;
    public TypedExpression* Start;
    public TypedExpression* End;
    // TypedExpression*
    public RaptorSlice<IntPtr> Body;
}

public unsafe struct TypedFunctionExpr
{
    public TypedFunction* Function;
    // TypedExpression*
    public RaptorMaybe<RaptorSlice<IntPtr>> Body;
}

public unsafe struct TypedFunctionLookupExpr
{
    public TypedFunction* Function;
}

public unsafe struct TypedGetPtrExpr
{
    public TypedExpression* Expr;
}

public unsafe struct TypedGlobalVariableExpr
{
    public RaptorString Name;
    public RaptorType* Type;
    public AccessModifier AccessModifier;
}

public unsafe struct TypedIfExpr
{
    public TypedExpression* Condition;
    public TypedExpression* ThenBody;
    // TypedExpression*
    public RaptorMaybe<IntPtr> ElseBody;
}

public struct TypedIntegerExpr
{
    public int Value;
}

public unsafe struct TypedInvertExpr
{
    public TypedExpression* Expr;
}

public struct TypedMetaFunctionNameExpr
{ }

public unsafe struct TypedNegationExpr
{
    public TypedExpression* Expr;
}

public unsafe struct TypedOperatorOverloadExpr
{
    public BinaryOperator Op;
    public TypedExpression* Call;
}

public unsafe struct TypedPanicExpr
{
    public TypedExpression* Message;
}

public unsafe struct TypedReflectionExpr
{
    public RaptorType* Type;
}

public struct TypedReturnExpr
{
    // TypedExpression*
    public RaptorMaybe<IntPtr> Value;
}

public unsafe struct TypedSizeOfExpr
{
    public RaptorType* Type;
}

public unsafe struct TypedSliceAccessExpr
{
    public TypedExpression* Slice;
    public TypedExpression* Index;
}

public unsafe struct TypedSliceExpr
{
    public TypedExpression* Arr;
    // TypedExpression*
    public RaptorMaybe<IntPtr> Start;
    // TypedExpression*
    public RaptorMaybe<IntPtr> End;
    public RaptorType* SliceType;
    public RaptorType* ArrType;
}

public unsafe struct TypedStoreExpr
{
    public TypedExpression* Lhs;
    public TypedExpression* Rhs;
}

public struct TypedStringExpr
{
    public RaptorString Value;
}

public unsafe struct TypedStructAccessExpr
{
    public TypedExpression* Struct;
    public RaptorString FieldName;
    public RaptorType* ToAccessType;
}

public unsafe struct TypedStructExpr
{
    public RaptorType* Type;
    // TypedExpression*
    public RaptorSlice<IntPtr> OperatorOverloads;
}

public unsafe struct TypedStructInitExpr
{
    public RaptorType* Type;
    public RaptorSlice<TypedFieldInit> FieldInits;
    // TypedExpression*
    public RaptorMaybe<IntPtr> Spread;
}

public unsafe struct TypedSwitchCase
{
    public TypedSwitchCaseType Type;

    private int _padding;

    private long _val;

    public static TypedSwitchCase Create<T>(TypedSwitchCaseType type, T val) where T : unmanaged
    {
        var result = new TypedSwitchCase { Type = type };

        T* funcKind = (T*)&result._val;
        *funcKind = val;

        return result;
    }

    public enum TypedSwitchCaseType
    {
        Integer = 0,
        Enum = 1,
    }
}

public unsafe struct TypedSwitchCaseEnumData
{
    public RaptorString VariantName;
    // RaptorString
    public RaptorSlice<RaptorString> Extracts;
}


public struct TypedSwitchBlock
{
    public TypedSwitchCase SwitchCase;

    // TypedExpression*
    public RaptorSlice<IntPtr> Body;
}

public unsafe struct TypedSwitchExpr
{
    public TypedExpression* Condition;
    // TypedSwitchBlock*
    public RaptorSlice<IntPtr> Cases;
    // TypedExpression*
    public RaptorMaybe<RaptorSlice<IntPtr>> DefaultCase;
}

public struct TypedUnsafeExpr
{
    public RaptorSlice<UnsafeFlag> Flags;
    // TypedExpression*
    public RaptorSlice<IntPtr> Body;
}

public unsafe struct TypedUsingExpr
{
    public TypedExpression* NewContext;
    public TypedExpression* Body;
}

public struct TypedVariableExpr
{
    public RaptorString Name;
}

public unsafe struct TypedVariableDeclarationExpr
{
    public RaptorString Name;
}

public unsafe struct TypedWhileExpr
{
    public TypedExpression* Cond;
    // TypedExpression*
    public RaptorSlice<IntPtr> Body;
}

public unsafe struct TypedConstraintFunction
{
    public RaptorString Name;
    public RaptorType* ReturnType;
    public RaptorSlice<TypedFunctionArgument> Args;
}

public unsafe struct TypedConstraintExpr
{
    public RaptorString Name;
    public RaptorSlice<RaptorString> GenericArgDescriptions;
    public AccessModifier AccessModifier;
    public RaptorSlice<TypedConstraintFunction> Functions;
}

public unsafe struct TypedEnumComparisonExpr
{
    public TypedExpression* Lhs;
    public TypedExpression* Rhs;
    public BinaryOperator Operator;
}