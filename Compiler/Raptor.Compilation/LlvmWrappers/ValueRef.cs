using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers.CLayer;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Utility;

namespace Raptor.Compilation.LlvmWrappers;

public class ValueRef
{
    private readonly LlvmValueRef _llvm;

    public ValueRef(LlvmValueRef llvm, TypeRef type)
    {
        _llvm = llvm;
        Type = type;
    }

    public TypeRef Type { get; }

    public static unsafe ValueRef AddFunction(
        LlvmInfo llvmInfo,
        string mangledName,
        TypeRef returnType,
        TypeRef[] args,
        ModuleName moduleName,
        ExternSource externSource,
        bool export,
        bool isVarArg,
        Primitives primitives)
    {
        LlvmTypeRef returnTypeLlvm = returnType.ToLlvm(llvmInfo);

        LlvmTypeRef[] llvmArgs = args.Select(x => x.ToLlvm(llvmInfo)).ToArray();
        fixed(LlvmTypeRef* argsPtr = llvmArgs)
        {
            LlvmTypeRef llvmFuncType = Llvm.FunctionType(returnTypeLlvm, argsPtr, (uint)args.Length, isVarArg);

            LlvmValueRef llvmFunc = Llvm.AddFunction(llvmInfo.Module, mangledName.ToSbytes(), llvmFuncType);

            // TODO: This whole linking logic is really hacky and needs improving, but I really can't be bothered right now.
            bool isSliceFunc = mangledName.Contains(BaseModule.SliceFromPtrFuncName)
                || mangledName.Contains(BaseModule.SliceLengthFuncName);

            Llvm.SetVisibility(
                llvmFunc,    
                !isSliceFunc ? LlvmVisibility.DefaultVisibility : LlvmVisibility.HiddenVisibility);

            Llvm.SetLinkage(
                llvmFunc,
                !isSliceFunc
                    ? LlvmLinkage.ExternalLinkage
                    : LlvmLinkage.PrivateLinkage);

            return new ValueRef(llvmFunc, TypeRef.FuncType(args, returnType, isVarArg, primitives));
        }
    }

    public static ValueRef ConstBool(bool val, LlvmInfo llvmInfo)
    {
        return new ValueRef(
            Llvm.ConstInt(llvmInfo.Primitives.Bool.ToLlvm(llvmInfo), (ulong)(val ? 1 : 0), true),
            llvmInfo.Primitives.Bool);
    }

    public static ValueRef ConstI32(int val, LlvmInfo llvmInfo)
    {
        return new ValueRef(
            Llvm.ConstInt(llvmInfo.Primitives.I32.ToLlvm(llvmInfo), (ulong)val, true),
            llvmInfo.Primitives.I32);
    }

    public static ValueRef ConstF32(float val, LlvmInfo llvmInfo)
    {
        return new ValueRef(
            Llvm.ConstFloat(llvmInfo.Primitives.F32.ToLlvm(llvmInfo), val),
            llvmInfo.Primitives.F32);
    }

    public static ValueRef ConstNull(TypeRef type, LlvmInfo llvmInfo)
    {
        return new ValueRef(Llvm.ConstNull(type.ToLlvm(llvmInfo)), type);
    }

    public static unsafe ValueRef ConstArray(List<ValueRef> values, TypeRef arrType, LlvmInfo llvmInfo)
    {
        LlvmValueRef[] llvmValues = values.Select(x => x._llvm).ToArray();

        fixed (LlvmValueRef* llvmFields = llvmValues)
        {
            return new ValueRef(
                Llvm.ConstArray(arrType.ToLlvm(llvmInfo), llvmFields, (uint)llvmValues.Length),
                arrType);
        }
    }

    public static ValueRef GlobalString(IrBuilder builder, string str, out int bytesLength)
    {
        LlvmValueRef built = builder.CreateGlobalStringPtr(str, "string", out bytesLength);
        return new ValueRef(built, builder.LlvmInfo.Primitives.I8.PointerType());
    }

    public unsafe LlvmBasicBlockRef AppendBasicBlock(string label)
    {
        return Llvm.CreateBasicBlock(label.ToSbytes(), _llvm);
    }

