using Raptor.Compilation.Meta;
using System.Runtime.InteropServices;

namespace Raptor.Compilation.LlvmWrappers.CLayer;

public class Llvm
{
    #region Common
    // No extension, so the runtime probes for the platform's naming: Raptor.Llvm.dll on Windows, libRaptor.Llvm.so on Linux
    private const string Dll = "Raptor.Llvm";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmPrintValue", ExactSpelling = true)]
    public static unsafe extern void PrintValue(LlvmValueRef val);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetConstantType", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef GetConstantType(LlvmValueRef val);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmPrintType", ExactSpelling = true)]
    public static unsafe extern void PrintType(LlvmValueRef val);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmContextCreate", ExactSpelling = true)]
    public static unsafe extern LlvmContextRef ContextCreate();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmModuleCreateWithNameInContext", ExactSpelling = true)]
    public static unsafe extern LlvmModuleRef ModuleCreateWithNameInContext(sbyte* name, LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmAddModuleFlag", ExactSpelling = true)]
    public static unsafe extern void AddModuleFlag(LlvmModuleRef module, LlvmModuleFlagBehavior flagBehaviour, sbyte* key, uint val);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetModuleName", ExactSpelling = true)]
    public static unsafe extern sbyte* GetModuleName(LlvmModuleRef module);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmValidateModule", ExactSpelling = true)]
    public static unsafe extern void ValidateModule(LlvmModuleRef module);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmPrintModuleToFile", ExactSpelling = true)]
    public static unsafe extern void PrintModuleToFile(LlvmModuleRef module, sbyte* fileName);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetModuleDataLayout", ExactSpelling = true)]
    public static unsafe extern LlvmDataLayoutRef GetModuleDataLayout(LlvmModuleRef module);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetModuleDataLayout", ExactSpelling = true)]
    public static unsafe extern void SetModuleDataLayout(LlvmModuleRef module, LlvmDataLayoutRef dataLayout);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmAddGlobal", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef AddGlobal(LlvmModuleRef module, LlvmTypeRef type, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetInitializer", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef SetInitializer(LlvmValueRef glob, LlvmValueRef initVal);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstInt", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstInt(LlvmTypeRef type, ulong val, bool signed);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstFloat", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstFloat(LlvmTypeRef type, float val);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetName", ExactSpelling = true)]
    public static unsafe extern void SetName(LlvmValueRef val, sbyte* name);

    #endregion

    #region Targets

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetTargetFromTriple", ExactSpelling = true)]
    public static unsafe extern void GetTargetFromTriple(sbyte* triple, LlvmTargetRef* target);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetTarget", ExactSpelling = true)]
    public static unsafe extern void SetTarget(LlvmModuleRef module, sbyte* triple);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateTargetMachine", ExactSpelling = true)]
    public static unsafe extern LlvmTargetMachineRef CreateTargetMachine(
        LlvmTargetRef target,
        sbyte* triple,
        sbyte* cpu,
        sbyte* features,
        LlvmCodeGenOptLevel optLevel,
        LlvmRelocMode relocMode,
        LlvmCodeModel codeModel);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateTargetDataLayout", ExactSpelling = true)]
    public static unsafe extern LlvmDataLayoutRef CreateTargetDataLayout(LlvmTargetMachineRef targetMachine);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmRunOptimisationPasses", ExactSpelling = true)]
    public static unsafe extern void RunOptimisationPasses(LlvmModuleRef module, LlvmTargetMachineRef targetMachine, int optLevel);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmTargetMachineEmitToFile", ExactSpelling = true)]
    public static unsafe extern LlvmDataLayoutRef TargetMachineEmitToFile(LlvmTargetMachineRef targetMachine, LlvmModuleRef module, sbyte* file);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmInitTargets", ExactSpelling = true)]
    public static unsafe extern void LlvmInitTargets();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmLoadLibraryPermanently", ExactSpelling = true)]
    public static unsafe extern void LoadLibraryPermanently(sbyte* fileName);

    #endregion

    #region Types

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmAbiSizeOfType", ExactSpelling = true)]
    public static unsafe extern ulong AbiSizeOfType(LlvmDataLayoutRef dataLayout, LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmOffsetOfElementInBits", ExactSpelling = true)]
    public static unsafe extern ulong OffsetOfElementInBits(LlvmDataLayoutRef dataLayout, LlvmTypeRef structType, uint elementIdx);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmVoidType", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef VoidType(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmInt1Type", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef Int1Type(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmInt8Type", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef Int8Type(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmInt16Type", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef Int16Type(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmInt32Type", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef Int32Type(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmInt64Type", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef Int64Type(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmFloat32Type", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef Float32Type(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmFloat64Type", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef Float64Type(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetPoison", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef GetPoison(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmArrayType", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef ArrayType(LlvmTypeRef type, uint length);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstArray", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstArray(LlvmTypeRef arrayType, LlvmValueRef* elements, uint elementsLength);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstArrayZero", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstArrayZero(LlvmTypeRef arrayType);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstNull", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstNull(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmStructCreateNamed", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef StructCreateNamed(LlvmContextRef context, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmStructCreateAnonymous", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef LlvmStructCreateAnonymous(LlvmContextRef context, LlvmTypeRef* elements, uint elementsLength);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstNamedStruct", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstNamedStruct(LlvmTypeRef type, LlvmValueRef* elements, uint elementsLength);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstAnonymousStruct", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstAnonymousStruct(LlvmValueRef* elements, uint elementsLength, bool packed);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmStructSetBody", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef StructSetBody(LlvmTypeRef structType, LlvmTypeRef* elementTypes, uint elementTypesLength, bool packed);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmStructGetName", ExactSpelling = true)]
    public static unsafe extern sbyte* StructGetName(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmStructElementTypesCount", ExactSpelling = true)]
    public static unsafe extern uint StructElementTypesCount(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetStructElementTypes", ExactSpelling = true)]
    public static unsafe extern void GetStructElementTypes(LlvmTypeRef type, LlvmTypeRef* result);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetTypeId", ExactSpelling = true)]
    public static unsafe extern LlvmTypeId GetTypeId(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmIsInteger", ExactSpelling = true)]
    public static unsafe extern bool IsInteger(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmIsFloat", ExactSpelling = true)]
    public static unsafe extern bool IsFloat(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmPointerType", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef PointerType(LlvmTypeRef type, uint addressSpace);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDefaultValue", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef DefaultValue(LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmFunctionType", ExactSpelling = true)]
    public static unsafe extern LlvmTypeRef FunctionType(LlvmTypeRef returnType, LlvmTypeRef* paramTypes, uint paramCount, bool isVarArg);

    #endregion

    #region Functions

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmAddFunction", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef AddFunction(LlvmModuleRef module, sbyte* name, LlvmTypeRef functionType);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetParamCount", ExactSpelling = true)]
    public static unsafe extern uint GetParamCount(LlvmValueRef func);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetParams", ExactSpelling = true)]
    public static unsafe extern void GetParams(LlvmValueRef func, LlvmValueRef* results);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetLinkage", ExactSpelling = true)]
    public static unsafe extern void SetLinkage(LlvmValueRef func, LlvmLinkage linkage);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetVisibility", ExactSpelling = true)]
    public static unsafe extern void SetVisibility(LlvmValueRef func, LlvmVisibility visibility);

    #endregion

    #region Builder

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateBuilder", ExactSpelling = true)]
    public static unsafe extern LlvmBuilderRef CreateBuilder(LlvmContextRef context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateBasicBlock", ExactSpelling = true)]
    public static unsafe extern LlvmBasicBlockRef CreateBasicBlock(sbyte* name, LlvmValueRef func);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetBasicBlockParent", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef GetBasicBlockParent(LlvmBasicBlockRef bb);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmGetInsertPoint", ExactSpelling = true)]
    public static unsafe extern LlvmBasicBlockRef GetInsertPoint(LlvmBuilderRef builder);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetInsertPoint", ExactSpelling = true)]
    public static unsafe extern void SetInsertPoint(LlvmBuilderRef builder, LlvmBasicBlockRef bb);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateAdd", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateAdd(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateNegate", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateNegate(LlvmBuilderRef builder, LlvmValueRef value, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateFNegate", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateFNegate(LlvmBuilderRef builder, LlvmValueRef value, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateFAdd", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateFAdd(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateSub", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateSub(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateFSub", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateFSub(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateMul", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateMul(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateFMul", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateFMul(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateSDiv", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateSDiv(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateFDiv", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateFDiv(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateSRem", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateSRem(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateAnd", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateAnd(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateOr", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateOr(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateXor", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateXor(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateNot", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateNot(LlvmBuilderRef builder, LlvmValueRef val, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateShiftLeft", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateShiftLeft(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateShiftRight", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateShiftRight(LlvmBuilderRef builder, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateRetVoid", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateRetVoid(LlvmBuilderRef builder);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateRet", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateRet(LlvmBuilderRef builder, LlvmValueRef toReturn);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateAlloca", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateAlloca(LlvmBuilderRef builder, LlvmTypeRef type, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateLoad", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateLoad(LlvmBuilderRef builder, LlvmTypeRef type, LlvmValueRef toLoad, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateStore", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateStore(LlvmBuilderRef builder, LlvmValueRef val, LlvmValueRef ptr);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateBranch", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateBranch(LlvmBuilderRef builder, LlvmBasicBlockRef bb);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateCondBranch", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateCondBranch(
        LlvmBuilderRef builder,
        LlvmValueRef cond,
        LlvmBasicBlockRef trueBlock,
        LlvmBasicBlockRef falseBlock);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateGep", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateGep(
        LlvmBuilderRef builder,
        LlvmTypeRef type,
        LlvmValueRef ptr,
        LlvmValueRef offsetPtr,
        sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateStructGep", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateStructGep(
        LlvmBuilderRef builder,
        LlvmTypeRef type,
        LlvmValueRef ptr,
        uint index,
        sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateExtractValue", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateExtractValue(
        LlvmBuilderRef builder,
        LlvmValueRef aggregate,
        uint index,
        sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreatePointerCast", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreatePointerCast(LlvmBuilderRef builder, LlvmValueRef val, LlvmTypeRef destType, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreatePtrToInt", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreatePtrToInt(LlvmBuilderRef builder, LlvmValueRef val, LlvmTypeRef destType, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateIntToPtr", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateIntToPtr(LlvmBuilderRef builder, LlvmValueRef val, LlvmTypeRef destType, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateSelect", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateSelect(LlvmBuilderRef builder, LlvmValueRef cond, LlvmValueRef then, LlvmValueRef otherwise, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreatePhi", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreatePhi(LlvmBuilderRef builder, LlvmTypeRef type, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmAddIncoming", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef AddIncoming(LlvmValueRef phi, LlvmValueRef val, LlvmBasicBlockRef bb);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateSwitch", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateSwitch(LlvmBuilderRef builder, LlvmValueRef val, LlvmBasicBlockRef defaultBlock, uint numberOfCases);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmAddCase", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef AddCase(LlvmValueRef switchExpr, LlvmValueRef cond, LlvmBasicBlockRef defaultBlock);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateIntCast", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateIntCast(LlvmBuilderRef builder, LlvmValueRef val, LlvmTypeRef type, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateFPCast", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateFPCast(LlvmBuilderRef builder, LlvmValueRef val, LlvmTypeRef type, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmConstBitCast", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef ConstBitCast(LlvmValueRef val, LlvmTypeRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateICmp", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateICmp(LlvmBuilderRef builder, LlvmPredicate predicate, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateFCmp", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateFCmp(LlvmBuilderRef builder, LlvmPredicate predicate, LlvmValueRef lhs, LlvmValueRef rhs, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateCall", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateCall(LlvmBuilderRef builder, LlvmTypeRef type, LlvmValueRef func, LlvmValueRef* args, uint argsLength, sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateGlobalStringPtr", ExactSpelling = true)]
    public static unsafe extern LlvmValueRef CreateGlobalStringPtr(LlvmBuilderRef builder, sbyte* str, sbyte* name);

    #endregion

    #region DiBuilder

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmCreateDiBuilder", ExactSpelling = true)]
    public static unsafe extern LlvmDiBuilderRef CreateDiBuilder(LlvmModuleRef module);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateBasicType", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateBasicType(
        LlvmDiBuilderRef diBuilder,
        sbyte* name,
        ulong sizeInBits,
        uint encoding,
        LlvmDIFlags flags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateFile", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateFile(LlvmDiBuilderRef diBuilder, sbyte* fileName, sbyte* directory);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderFinalize", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderFinalize(LlvmDiBuilderRef diBuilder);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateExpression", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateExpression(LlvmDiBuilderRef diBuilder);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiTypeGetSizeInBits", ExactSpelling = true)]
    public static unsafe extern ulong DiTypeGetSizeInBits(LlvmMetadataRef diType);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetSubprogram", ExactSpelling = true)]
    public static unsafe extern void SetSubprogram(LlvmValueRef func, LlvmMetadataRef subprogram);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmSetCurrentDebugLocation", ExactSpelling = true)]
    public static unsafe extern void SetCurrentDebugLocation(LlvmBuilderRef builder, LlvmMetadataRef scope, uint line, uint column);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmClearDebugLocation", ExactSpelling = true)]
    public static unsafe extern void ClearDebugLocation(LlvmBuilderRef builder);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmInsertDeclareAtEnd", ExactSpelling = true)]
    public static unsafe extern void InsertDeclareAtEnd(
        LlvmDiBuilderRef diBuilder,
        LlvmValueRef value,
        LlvmMetadataRef varInfo,
        LlvmMetadataRef expr,
        LlvmMetadataRef scope,
        uint line,
        uint column,
        LlvmBasicBlockRef bb);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreatePointerType", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreatePointerType(
        LlvmDiBuilderRef builder,
        LlvmMetadataRef pointeeType,
        ulong sizeInBits,
        uint alignInBits,
        sbyte* name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateLexicalBlock", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateLexicalBlock(
        LlvmDiBuilderRef builder,
        LlvmMetadataRef scope,
        LlvmMetadataRef file,
        uint line,
        uint col);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateMemberType", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateMemberType(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef scope,
        sbyte* name,
        LlvmMetadataRef file,
        uint line,
        ulong sizeInBits,
        uint alignInBits,
        ulong offsetInBits,
        LlvmDIFlags diFlags,
        LlvmMetadataRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateAutoVariable", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateAutoVariable(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef scope,
        sbyte* name,
        LlvmMetadataRef file,
        uint line,
        LlvmMetadataRef type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateSubroutineType", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateSubroutineType(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef* paramTypes,
        uint paramTypesLength,
        LlvmDIFlags flags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateFunction", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateFunction(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef scope,
        sbyte* name,
        sbyte* linkageName,
        LlvmMetadataRef file,
        uint line,
        LlvmMetadataRef subroutineType,
        LlvmDIFlags flags,
        bool localToUnit);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateForwardDeclaration", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateForwardDeclaration(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef scope,
        sbyte* name,
        LlvmMetadataRef file,
        uint lineNumber,
        uint runTimeLang);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmMetadataReplaceAllUsesWith", ExactSpelling = true)]
    public static unsafe extern void MetadataReplaceAllUsesWith(LlvmMetadataRef tempTarget, LlvmMetadataRef replacement);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateStructType", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateStructType(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef scope,
        sbyte* name,
        LlvmMetadataRef file,
        uint lineNumber,
        ulong sizeInBits,
        uint alignInBits,
        LlvmDIFlags flags,
        LlvmMetadataRef derivedFrom,
        LlvmMetadataRef* elementTypes,
        uint elementTypesLength,
        uint runTimeLang);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateUnionType", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateUnionType(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef scope,
        sbyte* name,
        LlvmMetadataRef file,
        uint lineNumber,
        ulong sizeInBits,
        uint alignInBits,
        LlvmDIFlags flags,
        LlvmMetadataRef* elementTypes,
        uint elementTypesLength,
        uint runTimeLang);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateEnumerator", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateEnumerator(
        LlvmDiBuilderRef diBuilder,
        sbyte* name,
        long value);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateEnumerationType", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateEnumerationType(
        LlvmDiBuilderRef diBuilder,
        LlvmMetadataRef scope,
        sbyte* name,
        LlvmMetadataRef file,
        uint lineNumber,
        ulong sizeInBits,
        uint alignInBits,
        LlvmMetadataRef* elements,
        uint elementsLength,
        LlvmMetadataRef underlyingType);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "LlvmDiBuilderCreateCompileUnit", ExactSpelling = true)]
    public static unsafe extern LlvmMetadataRef DiBuilderCreateCompileUnit(
        LlvmDiBuilderRef diBuilder,
        uint lang,
        LlvmMetadataRef file,
        sbyte* producer,
        bool isOptimised,
        sbyte* flags,
        uint runtimeVersion,
        sbyte* splitName,
        LlvmDWARFEmissionKind kind,
        uint dwoId,
        bool splitDebugInlining,
        bool debugInfoForProfiling,
        sbyte* sysRoot,
        sbyte* sdk);

    #endregion

    #region JIT

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "CreateJitForModule", ExactSpelling = true)]
    public static unsafe extern LlvmExecutionEngineRef CreateJitForModule(LlvmModuleRef module, sbyte** libraries, int librariesCount);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "CallJitGetProject", ExactSpelling = true)]
    public static unsafe extern RaptorProject* CallJitGetProject(
        LlvmExecutionEngineRef executionEngine,
        RaptorCompileFlags* compileFlags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "CallJitOnSuccess", ExactSpelling = true)]
    public static unsafe extern void CallJitOnSuccess(
        LlvmExecutionEngineRef executionEngine,
        RaptorSlice<RaptorBuildLog>* buildLogs,
        RaptorCompileFlags* compileFlags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "CallJitOnFailure", ExactSpelling = true)]
    public static unsafe extern void CallJitOnFailure(
        LlvmExecutionEngineRef executionEngine,
        RaptorSlice<RaptorBuildLog>* buildLogs,
        RaptorCompileFlags* compileFlags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "CallJitAnalysis", ExactSpelling = true)]
    public static unsafe extern void* CallJitAnalysis(
        LlvmExecutionEngineRef executionEngine,
        RaptorSlice<RaptorBuildLog>* buildLogs,
        RaptorCompileFlags* compileFlags,
        TypedAst* typedAst);

    #endregion
}
