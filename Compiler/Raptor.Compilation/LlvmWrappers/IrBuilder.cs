using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers.CLayer;
using Raptor.Compilation.Utility;

namespace Raptor.Compilation.LlvmWrappers;

public unsafe class IrBuilder
{
    private readonly bool _debugSymbols;
    private readonly LlvmBuilderRef _builderRef;
    private readonly LlvmDiBuilderRef _diBuilderRef;
    private readonly LlvmFileRefRepo _fileRefRepo;

    public IrBuilder(
        LlvmInfo llvmInfo,
        LlvmFileRefRepo fileRefRepo,
        bool debugSymbols,
        bool isOptimised,
        TargetPlatform platform)
    {
        LlvmInfo = llvmInfo;

        _debugSymbols = debugSymbols;
        _builderRef = Llvm.CreateBuilder(llvmInfo.Context);
        _diBuilderRef = Llvm.CreateDiBuilder(llvmInfo.Module);
        _fileRefRepo = fileRefRepo;

        const string producer = "Raptor";
        sbyte[] empty = new[] { (sbyte)0 };

        fixed (sbyte* emptyPtr = empty)
        {
            CompileUnitRef = Llvm.DiBuilderCreateCompileUnit(
                _diBuilderRef,
                2,
                fileRefRepo.Get("compileUnit", _diBuilderRef),
                producer.ToSbytes(),
                isOptimised,
                emptyPtr,
                1,
                emptyPtr,
                LlvmDWARFEmissionKind.LLVMDWARFEmissionFull,
                0,
                true,
                true,
                emptyPtr,
                emptyPtr);

            if (platform.OperatingSystem == OperatingSystemKind.Windows)
            {
                Llvm.AddModuleFlag(llvmInfo.Module, LlvmModuleFlagBehavior.LLVMModuleFlagBehaviorWarning, "CodeView".ToSbytes(), 1);
            }
            else
            {
                // Without this (or with the CodeView flag set) LLVM doesn't emit any DWARF debug info
                const uint dwarfVersion = 5;
                Llvm.AddModuleFlag(llvmInfo.Module, LlvmModuleFlagBehavior.LLVMModuleFlagBehaviorWarning, "Dwarf Version".ToSbytes(), dwarfVersion);
            }
        }

        BoolType = Llvm.DiBuilderCreateBasicType(_diBuilderRef, "bool".ToSbytes(), 1, DiTypeKinds.Boolean, LlvmDIFlags.LLVMDIFlagTypePassByValue);
        I8Type = Llvm.DiBuilderCreateBasicType(_diBuilderRef, "i8".ToSbytes(), 8, DiTypeKinds.Signed, LlvmDIFlags.LLVMDIFlagTypePassByValue);
        I16Type = Llvm.DiBuilderCreateBasicType(_diBuilderRef, "i16".ToSbytes(), 16, DiTypeKinds.Signed, LlvmDIFlags.LLVMDIFlagTypePassByValue);
        I32Type = Llvm.DiBuilderCreateBasicType(_diBuilderRef, "i32".ToSbytes(), 32, DiTypeKinds.Signed, LlvmDIFlags.LLVMDIFlagTypePassByValue);
        I64Type = Llvm.DiBuilderCreateBasicType(_diBuilderRef, "i64".ToSbytes(), 64, DiTypeKinds.Signed, LlvmDIFlags.LLVMDIFlagTypePassByValue);
        F32Type = Llvm.DiBuilderCreateBasicType(_diBuilderRef, "f32".ToSbytes(), 32, DiTypeKinds.Float, LlvmDIFlags.LLVMDIFlagTypePassByValue);
        F64Type = Llvm.DiBuilderCreateBasicType(_diBuilderRef, "f64".ToSbytes(), 64, DiTypeKinds.Float, LlvmDIFlags.LLVMDIFlagTypePassByValue);
    }

    public bool DebugSymbols => _debugSymbols;

    public LlvmInfo LlvmInfo { get; }