    public ValueRef Call(IrBuilder builder, ValueRef[] argsV, TypeRef returnType, string? label = null)
    {
        label = label ?? "calltmp";

        LlvmValueRef llvm = builder.CreateCall(
            Type.ToLlvm(builder.LlvmInfo),
            _llvm,
            argsV.Select(x => x._llvm).ToArray(),
            returnType != builder.LlvmInfo.Primitives.Void ? label : "");

        return new ValueRef(llvm, returnType);
    }

    public void CondBranch(IrBuilder builder, LlvmBasicBlockRef trueBlock, LlvmBasicBlockRef falseBlock)
    {
        builder.CreateCondBr(_llvm, trueBlock, falseBlock);
    }

    public void SetLinkage(LlvmLinkage linkage)
    {
        Llvm.SetLinkage(_llvm, linkage);
    }

    public void SetVisibility(LlvmVisibility visibility)
    {
        Llvm.SetVisibility(_llvm, visibility);
    }

    public ValueRef Load(IrBuilder builder)
    {
        TypeRef? dereferenceType = Type.DereferenceType();
        if (dereferenceType == null)
        {
            throw new CompilerException("AST analysis did not detect the loading of a non-pointer type.");
        }

        return new ValueRef(
            builder.CreateLoad(dereferenceType.ToLlvm(builder.LlvmInfo), _llvm, "load"),
            dereferenceType);
    }

    public void Return(IrBuilder builder)
    {
        builder.CreateRet(_llvm);
    }

    public unsafe ValueRef[] GetParams(TypeRef[] types)
    {
        uint count = Llvm.GetParamCount(_llvm);
        var paramArr = new LlvmValueRef[count];
        fixed (LlvmValueRef* ptr = paramArr)
        {
            Llvm.GetParams(_llvm, ptr);
        }

        var result = new List<ValueRef>();
        for (int i = 0; i < paramArr.Length; i++)
        {
            result.Add(new ValueRef(paramArr[i], types[i]));
        }

        return result.ToArray();
    }

    public unsafe void SetName(string name)
    {
        Llvm.SetName(_llvm, name.ToSbytes());
    }

    public void Store(IrBuilder builder, ValueRef toStore)
    {
        builder.CreateStore(toStore._llvm, _llvm);
    }

    public ValueRef Negate(IrBuilder builder)
    {
        return Type.IsInt()
            ? new ValueRef(builder.CreateNegate(_llvm, "negate"), Type)
            : new ValueRef(builder.CreateFNegate(_llvm, "negate"), Type);
    }

