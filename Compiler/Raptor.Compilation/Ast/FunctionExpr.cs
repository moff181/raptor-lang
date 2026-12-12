using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Parsing;
using Raptor.Compilation.Variables;

namespace Raptor.Compilation.Ast;

public class FunctionExpr : ITopLevelExpr
{
    private readonly string _name;
    private readonly TypeDescription _returnType;
    private readonly FunctionArgumentDescription[] _args;
    private readonly OptionalFunctionArgumentDescription[] _optionalArgs;

    private readonly AccessModifier _access;
    private readonly bool _unsafe;

    private readonly string? _containingStruct;

    private readonly IExpr[]? _body;

    private readonly BuildState _buildState;
    private readonly bool _forGenericAnalysis;
    private readonly string _sourcePackage;

    private Function? _func;

    public FunctionExpr(
        string name,
        TypeDescription returnType,
        FunctionArgumentDescription[] args,
        OptionalFunctionArgumentDescription[] optionalArgs,
        AccessModifier access,
        bool @unsafe,
        string? containingStruct,
        IExpr[]? body,
        BuildState buildState,
        bool forGenericAnalysis,
        string sourcePackage)
    {
        _name = name;
        _returnType = returnType;
        _args = args;
        _optionalArgs = optionalArgs;
        _access = access;
        _unsafe = @unsafe;
        _containingStruct = containingStruct;
        _body = body;
        _buildState = buildState;
        _forGenericAnalysis = forGenericAnalysis;
        _sourcePackage = sourcePackage;
    }

    public void RegisterTypes(ModuleContext moduleContext, GenericLookup genericLookup)
    { }

    public void ProcessDefinitions(ModuleContext moduleContext, GenericLookup genericLookup)
    {
        TypeRef returnType = _returnType.ToType(moduleContext, genericLookup);

        bool isVarargs = _args.Any(x => x.IsVarargs);
        bool hasExternStyleVarargs = _args.Any(x => x.IsVarargs && x.Name == "...");

        if (isVarargs && _body != null && hasExternStyleVarargs)
        {
            _buildState.Add(LogRepo.InvalidVarargs, "Untyped variadic arguments '...' can only be used on extern functions. Use 'type...' for non-extern functions.");
            return;
        }

        if (isVarargs && _body == null && !hasExternStyleVarargs)
        {
            _buildState.Add(LogRepo.InvalidVarargs, "Typed variadic arguments can only be used on non-extern functions. Use '...' for extern functions.");
            return;
        }

        if(isVarargs && _optionalArgs.Length > 0)
        {
            _buildState.Add(LogRepo.InvalidVarargs, "Variadic arguments cannot be used with optional parameters.");
            return;
        }

        if(_optionalArgs.Length > 0 && _containingStruct != null)
        {
            _buildState.Add(LogRepo.InvalidStructMember, "Struct member functions cannot have optional parameters.");
            return;
        }

        if(_optionalArgs.Length > 0 && _body == null)
        {
            _buildState.Add(LogRepo.InvalidFunctionParameter, "Optional parameters can only be used on non-extern functions.");
            return;
        }

        FunctionArgument[] args;
        if (isVarargs && _body == null)
        {
            args = _args.Where(x => !x.IsVarargs)
                .Select(x => x.ToFunctionArgument(moduleContext, genericLookup)).ToArray();
        }
        else if (isVarargs && _body != null)
        {
            args = _args.Select(x =>
            {
                FunctionArgument fa = x.ToFunctionArgument(moduleContext, genericLookup);
                if (x.IsVarargs)
                {
                    return new FunctionArgument(fa.Name, fa.Type.SliceType());
                }
                return fa;
            }).ToArray();
        }
        else
        {
            args = _args.Select(x => x.ToFunctionArgument(moduleContext, genericLookup)).ToArray();
        }

        OptionalFunctionArgument[] optionalArgs = _optionalArgs
            .Select(x => x.ToOptionalFunctionArgument(moduleContext, genericLookup))
            .ToArray();

        foreach (FunctionArgument arg in args)
        {
            if(arg.Type == moduleContext.Void)
            {
                _buildState.Add(LogRepo.VoidParameter, "Function declaration can not declare void parameters.");
            }
        }

        foreach(OptionalFunctionArgument optionalArg in optionalArgs)
        {
            if (optionalArg.Type == moduleContext.Void)
            {
                _buildState.Add(LogRepo.VoidParameter, "Function declaration can not declare void parameters.");
            }
        }

        if (isVarargs && IsValidOperatorOverload())
        {
            _buildState.Add(LogRepo.InvalidVarargs, "Variadic arguments are not allowed on operator overloads.");
            return;
        }

        if(_containingStruct != null && !IsValidOperatorOverload())
        {
            if(_name.StartsWith("operator"))
            {
                _buildState.Add(LogRepo.InvalidOperatorOverload, $"Invalid operator overload: {_name}.");
                return;
            }

            _buildState.Add(
                LogRepo.InvalidStructMember,
                "Only fields and operator overloads are allowed with structs.");
            return;
        }

        _func = moduleContext.RegisterFunction(
            _name,
            returnType,
            args,
            optionalArgs,
            _body == null ? ExternSource.C : ExternSource.None,
            _buildState,
            _access,
            _unsafe,
            true,
            isVarargs,
            _forGenericAnalysis,
            _sourcePackage);
    }