    public LlvmMetadataRef CompileUnitRef { get; }

    public LlvmMetadataRef BoolType { get; }

    public LlvmMetadataRef I8Type { get; }

    public LlvmMetadataRef I16Type { get; }

    public LlvmMetadataRef I32Type { get; }

    public LlvmMetadataRef I64Type { get; }

    public LlvmMetadataRef F32Type { get; }

    public LlvmMetadataRef F64Type { get; }

    public unsafe LlvmMetadataRef? DIPointerType(LlvmMetadataRef? baseType, string name)
    {
        if(baseType == null)
        {
            return null;
        }

        return Llvm.DiBuilderCreatePointerType(_diBuilderRef, baseType.Value, 8 * 8, 8 * 8, name.ToSbytes());
    }

    // Creates a temporary "forward declaration" DI type. This is used as a placeholder for a composite
    // type (struct/union) while its fields are still being computed, so that fields which refer back to
    // the same type (directly, or indirectly through a pointer) don't cause infinite recursion. Once the
    // real type has been built, callers must swap this out via ResolveDiForwardDeclaration.
    public unsafe LlvmMetadataRef? CreateDiForwardDeclaration(string name, CodeLocation location)
    {
        if (!_debugSymbols)
        {
            return null;
        }

        return Llvm.DiBuilderCreateForwardDeclaration(
            _diBuilderRef,
            CompileUnitRef,
            name.ToSbytes(),
            _fileRefRepo.Get(location.File, _diBuilderRef),
            (uint)location.LineNumber,
            0);
    }

    // Replaces every use of a temporary type created by CreateDiForwardDeclaration with the finalised
    // DI type, so debug info produced while the forward declaration was still "live" ends up pointing at
    // the real, fully-built type.
    public void ResolveDiForwardDeclaration(LlvmMetadataRef forwardDeclaration, LlvmMetadataRef resolvedType)
    {
        if (!_debugSymbols)
        {
            return;
        }

        Llvm.MetadataReplaceAllUsesWith(forwardDeclaration, resolvedType);
    }

    public void Finalise()
    {
        Llvm.DiBuilderFinalize(_diBuilderRef);
    }

    public void PositionBuilderAtEnd(LlvmBasicBlockRef bb)
    {
        Llvm.SetInsertPoint(_builderRef, bb);
    }

    public LlvmBasicBlockRef GetInsertBlock()
    {
        return Llvm.GetInsertPoint(_builderRef);
    }

    public LlvmValueRef CreateRetVoid()
    {
        return Llvm.CreateRetVoid(_builderRef);
    }

    public LlvmValueRef CreateRet(LlvmValueRef val)
    {
        return Llvm.CreateRet(_builderRef, val);
    }

    public LlvmValueRef CreateAlloca(LlvmTypeRef type, string str)
    {
        return Llvm.CreateAlloca(_builderRef, type, str.ToSbytes());
    }

    public LlvmValueRef CreateLoad(LlvmTypeRef loadedType, LlvmValueRef val, string name)
    {
        return Llvm.CreateLoad(_builderRef, loadedType, val, name.ToSbytes());
    }

    public LlvmValueRef CreateStore(LlvmValueRef val, LlvmValueRef ptr)
    {
        return Llvm.CreateStore(_builderRef, val, ptr);
    }

    public LlvmValueRef CreateNegate(LlvmValueRef value, string name)
    {
        return Llvm.CreateNegate(_builderRef, value, name.ToSbytes());
    }

    public LlvmValueRef CreateFNegate(LlvmValueRef value, string name)
    {
        return Llvm.CreateFNegate(_builderRef, value, name.ToSbytes());
    }