    public ValueRef Add(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateAdd(_llvm, other._llvm, "add")
                : builder.CreateFAdd(_llvm, other._llvm, "add"),
            Type);
    }

    public ValueRef Subtract(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateSub(_llvm, other._llvm, "subtract")
                : builder.CreateFSub(_llvm, other._llvm, "subtract"),
            Type);
    }

    public ValueRef Multiply(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateMul(_llvm, other._llvm, "multiply")
                : builder.CreateFMul(_llvm, other._llvm, "multiply"),
            Type);
    }

    public ValueRef Divide(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateSDiv(_llvm, other._llvm, "divide")
                : builder.CreateFDiv(_llvm, other._llvm, "divide"),
            Type);
    }

    public ValueRef Equals(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateICmp(LlvmPredicate.LLVMIntEQ, _llvm, other._llvm, "equals")
                : builder.CreateFCmp(LlvmPredicate.LLVMFloatOEQ, _llvm, other._llvm, "equals"),
            builder.LlvmInfo.Primitives.Bool);
    }

    public ValueRef NotEquals(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateICmp(LlvmPredicate.LLVMIntNE, _llvm, other._llvm, "notEquals")
                : builder.CreateFCmp(LlvmPredicate.LLVMFloatONE, _llvm, other._llvm, "notEquals"),
            builder.LlvmInfo.Primitives.Bool);
    }

    public ValueRef LessThan(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateICmp(LlvmPredicate.LLVMIntSLT, _llvm, other._llvm, "lessThan")
                : builder.CreateFCmp(LlvmPredicate.LLVMFloatOLT, _llvm, other._llvm, "lessThan"),
            builder.LlvmInfo.Primitives.Bool);
    }

    public ValueRef GreaterThan(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateICmp(LlvmPredicate.LLVMIntSGT, _llvm, other._llvm, "greaterThan")
                : builder.CreateFCmp(LlvmPredicate.LLVMFloatOGT, _llvm, other._llvm, "greaterThan"),
            builder.LlvmInfo.Primitives.Bool);
    }

    public ValueRef LessThanOrEquals(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateICmp(LlvmPredicate.LLVMIntSLE, _llvm, other._llvm, "lessThanOrEquals")
                : builder.CreateFCmp(LlvmPredicate.LLVMFloatOLE, _llvm, other._llvm, "lessThanOrEquals"),
            builder.LlvmInfo.Primitives.Bool);
    }

    public ValueRef GreaterThanOrEquals(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(
            Type.IsInt()
                ? builder.CreateICmp(LlvmPredicate.LLVMIntSGE, _llvm, other._llvm, "greaterThanOrEquals")
                : builder.CreateFCmp(LlvmPredicate.LLVMFloatOGE, _llvm, other._llvm, "greaterThanOrEquals"),
            builder.LlvmInfo.Primitives.Bool);
    }

    public ValueRef Modulo(IrBuilder builder, ValueRef other)
    {
        return new ValueRef(builder.CreateModulo(_llvm, other._llvm, "modulo"), Type);
    }

    public ValueRef StructGep(IrBuilder builder, uint i, TypeRef fieldType)
    {
        TypeRef? dereferenceType = Type.DereferenceType();
        if (dereferenceType == null)
        {
            throw new CompilerException("Can not use struct GEP on a non-pointer type.");
        }

        return new ValueRef(
            builder.CreateStructGEP(dereferenceType.ToLlvm(builder.LlvmInfo), _llvm, i, $"gep{i}"),
            fieldType.PointerType());
    }

    public ValueRef ExtractValue(IrBuilder builder, uint i, TypeRef fieldType)
    {
        return new ValueRef(
            builder.CreateExtractValue(_llvm, i, $"extract{i}"),
            fieldType);
    }

    public ValueRef Gep(IrBuilder builder, ValueRef offset, TypeRef fieldType)
    {
        return new ValueRef(
            builder.CreateGep(_llvm, offset._llvm, fieldType.ToLlvm(builder.LlvmInfo), "gep"),
            fieldType.PointerType());
    }

    public ValueRef IntCast(IrBuilder builder, TypeRef targetType, string name)
    {
        LlvmValueRef llvm = builder.CreateIntCast(_llvm, targetType.ToLlvm(builder.LlvmInfo), name);
        return new ValueRef(llvm, targetType);
    }

    public ValueRef FloatCast(IrBuilder builder, TypeRef targetType, string name)
    {
        LlvmValueRef llvm = builder.CreateFloatCast(_llvm, targetType.ToLlvm(builder.LlvmInfo), name);
        return new ValueRef(llvm, targetType);
    }

    public ValueRef ConstBitCast(TypeRef targetType, LlvmInfo llvmInfo)
    {
        LlvmValueRef llvm = Llvm.ConstBitCast(_llvm, targetType.ToLlvm(llvmInfo));
        return new ValueRef(llvm, targetType);
    }

    public unsafe void AddIncoming(ValueRef[] results, LlvmBasicBlockRef[] blocks)
    {
        if (results.Length != blocks.Length)
        {
            throw new CompilerException("AddIncoming requires that the number of results and blocks should match.");
        }

        for (int i = 0; i < results.Length; i++)
        {
            Llvm.AddIncoming(_llvm, results[i]._llvm, blocks[i]);
        }
    }

    public unsafe static ValueRef ConstStruct(ValueRef[] values, TypeRef resultType, LlvmInfo llvmInfo)
    {
        LlvmValueRef[] llvmElements = values.Select(x => x._llvm).ToArray();
        fixed (LlvmValueRef* ptr = llvmElements)
        {
            LlvmValueRef llvm = Llvm.ConstNamedStruct(resultType.ToLlvm(llvmInfo), ptr, (uint)llvmElements.Length);
            return new ValueRef(llvm, resultType);
        }
    }

    public unsafe static ValueRef ConstAnonymousStruct(ValueRef[] values, LlvmInfo llvmInfo, bool packed = false)
    {
        LlvmValueRef[] llvmElements = values.Select(x => x._llvm).ToArray();
        fixed (LlvmValueRef* ptr = llvmElements)
        {
            LlvmValueRef llvm = Llvm.ConstAnonymousStruct(ptr, (uint)llvmElements.Length, packed);
            return new ValueRef(llvm, TypeRef.Anonymous(llvm));
        }
    }

    public unsafe void SetInitializer(ValueRef value)
    {
        Llvm.SetInitializer(_llvm, value._llvm);
    }
    
    // numCases doesn't include the default block
    public ValueRef Switch(IrBuilder builder, LlvmBasicBlockRef defaultBlock, uint numCases)
    {
        LlvmValueRef result = builder.CreateSwitch(_llvm, defaultBlock, numCases);
        return new ValueRef(result, builder.LlvmInfo.Primitives.Bool);
    }

    public void AddCase(ValueRef condition, LlvmBasicBlockRef basicBlock)
    {
        Llvm.AddCase(_llvm, condition._llvm, basicBlock);
    }

    public ValueRef PointerCast(IrBuilder builder, TypeRef typeRef, string label, LlvmInfo llvmInfo)
    {
        return new ValueRef(builder.CreatePointerCast(_llvm, typeRef.ToLlvm(llvmInfo), label), typeRef);
    }

    public ValueRef CorrectFunctionPointerType()
    {
        return new ValueRef(_llvm, Type.DereferenceType()!);
    }

    public ValueRef And(IrBuilder builder, ValueRef rhs)
    {
        return new ValueRef(builder.CreateBitwiseAnd(_llvm, rhs._llvm), Type);
    }

    public ValueRef Or(IrBuilder builder, ValueRef rhs)
    {
        return new ValueRef(builder.CreateBitwiseOr(_llvm, rhs._llvm), Type);
    }

    public ValueRef Xor(IrBuilder builder, ValueRef rhs)
    {
        return new ValueRef(builder.CreateBitwiseXor(_llvm, rhs._llvm), Type);
    }

    public ValueRef BitwiseNot(IrBuilder builder)
    {
        return new ValueRef(builder.CreateBitwiseNot(_llvm), Type);
    }

    public ValueRef BitwiseShiftLeft(IrBuilder builder, ValueRef rhs)
    {
        return new ValueRef(builder.CreateShiftLeft(_llvm, rhs._llvm), Type);
    }

    public ValueRef BitwiseShiftRight(IrBuilder builder, ValueRef rhs)
    {
        return new ValueRef(builder.CreateShiftRight(_llvm, rhs._llvm), Type);
    }

    public unsafe LlvmMetadataRef? SetDebugMetadataForFunction(
        IrBuilder builder,
        string name,
        CodeLocation location,
        bool isExtern,
        TypeRef[] args,
        LlvmMetadataRef? scope)
    {
        if (!builder.DebugSymbols)
        {
            return null;
        }

        var diArgTypes = new LlvmMetadataRef[args.Length];
        for (int i = 0; i < args.Length; i++)
        {
            diArgTypes[i] = args[i].GetDiType(builder, scope) ?? throw new CompilerException("DI Type not set when debug symbols are enabled");
        }

        LlvmMetadataRef? diFunction = builder.CreateDiFunction(name, location, diArgTypes, isExtern) ?? throw new CompilerException("DI function not set.");

        if (diFunction != null)
        {
            Llvm.SetSubprogram(_llvm, diFunction.Value);
        }

        return diFunction;
    }

    public void InsertDeclare(IrBuilder builder, LlvmMetadataRef? scope, CodeLocation location, LlvmMetadataRef diVariable)
    {
        builder.InsertDeclare(scope, location, _llvm, diVariable, builder.GetInsertBlock());
    }
}
