#include "pch.h"
#include <iostream>

#include "llvm/IR/LLVMContext.h"
#include "llvm/IR/Module.h"
#include "llvm/IR/IRBuilder.h"
#include "llvm/IR/DIBuilder.h"
#include "llvm/IR/DerivedTypes.h"
#include "llvm/BinaryFormat/Dwarf.h"
#include "llvm/IR/GlobalValue.h"
#include "llvm/MC/TargetRegistry.h"
#include "llvm/Support/TargetSelect.h"
#include "llvm/Support/DynamicLibrary.h"
#include "llvm/ExecutionEngine/ExecutionEngine.h"
#include "llvm-c/Core.h"
#include "llvm/IR/LegacyPassManager.h"
#include "llvm/IR/Verifier.h"
#include "llvm/Passes/PassBuilder.h"

#include "llvm/ExecutionEngine/Orc/ExecutionUtils.h"
#include "llvm/ExecutionEngine/Orc/LLJIT.h"
#include "llvm/ExecutionEngine/Orc/ObjectLinkingLayer.h"
#include "llvm/ExecutionEngine/Orc/RTDyldObjectLinkingLayer.h"
#include "llvm/ExecutionEngine/Orc/ThreadSafeModule.h"
#include "llvm/Bitcode/BitcodeReader.h"
#include "llvm/Bitcode/BitcodeWriter.h"
#include "llvm/Support/raw_ostream.h"
#include "llvm/ExecutionEngine/SectionMemoryManager.h"
#include "llvm/Support/Memory.h"
#include "llvm/Object/ObjectFile.h"
#include <mutex>

using namespace llvm;
using namespace llvm::object;

#if defined(_WIN32)
#define RAPTOR_C_LAYER_API __declspec(dllexport)
#else
#define RAPTOR_C_LAYER_API __attribute__((visibility("default")))
#endif

#if !defined(_WIN32)
#include <mutex>
#include <sys/mman.h>
#include <unistd.h>
#endif

namespace
{
#if defined(_WIN32)
	// RuntimeDyld resolves IMAGE_REL_AMD64_ADDR32NB relative to the lowest section address and requires every target
	// to be at or above it and within 4GB. The default mapper lets the OS place each block independently, which
	// intermittently violates that. This hands out blocks in ascending order from a single reserved region.
	// Only address space is reserved up front; pages are committed as they are handed out.
	class ContiguousMemoryMapper : public SectionMemoryManager::MemoryMapper
	{
	public:
		explicit ContiguousMemoryMapper(size_t reserveSize)
		{
			SYSTEM_INFO info;
			GetSystemInfo(&info);
			pageSize = info.dwPageSize;

			base = static_cast<uint8_t*>(VirtualAlloc(nullptr, reserveSize, MEM_RESERVE, PAGE_NOACCESS));
			size = base ? reserveSize : 0;
		}

		~ContiguousMemoryMapper() override
		{
			if (base)
			{
				VirtualFree(base, 0, MEM_RELEASE);
			}
		}

		sys::MemoryBlock allocateMappedMemory(
			SectionMemoryManager::AllocationPurpose purpose,
			size_t numBytes,
			const sys::MemoryBlock* const nearBlock,
			unsigned flags,
			std::error_code& ec) override
		{
			std::lock_guard<std::mutex> lock(mutex);

			size_t rounded = (numBytes + pageSize - 1) & ~(static_cast<size_t>(pageSize) - 1);

			// Falling back to the OS keeps things working, just without the ordering guarantee.
			if (!base || rounded > size - used)
			{
				return sys::Memory::allocateMappedMemory(numBytes, nearBlock, flags, ec);
			}

			void* address = VirtualAlloc(base + used, rounded, MEM_COMMIT, PAGE_READWRITE);
			if (!address)
			{
				ec = std::error_code(GetLastError(), std::system_category());
				return sys::MemoryBlock();
			}

			used += rounded;
			ec = std::error_code();

			sys::MemoryBlock block(address, rounded);
			if (flags != (sys::Memory::MF_READ | sys::Memory::MF_WRITE))
			{
				ec = sys::Memory::protectMappedMemory(block, flags);
				if (ec)
				{
					return sys::MemoryBlock();
				}
			}

			return block;
		}

		std::error_code protectMappedMemory(const sys::MemoryBlock& block, unsigned flags) override
		{
			return sys::Memory::protectMappedMemory(block, flags);
		}

		std::error_code releaseMappedMemory(sys::MemoryBlock& block) override
		{
			uint8_t* address = static_cast<uint8_t*>(block.base());
			if (base && address >= base && address < base + size)
			{
				if (!VirtualFree(address, block.allocatedSize(), MEM_DECOMMIT))
				{
					return std::error_code(GetLastError(), std::system_category());
				}

				block = sys::MemoryBlock();
				return std::error_code();
			}

			return sys::Memory::releaseMappedMemory(block);
		}

	private:
		std::mutex mutex;
		uint8_t* base = nullptr;
		size_t size = 0;
		size_t used = 0;
		DWORD pageSize = 0;
	};

	// Declared first in the derived class so the mapper outlives the SectionMemoryManager destructor, which releases through it.
	struct MapperHolder
	{
		ContiguousMemoryMapper mapper{ static_cast<size_t>(1) << 30 };
	};