    public ICodeGen Analyse(AnalysisContext context, bool forStore)
    {
        if (_func == null)
        {
            throw new CompilerException("Function was not set by analysis phase.");
        }

        if(_body == null)
        {
            return new FunctionCodeGen(_func, null, _buildState, _forGenericAnalysis);
        }

        var functionVarInfos = new VariableInfos();
        foreach (FunctionArgumentDescription arg in _args)
        {
            FunctionArgument functionArg = arg.ToFunctionArgument(context.ModuleContext, context.GenericLookup);
            AnalyseArgAndPopulateVarInfo(context, functionVarInfos, arg.Name, functionArg.Type, arg.IsVarargs);
        }

        foreach (OptionalFunctionArgument arg in _func.OptionalArgs)
        {
            AnalyseArgAndPopulateVarInfo(context, functionVarInfos, arg.Name, arg.Type, false);

            // Calculate the default value at least once. I think this might be a bit 
            arg.GetDefaultValue(context, _buildState);
        }

        TypeRef returnType = _returnType.ToType(context.ModuleContext, context.GenericLookup);

        if(returnType.Mut)
        {
            _buildState.Add(LogRepo.InvalidMut, $"Return type can not be declared as mut.");
        }

        ICodeGen[] codeGen = BlockUtility.AnalyseBlock(
            _body,
            new AnalysisContext(
                context.ModuleContext,
                functionVarInfos,
                UnsafeFlag.None,
                context.GenericLookup,
                returnType,
                context.Loop,
                context.UnsafeExtern,
                context.Reflection,
                context.Platform),
            _buildState);

        if(returnType != context.Primitives.Void && !codeGen.Any(x => x.Branches(context.Primitives)))
        {
            _buildState.Add(
                LogRepo.MissingReturn,
                $"Not all paths of function '{_name}' return a value. Expected return type of '{returnType.DisplayString()}'.");
        }

        if (_access == AccessModifier.Export)
        {
            TypeRef returnTypeBase = returnType.BaseType();
            Struct? returnTypeStruct = context.ModuleContext.GetStruct(returnTypeBase);
            if(returnTypeStruct != null && !returnTypeStruct.Export)
            {
                _buildState.Add(
                    LogRepo.ExportedFunctionRequiresExportedTypes,
                    $"Can not export function '{_name}' as the return type '{returnTypeStruct.Name}' is not exported.");
            }
        }

        if (IsValidOperatorOverload())
        {
            AnalyseOperatorOverload(context.ModuleContext, context.GenericLookup);
        }

        return new FunctionCodeGen(
            _func,
            codeGen,
            _buildState,
            _forGenericAnalysis);
    }

    private void AnalyseArgAndPopulateVarInfo(
        AnalysisContext context,
        VariableInfos functionVarInfos,
        string argName,
        TypeRef argType,
        bool isVarArgs)
    {
        if (isVarArgs)
        {
            argType = argType.SliceType();
        }

        if (argType.Mut)
        {
            _buildState.Add(
                LogRepo.InvalidMut,
                $"'{argName}' was declared as mut, but this is not allowed for function paremeters.");
        }

        functionVarInfos.Add(
            argName,
            new VariableInfo(argName, argType, context.ModuleContext.ModuleName(), context.ModuleRegistry, context.UnsafeFlag)
                .MarkInitialised(),
            _buildState);

        if (_access == AccessModifier.Export)
        {
            TypeRef argBase = argType.BaseType();
            Struct? argStruct = context.ModuleContext.GetStruct(argBase);
            if (argStruct != null && !argStruct.Export)
            {
                _buildState.Add(
                    LogRepo.ExportedFunctionRequiresExportedTypes,
                    $"Can not export function '{_name}' as the type for the argument '{argStruct.Name}' is not exported.");
            }
        }
    }