    public LlvmValueRef CreateAdd(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateAdd(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateFAdd(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateFAdd(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateSub(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateSub(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateFSub(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateFSub(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateMul(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateMul(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateFMul(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateFMul(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateSDiv(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateSDiv(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateFDiv(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateFDiv(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateICmp(LlvmPredicate op, LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateICmp(_builderRef, op, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateFCmp(LlvmPredicate op, LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateFCmp(_builderRef, op, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateModulo(LlvmValueRef lhs, LlvmValueRef rhs, string name)
    {
        return Llvm.CreateSRem(_builderRef, lhs, rhs, name.ToSbytes());
    }

    public LlvmValueRef CreateIntCast(LlvmValueRef val, LlvmTypeRef destType, string name)
    {
        return Llvm.CreateIntCast(_builderRef, val, destType, name.ToSbytes());
    }

    public LlvmValueRef CreateFloatCast(LlvmValueRef val, LlvmTypeRef destType, string name)
    {
        return Llvm.CreateFPCast(_builderRef, val, destType, name.ToSbytes());
    }

    public void CreateBranch(LlvmBasicBlockRef block)
    {
        Llvm.CreateBranch(_builderRef, block);
    }

    public LlvmValueRef CreateCondBr(LlvmValueRef @if, LlvmBasicBlockRef then, LlvmBasicBlockRef otherwise)
    {
        return Llvm.CreateCondBranch(_builderRef, @if, then, otherwise);
    }

    public LlvmValueRef CreatePoison(LlvmTypeRef type)
    {
        return Llvm.GetPoison(type);
    }

    internal LlvmValueRef CreateSwitch(LlvmValueRef switchOn, LlvmBasicBlockRef defaultBlock, uint numCases)
    {
        return Llvm.CreateSwitch(_builderRef, switchOn, defaultBlock, numCases);
    }

    public LlvmValueRef CreateSelect(LlvmValueRef @if, LlvmValueRef then, LlvmValueRef otherwise)
    {
        return Llvm.CreateSelect(_builderRef, @if, then, otherwise, "select".ToSbytes());
    }

    public LlvmValueRef CreateCall(LlvmTypeRef type, LlvmValueRef fn, LlvmValueRef[] args, string name)
    {
        fixed (LlvmValueRef* argsPtr = args)
        {
            return Llvm.CreateCall(_builderRef, type, fn, argsPtr, (uint)args.Length, name.ToSbytes());
        }
    }

    public LlvmValueRef CreateStructGEP(LlvmTypeRef elementType, LlvmValueRef ptr, uint idx, string name)
    {
        return Llvm.CreateStructGep(_builderRef, elementType, ptr, idx, name.ToSbytes());
    }

    public LlvmValueRef CreateExtractValue(LlvmValueRef aggregate, uint idx, string name)
    {
        return Llvm.CreateExtractValue(_builderRef, aggregate, idx, name.ToSbytes());
    }

    public LlvmValueRef CreateGlobalStringPtr(string str, string name, out int bytesLength)
    {
        return Llvm.CreateGlobalStringPtr(_builderRef, str.ToSbytes(out bytesLength), name.ToSbytes());
    }

    public void EmitLocation(CodeLocation location, LlvmMetadataRef? scope)
    {
        if (!_debugSymbols)
        {
            return;
        }

        if(scope == null)
        {
            return;
        }

        Llvm.SetCurrentDebugLocation(_builderRef, scope.Value, (uint)location.LineNumber, 0);
    }

    public void ClearLocation()
    {
        if (!_debugSymbols)
        {
            return;
        }

        Llvm.ClearDebugLocation(_builderRef);
    }

    public LlvmMetadataRef? CreateDiFunction(
        string name,
        CodeLocation location,
        LlvmMetadataRef[] argTypes,
        bool isExtern)
    {
        if (!_debugSymbols)
        {
            return null;
        }

        sbyte[] empty = new[] { (sbyte)0 };
        fixed (sbyte* emptyPtr = empty) {

            fixed (LlvmMetadataRef* argTypesPtr = argTypes)
            {
                var fileRef = _fileRefRepo.Get(location.File, _diBuilderRef);

                LlvmMetadataRef subroutineType = Llvm.DiBuilderCreateSubroutineType(
                    _diBuilderRef,
                    argTypesPtr,
                    (uint)argTypes.Length,
                    LlvmDIFlags.LLVMDIFlagPublic);

                return Llvm.DiBuilderCreateFunction(
                    _diBuilderRef,
                    CompileUnitRef,
                    name.ToSbytes(),
                    name.ToSbytes(),
                    fileRef,
                    (uint)location.LineNumber,
                    subroutineType,
                    LlvmDIFlags.LLVMDIFlagPublic,
                    !isExtern);
            }
        }
    }

    public LlvmMetadataRef? CreateDiEnumerator(string name, long value)
    {
        if (!_debugSymbols)
        {
            return null;
        }

        return Llvm.DiBuilderCreateEnumerator(_diBuilderRef, name.ToSbytes(), value);
    }

    public LlvmMetadataRef? CreateDiEnumerationType(string name, CodeLocation location, uint sizeInBits, LlvmMetadataRef underlyingType, LlvmMetadataRef[] enumerators)
    {
        if (!_debugSymbols)
        {
            return null;
        }

        fixed (LlvmMetadataRef* enumeratorsPtr = enumerators)
        {
            return Llvm.DiBuilderCreateEnumerationType(
                _diBuilderRef,
                CompileUnitRef,
                name.ToSbytes(),
                _fileRefRepo.Get(location.File, _diBuilderRef),
                (uint)location.LineNumber,
                sizeInBits,
                0,
                enumeratorsPtr,
                (uint)enumerators.Length,
                underlyingType);
        }
    }

    public LlvmMetadataRef? CreateDiStruct(string name, CodeLocation location, uint sizeInBits, LlvmMetadataRef[] fields)
    {
        if (!_debugSymbols)
        {
            return null;
        }

        fixed (LlvmMetadataRef* fieldsPtr = fields)
        {
            return Llvm.DiBuilderCreateStructType(
                _diBuilderRef,
                CompileUnitRef,
                name.ToSbytes(),
                _fileRefRepo.Get(location.File, _diBuilderRef),
                (uint)location.LineNumber,
                sizeInBits,
                0,
                LlvmDIFlags.LLVMDIFlagTypePassByValue,
                new LlvmMetadataRef { Ref = nint.Zero },
                fieldsPtr,
                (uint)fields.Length,
                1);
        }
    }

    public LlvmMetadataRef? CreateDiUnion(string name, CodeLocation location, uint sizeInBits, LlvmMetadataRef[] fields)
    {
        if (!_debugSymbols)
        {
            return null;
        }

        fixed (LlvmMetadataRef* fieldsPtr = fields)
        {
            return Llvm.DiBuilderCreateUnionType(
                _diBuilderRef,
                CompileUnitRef,
                name.ToSbytes(),
                _fileRefRepo.Get(location.File, _diBuilderRef),
                (uint)location.LineNumber,
                sizeInBits,
                0,
                LlvmDIFlags.LLVMDIFlagTypePassByValue,
                fieldsPtr,
                (uint)fields.Length,
                1);
        }
    }

    public LlvmMetadataRef? CreateDiMemberType(
        LlvmMetadataRef? scope,
        string name,
        CodeLocation location,
        uint sizeInBits,
        uint offsetInBits,
        LlvmMetadataRef baseType)
    {
        if (!_debugSymbols)
        {
            return null;
        }

        return Llvm.DiBuilderCreateMemberType(
            _diBuilderRef,
            new LlvmMetadataRef { Ref = nint.Zero },
            name.ToSbytes(),
            _fileRefRepo.Get(location.File, _diBuilderRef),
            (uint)location.LineNumber,
            sizeInBits,
            0,
            offsetInBits,
            LlvmDIFlags.LLVMDIFlagPublic,
            baseType);
    }

    public LlvmMetadataRef? CreateDiScope(LlvmMetadataRef? parentScope, CodeLocation location)
    {
        if (!_debugSymbols || parentScope == null)
        {
            return null;
        }

        return Llvm.DiBuilderCreateLexicalBlock(
            _diBuilderRef,
            parentScope.Value,
            _fileRefRepo.Get(location.File, _diBuilderRef),
            (uint)location.LineNumber,
            0);
    }

    public LlvmMetadataRef? CreateDiVariable(
        LlvmMetadataRef? scope,
        string name,
        CodeLocation location,
        LlvmMetadataRef? type)
    {
        if (!_debugSymbols || scope == null || type == null)
        {
            return null;
        }

        LlvmMetadataRef? file = _fileRefRepo.Get(location.File, _diBuilderRef);
        if(file == null)
        {
            return null;
        }

        return Llvm.DiBuilderCreateAutoVariable(
            _diBuilderRef,
            scope.Value,
            name.ToSbytes(),
            file.Value,
            (uint)location.LineNumber,
            type.Value);
    }

    public void InsertDeclare(
        LlvmMetadataRef? scope,
        CodeLocation location,
        LlvmValueRef valuePtr,
        LlvmMetadataRef variableInfo,
        LlvmBasicBlockRef bb)
    {
        if (!_debugSymbols || scope == null)
        {
            return;
        }

        Llvm.InsertDeclareAtEnd(
            _diBuilderRef,
            valuePtr,
            variableInfo,
            Llvm.DiBuilderCreateExpression(_diBuilderRef),
            scope.Value,
            (uint)location.LineNumber,
            0,
            bb);
    }

    internal LlvmValueRef CreateIntToPtr(LlvmValueRef llvmRef, LlvmTypeRef llvmType, string name)
    {
        return Llvm.CreateIntToPtr(_builderRef, llvmRef, llvmType, name.ToSbytes());
    }

    internal LlvmValueRef CreatePointerCast(LlvmValueRef llvmRef, LlvmTypeRef typeRef, string label)
    {
        return Llvm.CreatePointerCast(_builderRef, llvmRef, typeRef, label.ToSbytes());
    }

    internal unsafe LlvmValueRef CreateGep(LlvmValueRef start, LlvmValueRef offset, LlvmTypeRef type, string name)
    {
        return Llvm.CreateGep(_builderRef, type, start, offset, name.ToSbytes());
    }

    internal LlvmValueRef PtrToInt(LlvmValueRef llvmRef, LlvmTypeRef llvmType)
    {
        return Llvm.CreatePtrToInt(_builderRef, llvmRef, llvmType, "ptrtoint".ToSbytes());
    }

    internal LlvmValueRef CreatePhi(LlvmTypeRef type, string label)
    {
        return Llvm.CreatePhi(_builderRef, type, label.ToSbytes());
    }

    public LlvmValueRef CreateBitwiseAnd(LlvmValueRef val1, LlvmValueRef val2)
    {
        return Llvm.CreateAnd(_builderRef, val1, val2, "and".ToSbytes());
    }

    public LlvmValueRef CreateBitwiseOr(LlvmValueRef val1, LlvmValueRef val2)
    {
        return Llvm.CreateOr(_builderRef, val1, val2, "or".ToSbytes());
    }

    public LlvmValueRef CreateBitwiseXor(LlvmValueRef val1, LlvmValueRef val2)
    {
        return Llvm.CreateXor(_builderRef, val1, val2, "xor".ToSbytes());
    }

    public LlvmValueRef CreateBitwiseNot(LlvmValueRef val)
    {
        return Llvm.CreateNot(_builderRef, val, "not".ToSbytes());
    }

    public LlvmValueRef CreateShiftLeft(LlvmValueRef val1, LlvmValueRef val2)
    {
        return Llvm.CreateShiftLeft(_builderRef, val1, val2, "shl".ToSbytes());
    }

    public LlvmValueRef CreateShiftRight(LlvmValueRef val1, LlvmValueRef val2)
    {
        return Llvm.CreateShiftRight(_builderRef, val1, val2, "shr".ToSbytes());
    }
}