	class ContiguousSectionMemoryManager : private MapperHolder, public SectionMemoryManager
	{
	public:
		ContiguousSectionMemoryManager() : SectionMemoryManager(&mapper) {}
	};
#endif
}

extern "C"
{
	RAPTOR_C_LAYER_API void LlvmPrintValue(Value* val)
	{
		std::string str;
		raw_string_ostream stream(str);
		val->print(stream);
		stream.flush();
		std::cout << "Value: " << str << std::endl;
	}

	RAPTOR_C_LAYER_API void LlvmPrintType(Type* type)
	{
		std::string str;
		raw_string_ostream stream(str);
		type->print(stream);
		stream.flush();
		std::cout << "Type: " << str << std::endl;
	}

	RAPTOR_C_LAYER_API LLVMContext* LlvmContextCreate()
	{
		return new LLVMContext();
	}

	RAPTOR_C_LAYER_API Module* LlvmModuleCreateWithNameInContext(const char* name, LLVMContext* context)
	{
		return new Module(StringRef(name), *context);
	}

	RAPTOR_C_LAYER_API void LlvmAddModuleFlag(Module* module, Module::ModFlagBehavior flagBehaviour, const char* key, uint32_t val)
	{
		module->addModuleFlag(flagBehaviour, key, val);
	}

	RAPTOR_C_LAYER_API const char* LlvmGetModuleName(Module* module)
	{
		return module->getName().data();
	}

	RAPTOR_C_LAYER_API void LlvmValidateModule(Module* module)
	{
		std::string str;
		raw_string_ostream stream(str);
		verifyModule(*module, &stream);
		stream.flush();
		std::cout << str << std::endl;
	}

	RAPTOR_C_LAYER_API void LlvmPrintModuleToFile(Module* module, const char* fileName)
	{
		std::error_code errorCode;
		raw_fd_ostream dest(fileName, errorCode);

		if (errorCode)
		{
			errs() << "Could not open file: " << errorCode.message();
			return;
		}

		module->print(dest, nullptr);
	}

	RAPTOR_C_LAYER_API const DataLayout& LlvmGetModuleDataLayout(Module* module)
	{
		return module->getDataLayout();
	}

	RAPTOR_C_LAYER_API void LlvmSetModuleDataLayout(Module* module, DataLayout* dataLayout)
	{
		module->setDataLayout(*dataLayout);
	}

	RAPTOR_C_LAYER_API void LlvmGetTargetFromTriple(const char* triple, const Target** target)
	{
		std::string err;
		const Target* result = TargetRegistry::lookupTarget(triple, err);

		if (!result)
		{
			errs() << err;
		}

		*target = result;
	}

	RAPTOR_C_LAYER_API void LlvmSetTarget(Module* module, const char* target)
	{
		module->setTargetTriple(StringRef(target));
	}

	RAPTOR_C_LAYER_API TargetMachine* LlvmCreateTargetMachine(
		Target* target,
		const char* triple,
		const char* cpu,
		const char* features,
		CodeGenOptLevel optLevel,
		Reloc::Model relocMode,
		CodeModel::Model codeModel)
	{
		TargetOptions options;
		return target->createTargetMachine(triple, cpu, features, options, relocMode, codeModel, optLevel);
	}

	RAPTOR_C_LAYER_API DataLayout* LlvmCreateTargetDataLayout(TargetMachine* targetMachine)
	{
		return new DataLayout(targetMachine->createDataLayout());
	}

	// Runs the target-independent middle-end pipeline (inlining, SROA, GVN, loop opts, etc.). The target machine's
	// optimisation level only controls the backend, so without this the IR would reach codegen unoptimised.
	RAPTOR_C_LAYER_API void LlvmRunOptimisationPasses(Module* module, TargetMachine* targetMachine, int optLevel)
	{
		if (optLevel <= 0)
		{
			return;
		}

		LoopAnalysisManager loopAnalysisManager;
		FunctionAnalysisManager functionAnalysisManager;
		CGSCCAnalysisManager cgsccAnalysisManager;
		ModuleAnalysisManager moduleAnalysisManager;

		PassBuilder passBuilder(targetMachine);
		passBuilder.registerModuleAnalyses(moduleAnalysisManager);
		passBuilder.registerCGSCCAnalyses(cgsccAnalysisManager);
		passBuilder.registerFunctionAnalyses(functionAnalysisManager);
		passBuilder.registerLoopAnalyses(loopAnalysisManager);
		passBuilder.crossRegisterProxies(
			loopAnalysisManager,
			functionAnalysisManager,
			cgsccAnalysisManager,
			moduleAnalysisManager);

		OptimizationLevel level = OptimizationLevel::O3;
		switch (optLevel)
		{
		case 1:
			level = OptimizationLevel::O1;
			break;
		case 2:
			level = OptimizationLevel::O2;
			break;
		default:
			break;
		}

		ModulePassManager modulePassManager = passBuilder.buildPerModuleDefaultPipeline(level);
		modulePassManager.run(*module, moduleAnalysisManager);
	}

	RAPTOR_C_LAYER_API void LlvmTargetMachineEmitToFile(TargetMachine* targetMachine, Module* module, const char* fileName)
	{
		legacy::PassManager pass;
		auto fileType = CodeGenFileType::ObjectFile;

		std::error_code EC;
		raw_fd_ostream dest(fileName, EC, sys::fs::OF_None);

		if (targetMachine->addPassesToEmitFile(pass, dest, nullptr, fileType))
		{
			errs() << "TargetMachine can't emit a file of this type";
		}

		pass.run(*module);
		dest.flush();
	}

	RAPTOR_C_LAYER_API void LlvmInitTargets()
	{
		InitializeAllTargetInfos();
		InitializeAllTargets();
		InitializeAllTargetMCs();
		InitializeAllAsmParsers();
		InitializeAllAsmPrinters();
		LLVMLinkInMCJIT();
		// TargetRegistry::printRegisteredTargetsForVersion(outs());
	}

	RAPTOR_C_LAYER_API void LlvmLoadLibraryPermanently(const char* fileName)
	{
		sys::DynamicLibrary::LoadLibraryPermanently(fileName);
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstInt(Type* type, uint64_t val, bool isSigned)
	{
		return ConstantInt::get(type, val, isSigned);
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstFloat(Type* type, float val)
	{
		return ConstantFP::get(type, val);
	}

	RAPTOR_C_LAYER_API uint64_t LlvmAbiSizeOfType(DataLayout* dataLayout, Type* type)
	{
		return dataLayout->getTypeAllocSize(type);
	}

	RAPTOR_C_LAYER_API uint64_t LlvmStoreSize(DataLayout* dataLayout, Type* type)
	{
		return dataLayout->getTypeStoreSize(type);
	}

	RAPTOR_C_LAYER_API uint64_t LlvmOffsetOfElementInBits(DataLayout* dataLayout, StructType* structTy, unsigned int elementIdx)
	{
		const StructLayout* layout = dataLayout->getStructLayout(structTy);
		return layout->getElementOffsetInBits(elementIdx);
	}

	RAPTOR_C_LAYER_API Type* LlvmVoidType(LLVMContext* context)
	{
		return Type::getVoidTy(*context);
	}

	RAPTOR_C_LAYER_API Type* LlvmInt1Type(LLVMContext* context)
	{
		return Type::getInt1Ty(*context);
	}

	RAPTOR_C_LAYER_API Type* LlvmInt8Type(LLVMContext* context)
	{
		return Type::getInt8Ty(*context);
	}

	RAPTOR_C_LAYER_API Type* LlvmInt16Type(LLVMContext* context)
	{
		return Type::getInt16Ty(*context);
	}

	RAPTOR_C_LAYER_API Type* LlvmInt32Type(LLVMContext* context)
	{
		return Type::getInt32Ty(*context);
	}

	RAPTOR_C_LAYER_API Type* LlvmInt64Type(LLVMContext* context)
	{
		return Type::getInt64Ty(*context);
	}

	RAPTOR_C_LAYER_API Type* LlvmFloat32Type(LLVMContext* context)
	{
		return Type::getFloatTy(*context);
	}

	RAPTOR_C_LAYER_API Type* LlvmFloat64Type(LLVMContext* context)
	{
		return Type::getDoubleTy(*context);
	}

	RAPTOR_C_LAYER_API PoisonValue* LlvmGetPoison(Type* type)
	{
		return PoisonValue::get(type);
	}

	RAPTOR_C_LAYER_API ArrayType* LlvmArrayType(Type* type, uint32_t length)
	{
		return ArrayType::get(type, length);
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstArray(ArrayType* type, Constant** elements, unsigned int elementsLength)
	{
		SmallVector<Constant*> elementVec;
		for (unsigned int i = 0; i < elementsLength; i++)
		{
			elementVec.push_back(elements[i]);
		}

		return ConstantArray::get(type, ArrayRef(elementVec));
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstArrayZero(ArrayType* type)
	{
		return ConstantAggregateZero::get(type);
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstNull(Type* type)
	{
		return Constant::getNullValue(type);
	}

	RAPTOR_C_LAYER_API StructType* LlvmStructCreateNamed(LLVMContext* context, const char* name)
	{
		return StructType::create(*context, StringRef(name));
	}

	RAPTOR_C_LAYER_API StructType* LlvmStructCreateAnonymous(LLVMContext* context, Type** elements, unsigned int elementsLength)
	{
		std::vector<Type*> vec;
		for (unsigned int i = 0; i < elementsLength; i++)
		{
			vec.push_back(elements[i]);
		}
		return StructType::get(*context, vec);
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstNamedStruct(StructType* type, Constant** elements, unsigned int elementsLength)
	{
		SmallVector<Constant*> elementVec;
		for (unsigned int i = 0; i < elementsLength; i++)
		{
			elementVec.push_back(elements[i]);
		}

		return ConstantStruct::get(type, ArrayRef(elementVec));
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstAnonymousStruct(Constant** elements, unsigned int elementsLength, bool packed)
	{
		SmallVector<Constant*> elementVec;
		for (unsigned int i = 0; i < elementsLength; i++)
		{
			elementVec.push_back(elements[i]);
		}

		return ConstantStruct::getAnon(ArrayRef(elementVec), packed);
	}

	RAPTOR_C_LAYER_API Type* LlvmGetConstantType(Constant* type)
	{
		return type->getType();
	}

	RAPTOR_C_LAYER_API void LlvmStructSetBody(StructType* type, Type** elements, uint32_t elementsCount, bool packed)
	{
		std::vector<Type*> vec;
		for (uint32_t i = 0; i < elementsCount; i++)
		{
			vec.push_back(elements[i]);
		}

		type->setBody(vec, false);
	}

	RAPTOR_C_LAYER_API unsigned int LlvmStructElementTypesCount(Type* type)
	{
		return type->getStructNumElements();
	}

	RAPTOR_C_LAYER_API void LlvmGetStructElementTypes(StructType* type, Type** result)
	{
		unsigned int i = 0;
		for (Type* x : type->elements())
		{
			result[i] = x;
			i++;
		}
	}

	RAPTOR_C_LAYER_API const char* LlvmStructGetName(Type* type)
	{
		return type->getStructName().data();
	}

	RAPTOR_C_LAYER_API bool LlvmIsInteger(Type* type)
	{
		return type->isIntegerTy();
	}

	RAPTOR_C_LAYER_API bool LlvmIsFloat(Type* type)
	{
		return type->is16bitFPTy() || type->isFloatTy() || type->isBFloatTy() || type->isDoubleTy();
	}

	RAPTOR_C_LAYER_API Type::TypeID LlvmGetTypeId(Type* type)
	{
		return type->getTypeID();
	}

	RAPTOR_C_LAYER_API Type* LlvmPointerType(Type* type, unsigned int addressSpace)
	{
		return type->getPointerTo(addressSpace);
	}

	RAPTOR_C_LAYER_API Constant* LlvmDefaultValue(Type* type)
	{
		if(type->isAggregateType())
		{
			return ConstantAggregateZero::get(type);
		}

		// Integers, floats, pointers, etc.
		return Constant::getNullValue(type);
	}

	RAPTOR_C_LAYER_API FunctionType* LlvmFunctionType(Type* returnType, Type** params, unsigned int paramCount, bool isVarArg)
	{
		std::vector<Type*> vec;
		for (unsigned int i = 0; i < paramCount; i++)
		{
			vec.push_back(params[i]);
		}

		return FunctionType::get(returnType, vec, isVarArg);
	}

	RAPTOR_C_LAYER_API Function* LlvmAddFunction(Module* module, const char* name, FunctionType* functionType)
	{
		return Function::Create(functionType, Function::ExternalLinkage, Twine(name), *module);
	}

	RAPTOR_C_LAYER_API uint32_t LlvmGetParamCount(Function* func)
	{
		return func->arg_size();
	}

	RAPTOR_C_LAYER_API void LlvmGetParams(Function* func, Value** result)
	{
		uint32_t i = 0;
		for (Argument& arg : func->args())
		{
			result[i] = &arg;
			i++;
		}
	}

	RAPTOR_C_LAYER_API void LlvmSetLinkage(Function* func, GlobalValue::LinkageTypes linkage)
	{
		func->setLinkage(linkage);
	}

	RAPTOR_C_LAYER_API void LlvmSetVisibility(Function* func, GlobalValue::VisibilityTypes visibility)
	{
		func->setVisibility(visibility);
	}

	RAPTOR_C_LAYER_API IRBuilder<>* LlvmCreateBuilder(LLVMContext* context)
	{
		return new IRBuilder<>(*context);
	}

	RAPTOR_C_LAYER_API BasicBlock* LlvmCreateBasicBlock(const char* name, Function* function)
	{
		return BasicBlock::Create(function->getContext(), Twine(name), function);
	}

	RAPTOR_C_LAYER_API Function* LlvmGetBasicBlockParent(BasicBlock* bb)
	{
		return bb->getParent();
	}

	RAPTOR_C_LAYER_API BasicBlock* LlvmGetInsertPoint(IRBuilder<>* builder)
	{
		return builder->GetInsertBlock();
	}

	RAPTOR_C_LAYER_API void LlvmSetInsertPoint(IRBuilder<>* builder, BasicBlock* bb)
	{
		builder->SetInsertPoint(bb);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateNegate(IRBuilder<>* builder, Value* lhs, const char* name)
	{
		return builder->CreateNeg(lhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateFNegate(IRBuilder<>* builder, Value* lhs, const char* name)
	{
		return builder->CreateFNeg(lhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateAdd(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateAdd(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateFAdd(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateFAdd(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateSub(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateSub(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateFSub(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateFSub(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateMul(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateMul(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateFMul(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateFMul(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateSDiv(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateSDiv(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateFDiv(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateFDiv(lhs, rhs, Twine(name));
	}

	// Modulo
	RAPTOR_C_LAYER_API Value* LlvmCreateSRem(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateSRem(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateAnd(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateAnd(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateOr(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateOr(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateXor(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateXor(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateNot(IRBuilder<>* builder, Value* lhs, const char* name)
	{
		return builder->CreateNot(lhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateShiftLeft(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateShl(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateShiftRight(IRBuilder<>* builder, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateAShr(lhs, rhs, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateRetVoid(IRBuilder<>* builder)
	{
		return builder->CreateRetVoid();
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateRet(IRBuilder<>* builder, Value* returnVal)
	{
		return builder->CreateRet(returnVal);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateAlloca(IRBuilder<>* builder, Type* type, const char* name)
	{
		return builder->CreateAlloca(type, nullptr, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateLoad(IRBuilder<>* builder, Type* loadedType, Value* value, const char* name)
	{
		return builder->CreateLoad(loadedType, value, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateStore(IRBuilder<>* builder, Value* val, Value* ptr)
	{
		return builder->CreateStore(val, ptr);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateBranch(IRBuilder<>* builder, BasicBlock* bb)
	{
		return builder->CreateBr(bb);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateCondBranch(IRBuilder<>* builder, Value* cond, BasicBlock* trueBlock, BasicBlock* falseBlock)
	{
		return builder->CreateCondBr(cond, trueBlock, falseBlock);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateGep(IRBuilder<>* builder, Type* type, Value* ptr, Value* offsetPtr, const char* name)
	{
		std::vector<Value*> vec;
		vec.push_back(offsetPtr);

		return builder->CreateGEP(type, ptr, vec, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateStructGep(IRBuilder<>* builder, Type* type, Value* ptr, uint32_t index, const char* name)
	{
		return builder->CreateStructGEP(type, ptr, index, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateExtractValue(IRBuilder<>* builder, Value* aggregate, uint32_t index, const char* name)
	{
		return builder->CreateExtractValue(aggregate, index, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreatePointerCast(IRBuilder<>* builder, Value* val, Type* destType, const char* name)
	{
		return builder->CreatePointerCast(val, destType, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreatePtrToInt(IRBuilder<>* builder, Value* val, Type* destType, const char* name)
	{
		return builder->CreatePtrToInt(val, destType, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateIntToPtr(IRBuilder<>* builder, Value* val, Type* destType, const char* name)
	{
		return builder->CreateIntToPtr(val, destType, Twine(name));
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateSelect(IRBuilder<>* builder, Value* cond, Value* then, Value* otherwise, const char* name)
	{
		return builder->CreateSelect(cond, then, otherwise, Twine(name));
	}

	RAPTOR_C_LAYER_API PHINode* LlvmCreatePhi(IRBuilder<>* builder, Type* type, const char* name)
	{
		return builder->CreatePHI(type, 0, Twine(name));
	}

	RAPTOR_C_LAYER_API void LlvmAddIncoming(PHINode* phi, Value* val, BasicBlock* bb)
	{
		phi->addIncoming(val, bb);
	}

	RAPTOR_C_LAYER_API SwitchInst* LlvmCreateSwitch(IRBuilder<>* builder, Value* val, BasicBlock* dest, unsigned int numCases)
	{
		return builder->CreateSwitch(val, dest, numCases);
	}

	RAPTOR_C_LAYER_API void LlvmAddCase(SwitchInst* switchExpr, ConstantInt* cond, BasicBlock* bb)
	{
		switchExpr->addCase(cond, bb);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateIntCast(IRBuilder<>* builder, Value* val, Type* type, const char* name)
	{
		return builder->CreateIntCast(val, type, true, name);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateFPCast(IRBuilder<>* builder, Value* val, Type* type, const char* name)
	{
		return builder->CreateFPCast(val, type, name);
	}

	RAPTOR_C_LAYER_API Constant* LlvmConstBitCast(Constant* val, Type* destType)
	{
		return ConstantExpr::getBitCast(val, destType);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateICmp(IRBuilder<>* builder, CmpInst::Predicate predicate, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateICmp(predicate, lhs, rhs, name);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateFCmp(IRBuilder<>* builder, CmpInst::Predicate predicate, Value* lhs, Value* rhs, const char* name)
	{
		return builder->CreateFCmp(predicate, lhs, rhs, name);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateCall(IRBuilder<>* builder, FunctionType* type, Value* func, Value** args, unsigned int argsLength, const char* name)
	{
		std::vector<Value*> vec;
		for (int i = 0; i < argsLength; i++)
		{
			vec.push_back(args[i]);
		}

		return builder->CreateCall(type, func, vec, name);
	}

	RAPTOR_C_LAYER_API Value* LlvmCreateGlobalStringPtr(IRBuilder<>* builder, const char* str, const char* name)
	{
		LLVMBuilderRef ref((LLVMOpaqueBuilder*)builder);
		LLVMOpaqueValue* result = LLVMBuildGlobalStringPtr(ref, str, name);
		return (Value*)result;
	}

	RAPTOR_C_LAYER_API void LlvmSetName(Value* val, const char* name)
	{
		val->setName(name);
	}

	RAPTOR_C_LAYER_API GlobalVariable* LlvmAddGlobal(Module* module, Type* type, const char* name)
	{
		GlobalVariable* glob = new GlobalVariable(type, true, GlobalValue::PrivateLinkage, nullptr, name);
		module->insertGlobalVariable(glob);
		glob->setExternallyInitialized(true);
		return glob;
	}

	RAPTOR_C_LAYER_API void LlvmSetInitializer(GlobalVariable* glob, Constant* val)
	{
		glob->setInitializer(val);
		glob->setExternallyInitialized(false);
	}

	RAPTOR_C_LAYER_API Constant* LlvmGetInitializer(GlobalVariable* glob)
	{
		return glob->getInitializer();
	}

	RAPTOR_C_LAYER_API DIBuilder* LlvmCreateDiBuilder(Module* module)
	{
		return new DIBuilder(*module);
	}

	RAPTOR_C_LAYER_API DIBasicType* LlvmDiBuilderCreateBasicType(
		DIBuilder* diBuilder,
		const char* name,
		uint64_t sizeInBits,
		unsigned int encoding,
		DINode::DIFlags flags)
	{
		return diBuilder->createBasicType(StringRef(name), sizeInBits, encoding, flags);
	}

	RAPTOR_C_LAYER_API DIFile* LlvmDiBuilderCreateFile(DIBuilder* diBuilder, const char* fileName, const char* directory)
	{
		return diBuilder->createFile(StringRef(fileName), StringRef(directory));
	}

	RAPTOR_C_LAYER_API void LlvmDiBuilderFinalize(DIBuilder* diBuilder)
	{
		diBuilder->finalize();
	}

	RAPTOR_C_LAYER_API DIExpression* LlvmDiBuilderCreateExpression(DIBuilder* diBuilder)
	{
		return diBuilder->createExpression();
	}

	RAPTOR_C_LAYER_API uint64_t LlvmDiTypeGetSizeInBits(DIType* diType)
	{
		return diType->getSizeInBits();
	}

	RAPTOR_C_LAYER_API void LlvmSetSubprogram(Function* func, DISubprogram* subprogram)
	{
		func->setSubprogram(subprogram);
	}

	RAPTOR_C_LAYER_API void LlvmSetCurrentDebugLocation(IRBuilder<>* builder, DIScope* scope, unsigned int line, unsigned int column)
	{
		builder->SetCurrentDebugLocation(DILocation::get(scope->getContext(), line, column, scope));
	}

	RAPTOR_C_LAYER_API void LlvmClearDebugLocation(IRBuilder<>* builder)
	{
		builder->SetCurrentDebugLocation(DebugLoc());
	}

	RAPTOR_C_LAYER_API void LlvmInsertDeclareAtEnd(
		DIBuilder* diBuilder,
		Value* value,
		DILocalVariable* varInfo,
		DIExpression* expr,
		DIScope* scope,
		unsigned int line,
		unsigned int column,
		BasicBlock* bb)
	{
		diBuilder->insertDeclare(value, varInfo, expr, DILocation::get(scope->getContext(), line, column, scope), bb);
	}

	RAPTOR_C_LAYER_API DIDerivedType* LlvmDiBuilderCreatePointerType(
		DIBuilder* diBuilder,
		DIType* pointeeType,
		uint64_t sizeInBits,
		uint32_t alignInBits,
		const char* name)
	{
		return diBuilder->createPointerType(pointeeType, sizeInBits, alignInBits, 0, StringRef(name));
	}

	RAPTOR_C_LAYER_API DILexicalBlock* LlvmDiBuilderCreateLexicalBlock(
		DIBuilder* diBuilder,
		DIScope* scope,
		DIFile* file,
		unsigned int line,
		unsigned int col)
	{
		return diBuilder->createLexicalBlock(scope, file, line, col);
	}

	RAPTOR_C_LAYER_API DIDerivedType* LlvmDiBuilderCreateMemberType(
		DIBuilder* diBuilder,
		DIScope* scope,
		const char* name,
		DIFile* file,
		unsigned int line,
		uint64_t sizeInBits,
		uint32_t alignInBits,
		uint64_t offsetInBits,
		DINode::DIFlags diFlags,
		DIType* type)
	{
		return diBuilder->createMemberType(scope, StringRef(name), file, line, sizeInBits, alignInBits, offsetInBits, diFlags, type);
	}

	RAPTOR_C_LAYER_API DILocalVariable* LlvmDiBuilderCreateAutoVariable(
		DIBuilder* diBuilder,
		DIScope* scope,
		const char* name,
		DIFile* file,
		unsigned int line,
		DIType* type)
	{
		return diBuilder->createAutoVariable(scope, StringRef(name), file, line, type);
	}

	RAPTOR_C_LAYER_API DISubroutineType* LlvmDiBuilderCreateSubroutineType(
		DIBuilder* diBuilder,
		DIType** paramTypes,
		unsigned int paramTypesLength,
		DINode::DIFlags flags)
	{
		SmallVector<Metadata*> elementTypes;
		for (unsigned int i = 0; i < paramTypesLength; i++)
		{
			elementTypes.push_back(paramTypes[i]);
		}

		return diBuilder->createSubroutineType(diBuilder->getOrCreateTypeArray(elementTypes), flags);
	}

	RAPTOR_C_LAYER_API DISubprogram* LlvmDiBuilderCreateFunction(
		DIBuilder* diBuilder,
		DIScope* scope,
		const char* name,
		const char* linkageName,
		DIFile* file,
		unsigned int line,
		DISubroutineType* subroutineType,
		DINode::DIFlags flags,
		bool localToUnit)
	{
		return diBuilder->createFunction(
			scope,
			name,
			(const char*)nullptr,
			file,
			line,
			subroutineType,
			line,
			flags,
			DISubprogram::DISPFlags::SPFlagLocalToUnit | DISubprogram::DISPFlags::SPFlagDefinition);
	}

	RAPTOR_C_LAYER_API DICompositeType* LlvmDiBuilderCreateForwardDeclaration(
		DIBuilder* diBuilder,
		DIScope* scope,
		const char* name,
		DIFile* file,
		unsigned int lineNumber,
		unsigned int runTimeLang)
	{
		return diBuilder->createReplaceableCompositeType(
			dwarf::DW_TAG_structure_type,
			name,
			scope,
			file,
			lineNumber,
			runTimeLang,
			0,
			0,
			DINode::FlagFwdDecl,
			name);
	}

	RAPTOR_C_LAYER_API void LlvmMetadataReplaceAllUsesWith(MDNode* tempTarget, Metadata* replacement)
	{
		tempTarget->replaceAllUsesWith(replacement);
		MDNode::deleteTemporary(tempTarget);
	}

	RAPTOR_C_LAYER_API DICompositeType* LlvmDiBuilderCreateStructType(
		DIBuilder* diBuilder,
		DIScope* scope,
		const char* name,
		DIFile* file,
		unsigned int lineNumber,
		uint64_t sizeInBits,
		uint32_t alignInBits,
		DINode::DIFlags flags,
		DIType* derivedFrom,
		DIType** elementTypes,
		unsigned int elementTypesLength,
		unsigned int runTimeLang)
	{
		SmallVector<Metadata*> elementTypesVec;
		for (unsigned int i = 0; i < elementTypesLength; i++)
		{
			elementTypesVec.push_back(elementTypes[i]);
		}

		return diBuilder->createStructType(
			scope,
			name,
			file,
			lineNumber,
			sizeInBits,
			alignInBits,
			flags,
			derivedFrom,
			diBuilder->getOrCreateArray(elementTypesVec),
			runTimeLang,
			nullptr,
			name);
	}

	RAPTOR_C_LAYER_API DICompositeType* LlvmDiBuilderCreateUnionType(
		DIBuilder* diBuilder,
		DIScope* scope,
		const char* name,
		DIFile* file,
		unsigned int lineNumber,
		uint64_t sizeInBits,
		uint32_t alignInBits,
		DINode::DIFlags flags,
		DIType** elementTypes,
		unsigned int elementTypesLength,
		unsigned int runTimeLang)
	{
		SmallVector<Metadata*> elementTypesVec;
		for (unsigned int i = 0; i < elementTypesLength; i++)
		{
			elementTypesVec.push_back(elementTypes[i]);
		}

		return diBuilder->createUnionType(
			scope,
			name,
			file,
			lineNumber,
			sizeInBits,
			alignInBits,
			flags,
			diBuilder->getOrCreateArray(elementTypesVec),
			runTimeLang,
			name);
	}

	RAPTOR_C_LAYER_API DIEnumerator* LlvmDiBuilderCreateEnumerator(
		DIBuilder* diBuilder,
		const char* name,
		int64_t value)
	{
		return diBuilder->createEnumerator(StringRef(name), value, false);
	}

	RAPTOR_C_LAYER_API DICompositeType* LlvmDiBuilderCreateEnumerationType(
		DIBuilder* diBuilder,
		DIScope* scope,
		const char* name,
		DIFile* file,
		unsigned int lineNumber,
		uint64_t sizeInBits,
		uint32_t alignInBits,
		DIEnumerator** elements,
		unsigned int elementsLength,
		DIType* underlyingType)
	{
		SmallVector<Metadata*> elementsVec;
		for (unsigned int i = 0; i < elementsLength; i++)
		{
			elementsVec.push_back(elements[i]);
		}

		return diBuilder->createEnumerationType(
			scope,
			name,
			file,
			lineNumber,
			sizeInBits,
			alignInBits,
			diBuilder->getOrCreateArray(elementsVec),
			underlyingType,
			0,
			name);
	}

	RAPTOR_C_LAYER_API DICompileUnit* LlvmDiBuilderCreateCompileUnit(
		DIBuilder* diBuilder,
		unsigned int lang,
		DIFile* file,
		const char* producer,
		bool isOptimised,
		const char* flags,
		unsigned int runtimeVersion,
		const char* splitName,
		DICompileUnit::DebugEmissionKind kind,
		unsigned int dwoId,
		bool splitDebugInlining,
		bool debugInfoForProfiling,
		const char* sysRoot,
		const char* sdk)
	{
		return diBuilder->createCompileUnit(
			lang,
			file,
			producer,
			isOptimised,
			flags,
			runtimeVersion,
			splitName,
			kind,
			dwoId,
			splitDebugInlining,
			debugInfoForProfiling,
			DICompileUnit::DebugNameTableKind::Default,
			false,
			sysRoot,
			sdk);
	}
	
	struct RaptorJit
	{
		std::unique_ptr<orc::LLJIT> jit;
	};

	static void* LookupJitSymbol(RaptorJit* engine, const char* symbol)
	{
		auto address = engine->jit->lookup(symbol);
		if (!address)
		{
			logAllUnhandledErrors(address.takeError(), errs(), "Couldn't find function: ");
			return nullptr;
		}

		return address->toPtr<void*>();
	}

	RAPTOR_C_LAYER_API RaptorJit* CreateJitForModule(Module* module, const char** libraries, int librariesCount)
	{
		using namespace llvm::orc;

		// The module's context belongs to the caller, so the module is copied into a context the JIT owns
		SmallVector<char, 0> bitcode;
		raw_svector_ostream bitcodeStream(bitcode);
		WriteBitcodeToFile(*module, bitcodeStream);

		auto context = std::make_unique<LLVMContext>();
		Expected<std::unique_ptr<Module>> parsed = parseBitcodeFile(
			MemoryBufferRef(StringRef(bitcode.data(), bitcode.size()), "meta"), *context);

		if (!parsed)
		{
			logAllUnhandledErrors(parsed.takeError(), errs(), "Failed to copy module for JIT: ");
			return nullptr;
		}

		auto targetMachineBuilder = JITTargetMachineBuilder::detectHost();
		if (!targetMachineBuilder)
		{
			logAllUnhandledErrors(targetMachineBuilder.takeError(), errs(), "Failed to detect host: ");
			return nullptr;
		}

		targetMachineBuilder->setRelocationModel(Reloc::PIC_);
		targetMachineBuilder->setCodeModel(CodeModel::Small);
		targetMachineBuilder->setCodeGenOptLevel(CodeGenOptLevel::None);

		auto jit = LLJITBuilder()
			.setJITTargetMachineBuilder(std::move(*targetMachineBuilder))
			.setObjectLinkingLayerCreator([](ExecutionSession& session, const Triple&)
				-> Expected<std::unique_ptr<ObjectLayer>>
				{
#if defined(_WIN32)
					// JITLink can't resolve the linker-provided __ImageBase that COFF relocations need, so Windows
					// stays on RuntimeDyld (as the old MCJIT path did) with the contiguous memory manager.
					auto layer = std::make_unique<RTDyldObjectLinkingLayer>(
						session, []() -> std::unique_ptr<RuntimeDyld::MemoryManager>
						{
							return std::make_unique<ContiguousSectionMemoryManager>();
						});
					layer->setOverrideObjectFlagsWithResponsibilityFlags(true);
					layer->setAutoClaimResponsibilityForObjectSymbols(true);
					return std::move(layer);
#else
					// LLJIT defaults to RuntimeDyld for ELF x86-64, so JITLink is asked for explicitly
					return std::make_unique<ObjectLinkingLayer>(session);
#endif
				})
			.create();

		if (!jit)
		{
			logAllUnhandledErrors(jit.takeError(), errs(), "Failed to create JIT: ");
			return nullptr;
		}

		JITDylib& mainDylib = (*jit)->getMainJITDylib();

		for (int i = 0; i < librariesCount; i++)
		{
			auto library = StaticLibraryDefinitionGenerator::Load((*jit)->getObjLinkingLayer(), libraries[i]);
			if (!library)
			{
				logAllUnhandledErrors(library.takeError(), errs(), "Error loading archive: ");
				return nullptr;
			}

			mainDylib.addGenerator(std::move(*library));
		}

		// Libc and anything else already loaded into this process
		auto process = DynamicLibrarySearchGenerator::GetForCurrentProcess((*jit)->getDataLayout().getGlobalPrefix());
		if (!process)
		{
			logAllUnhandledErrors(process.takeError(), errs(), "Failed to search process symbols: ");
			return nullptr;
		}

		mainDylib.addGenerator(std::move(*process));

		if (Error error = (*jit)->addIRModule(ThreadSafeModule(std::move(*parsed), std::move(context))))
		{
			logAllUnhandledErrors(std::move(error), errs(), "Failed to add module to JIT: ");
			return nullptr;
		}

		if (Error error = (*jit)->initialize(mainDylib))
		{
			logAllUnhandledErrors(std::move(error), errs(), "Failed to initialise JIT: ");
			return nullptr;
		}

		auto* result = new RaptorJit();
		result->jit = std::move(*jit);
		return result;
	}

	RAPTOR_C_LAYER_API void* CallJitGetProject(RaptorJit* engine, void* compileFlags)
	{
		auto func = reinterpret_cast<void* (*)(void*)>(LookupJitSymbol(engine, "!@meta.GetProject"));
		if (!func)
		{
			return nullptr;
		}

		// Has to be a pointer that outlasts the JIT function (i.e. heap allocated).
		// Returning a value fails, presumably due to C++ call semantics doing something odd.
		void* project = func(compileFlags);
		return project;
	}

	static void CallJitWithBuildLogs(RaptorJit* engine, void* buildLogs, void* compileFlags, const char* function)
	{
		auto func = reinterpret_cast<void (*)(void*, void*)>(LookupJitSymbol(engine, function));
		if (!func)
		{
			return;
		}

		func(buildLogs, compileFlags);
	}

	RAPTOR_C_LAYER_API void CallJitOnSuccess(RaptorJit* engine, void* buildLogs, void* compileFlags)
	{
		CallJitWithBuildLogs(engine, buildLogs, compileFlags, "!@meta.OnSuccess");
	}

	RAPTOR_C_LAYER_API void CallJitOnFailure(RaptorJit* engine, void* buildLogs, void* compileFlags)
	{
		CallJitWithBuildLogs(engine, buildLogs, compileFlags, "!@meta.OnFailure");
	}

	RAPTOR_C_LAYER_API void* CallJitAnalysis(RaptorJit* engine, void* buildLogs, void* compileFlags, void* ast)
	{
		auto func = reinterpret_cast<void* (*)(void*, void*, void*)>(LookupJitSymbol(engine, "!@meta.Analyse"));
		if (!func)
		{
			return nullptr;
		}

		return func(buildLogs, compileFlags, ast);
	}
}