    public FunctionExpr CloneForGeneric(
        string? newStructName,
        bool forGenericAnalysis,
        bool containingStructExport,
        string sourcePackage)
    {
        AccessModifier access = containingStructExport ? AccessModifier.Export : _access;
        if (access == AccessModifier.Export && !containingStructExport)
        {
            access = AccessModifier.Public;
        }

        return new FunctionExpr(
            _name,
            _returnType,
            _args.Select(x => new FunctionArgumentDescription(x.Name, x.Type, x.IsVarargs)).ToArray(),
            _optionalArgs.Select(x => new OptionalFunctionArgumentDescription(x.Name, x.Type, x.DefaultValue)).ToArray(),
            access,
            _unsafe,
            _containingStruct != null ? newStructName : null,
            _body,
            _buildState,
            forGenericAnalysis,
            sourcePackage);
    }

    private void AnalyseOperatorOverload(ModuleContext moduleContext, GenericLookup genericLookup)
    {
        bool isIndex = _name == $"operator{Tokens.EmptyIndex}";

        if (isIndex && _args.Length != 4)
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "operator[] must have 3 arguments.");
            return;
        }
        else if (!isIndex && _args.Length != 3)
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "Operator overloads must have 2 arguments.");
            return;
        }

        if(_containingStruct == null)
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "Operator overloads must be defined within structs.");
            return;
        }

        Struct? containingStruct = moduleContext.GetStruct(_containingStruct, null, _buildState, genericLookup.SourcePackage);
        if(containingStruct == null)
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "Operator overloads defined inside unknown struct.");
            return;
        }

        TypeRef lhsType = _args[1].Type.ToType(moduleContext, genericLookup);
        TypeRef rhsType = _args[2].Type.ToType(moduleContext, genericLookup);

        TypeRef lhsBaseType = lhsType.BaseType();
        TypeRef rhsBaseType = rhsType.BaseType();

        if (containingStruct.Type != lhsBaseType)
        {
            _buildState.Add(
                LogRepo.InvalidOperatorOverload,
                "The first argument of an operator overload must be the same type as the containing struct.");
            return;
        }

        Struct? lhsStruct = containingStruct;
        Struct? rhsStruct = moduleContext.GetStruct(rhsBaseType);

        if(lhsStruct == null && rhsStruct == null)
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "Can not define an operator overload where both types are primitives.");
            return;
        }

        if((lhsStruct != null && lhsType.PointerLevel() != 1) || (rhsStruct != null && rhsType.PointerLevel() != 1))
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "Types must be passed by pointer to operator overloads.");
            return;
        }

        if(lhsType.DereferenceType()?.Mut == true || rhsType.DereferenceType()?.Mut == true)
        {
            if (!isIndex || rhsType.DereferenceType()?.Mut == true)
            {
                _buildState.Add(LogRepo.InvalidOperatorOverload, "Mutability is not allowed in operator overload arguments.");
                return;
            }
        }

        TypeRef returnType = _returnType.ToType(moduleContext, genericLookup);
        if(returnType == moduleContext.Void)
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "Operator overload can not return void.");
            return;
        }

        if (returnType.IsPointer() && _name != $"operator{Tokens.EmptyIndex}")
        {
            _buildState.Add(LogRepo.InvalidOperatorOverload, "Operator overload can not return a pointer.");
            return;
        }

        if (_name == $"operator{Tokens.EqualsCheck}")
        {
            if (returnType != moduleContext.Bool)
            {
                _buildState.Add(LogRepo.InvalidOperatorOverload, "Operator overload for '==' must return bool.");
                return;
            }

            if(lhsBaseType != rhsBaseType)
            {
                _buildState.Add(LogRepo.InvalidOperatorOverload, "Operator overload for '==' must take in arguments of the same type.");
                return;
            }
        }

        if(isIndex)
        {
            if(!returnType.IsPointer())
            {
                _buildState.Add(LogRepo.InvalidOperatorOverload, "Return type of operator[] must be a pointer.");
                return;
            }

            TypeRef forStore = _args[3].Type.ToType(moduleContext, genericLookup);
            if(forStore != moduleContext.Bool)
            {
                _buildState.Add(
                    LogRepo.InvalidOperatorOverload,
                    "Third argument to operator[] must be a boolean indicating whether this is to be stored into.");
                return;
            }
        }
    }

    private bool IsValidOperatorOverload()
    {
        return _name == $"operator{(int)'+'}"
            || _name == $"operator{(int)'-'}"
            || _name == $"operator{(int)'*'}"
            || _name == $"operator{(int)'/'}"
            || _name == $"operator{Tokens.EqualsCheck}"
            || _name == $"operator{Tokens.EmptyIndex}";
    }
}
