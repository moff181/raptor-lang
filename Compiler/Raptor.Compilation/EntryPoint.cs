using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Modules;

namespace Raptor.Compilation;

public static class EntryPoint
{
    public static void GenerateEntryPoint(
        LlvmInfo llvmInfo,
        BuildState buildState,
        IrBuilder builder,
        CompileOptions compileOptions,
        string moduleName,
        string entryPointName,
        string toCallName,
        TypeRef expectedReturnType,
        TypeRef[] inputArgs,
        Func<IrBuilder, ValueRef, TypeRef[], TypeRef[], ValueRef, ModuleRegistry, ValueRef[]> getArgsToPass,
        TypeRef[] expectedArgs,
        TypeRef[]? backupExpectedArgs,
        StringRepo stringRepo,
        ModuleRegistry moduleRegistry,
        int? buildLogsAsListPosition,
        Module? metaModule,
        bool returnsExitCode,
        out string? file)
    {
        file = null;
        Module module = moduleRegistry.Get(moduleName, false);
        if (!module.Declared)
        {
            buildState.Add(LogRepo.MissingEntryPoint, $"Could not find entry point '{toCallName}' in module '{moduleName}'.");
            return;
        }

        FunctionLookupResult toCall = module.GetInternalFunction(toCallName, expectedArgs, [], moduleRegistry);

        if (toCall.Result == FunctionLookupResultType.NoMatch)
        {
            buildState.Add(LogRepo.MissingEntryPoint, $"Could not find entry point '{toCallName}' in module '{moduleName}'.");
            return;
        }
        else if (backupExpectedArgs != null && toCall.Result == FunctionLookupResultType.IncorrectArgs)
        {
            toCall = module.GetInternalFunction(toCallName, backupExpectedArgs, [], moduleRegistry);
        }

        if (toCall.Result == FunctionLookupResultType.IncorrectArgs)
        {
            buildState.Add(LogRepo.MissingEntryPoint, "Invalid arguments for entry point");
            return;
        }

        Function main = toCall.ExtractFunction();
        file = main.Location.File;

        if (main.ReturnType != expectedReturnType)
        {
            buildState.Add(LogRepo.MissingEntryPoint, $"Entry point must have return type '{expectedReturnType.DisplayString()}'.");
            return;
        }

        // Analysis entry points return the promoted build log list rather than the called function's (void) result
        TypeRef entryPointReturnType = returnsExitCode
            ? moduleRegistry.Primitives.I32
            : buildLogsAsListPosition.HasValue
                ? moduleRegistry.Primitives.I8.PointerType()
                : expectedReturnType;

        ValueRef entryPoint = ValueRef.AddFunction(
            llvmInfo,
            entryPointName,
            entryPointReturnType,
            inputArgs,
            new ModuleName(string.Empty),
            ExternSource.None,
            true,
            false,
            moduleRegistry.Primitives);

        builder.PositionBuilderAtEnd(entryPoint.AppendBasicBlock("entry"));

        ValueRef context = Internals.CreateContext(
            builder,
            compileOptions.Name,
            compileOptions.Version,
            stringRepo,
            moduleRegistry);

        ValueRef[] args = getArgsToPass(builder, context, inputArgs, main.Args.Select(x => x.Type).ToArray(), entryPoint, moduleRegistry);

        if(buildLogsAsListPosition.HasValue)
        {
            if(metaModule == null)
            {
                throw new CompilerException("Meta module not provided for scenario with build logs as list.");
            }

            ValueRef buildLogsSlice = args[buildLogsAsListPosition.Value];
            ValueRef list = metaModule
                .GetInternalFunction("__build_logs_slice_to_list", [buildLogsSlice.Type], [], moduleRegistry)
                .ExtractFunction()
                .Call(builder, [context, buildLogsSlice]);

            args[buildLogsAsListPosition.Value] = list.Type.Alloca(builder, "listAlloca");
            args[buildLogsAsListPosition.Value].Store(builder, list);
        }

        ValueRef result = main.Call(builder, args);

        if(buildLogsAsListPosition.HasValue)
        {
            if (metaModule == null)
            {
                throw new CompilerException("Meta module not provided for scenario with build logs as list.");
            }

            ValueRef buildLogsList = args[buildLogsAsListPosition.Value];
            metaModule
                .GetInternalFunction("__promote_build_logs_list_to_heap", [buildLogsList.Type], [], moduleRegistry)
                .ExtractFunction()
                .Call(builder, [context, buildLogsList])
                .Return(builder);
            return;
        }

        if (returnsExitCode)
        {
            // The process exit code. Without this, it's whatever happens to be in the return register.
            ValueRef.ConstI32(0, llvmInfo).Return(builder);
        }
        else if (expectedReturnType == moduleRegistry.Primitives.Void)
        {
            builder.CreateRetVoid();
        }
        else
        {
            result.Return(builder);
        }
    }

    public static ValueRef[] GetArgsForMain(
        IrBuilder builder,
        ValueRef context,
        TypeRef[] entryPointArgs,
        TypeRef[] toCallArgs,
        ValueRef entryPoint,
        ModuleRegistry moduleRegistry)
    {
        if(toCallArgs.Length == 1)
        {
            return [context];
        }

        Function func = moduleRegistry.BaseModule
                .GetInternalFunction(
                    "__extract_command_line_args",
                    [moduleRegistry.Primitives.I32, moduleRegistry.Primitives.I8.PointerType().PointerType()],
                    [],
                    moduleRegistry)
                .ExtractFunction();

        ValueRef[] paramArr = entryPoint.GetParams(entryPointArgs);
        ValueRef argsLength = paramArr[0];
        ValueRef cArgs = paramArr[1];

        return [context, func.Call(builder, [context, argsLength, cArgs])];
    }

    // Unused parameters are required for the signature to match the delegate type used in GenerateEntryPoint
#pragma warning disable IDE0060 // Remove unused parameter
    public static ValueRef[] GetArgsForOnSuccessFailure(
        IrBuilder builder,
        ValueRef context,
        TypeRef[] entryPointArgs,
        TypeRef[] toCallArgs,
        ValueRef entryPoint,
        ModuleRegistry moduleRegistry)
    {
        ValueRef[] paramArr = entryPoint.GetParams(entryPointArgs);

        return [context, paramArr[0].Load(builder), paramArr[1]];
    }

    public static ValueRef[] GetArgsGetProject(
        IrBuilder builder,
        ValueRef context,
        TypeRef[] entryPointArgs,
        TypeRef[] toCallArgs,
        ValueRef entryPoint,
        ModuleRegistry moduleRegistry)
    {
        ValueRef[] paramArr = entryPoint.GetParams(entryPointArgs);

        return [context, paramArr[0]];
    }

    public static ValueRef[] GetArgsForAnalyse(
        IrBuilder builder,
        ValueRef context,
        TypeRef[] entryPointArgs,
        TypeRef[] toCallArgs,
        ValueRef entryPoint,
        ModuleRegistry moduleRegistry)
    {
        ValueRef[] paramArr = entryPoint.GetParams(entryPointArgs);

        return [context, paramArr[0].Load(builder), paramArr[1], paramArr[2]];
    }
#pragma warning restore IDE0060 // Remove unused parameter
}
