using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.LlvmWrappers.CLayer;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Utility;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Raptor.Compilation.Meta;

public static class MetaProgram
{
    public static unsafe void CompileFromMetaProgram(
        IrBuilder builder,
        LlvmInfo llvmInfo,
        BuildState buildState,
        ILogger logger,
        CompileOptions compileOptions,
        string[] libraryFullPaths,
        StringRepo stringRepo,
        ModuleRegistry moduleRegistry,
        TargetPlatform platform)
    {
        string? currentDirectory = null;

        try
        {
            Module metaModule = moduleRegistry.Get("Meta", false);
            AddGetProjectEntryPoint(metaModule, buildState, llvmInfo, builder, compileOptions, stringRepo, moduleRegistry, out string? file);
            AddSuccessFailureEntryPoint("OnSuccess", metaModule, buildState, llvmInfo, builder, compileOptions, stringRepo, moduleRegistry);
            AddSuccessFailureEntryPoint("OnFailure", metaModule, buildState, llvmInfo, builder, compileOptions, stringRepo, moduleRegistry);
            AddAnalysisEntryPoint(metaModule, buildState, llvmInfo, builder, compileOptions, stringRepo, moduleRegistry);

            if (buildState.BuildLogs.Errored() || file == null)
            {
                return;
            }

            string? projectDirectory = Path.GetDirectoryName(Path.GetFullPath(file));
            if (!string.IsNullOrEmpty(projectDirectory) && !string.Equals(Environment.CurrentDirectory, projectDirectory, StringComparison.OrdinalIgnoreCase))
            {
                currentDirectory = Environment.CurrentDirectory;
                logger.Log($"Setting working directory to '{projectDirectory}'.");
                Environment.CurrentDirectory = projectDirectory;
            }

            var libraryFullPathsPtrs = new sbyte*[libraryFullPaths.Length];
            for (int i = 0; i < libraryFullPathsPtrs.Length; i++)
            {
                libraryFullPathsPtrs[i] = libraryFullPaths[i].ToSbytes();
            }

            builder.Finalise();

            LlvmExecutionEngineRef executionEngine;
            fixed (sbyte** libraryPaths = libraryFullPathsPtrs)
            {
                executionEngine = Llvm.CreateJitForModule(llvmInfo.Module, libraryPaths, libraryFullPaths.Length);
            }

            Llvm.PrintModuleToFile(llvmInfo.Module, "meta.ii".ToSbytes());

            DateTime start = DateTime.Now;
            logger.Log("Getting project from meta program...");

            RaptorProject* metaProgramProject = CallGetProject(executionEngine, compileOptions);

            logger.Log($"Project retrieved from meta program in {(long)(DateTime.Now - start).TotalMilliseconds}ms");

            logger.PushProjectLayer(metaProgramProject->Name.ToString());

            IncludedLibrary[] libraries = metaProgramProject->Libraries.ToIncludedLibraryArray();
            libraries = libraries
                .Prepend(
                    new IncludedLibrary(
                        "internals",
                        ApplicationVersion.Min,
                        ApplicationVersion.Max,
                        LibrarySource.Raptor)).
                ToArray();

            var allFlags = new Dictionary<string, string>
            {
                { "outputName", metaProgramProject->Name.ToString() },
                { "outputType", metaProgramProject->OutputType.ToString() },
                { "debugSymbols", metaProgramProject->DebugSymbols.ToString().ToLower() },
                { "noUnsafeExtern", (!metaProgramProject->ExternUnsafe).ToString().ToLower() }
            };

            (string name, string value)[] additionalFlags = metaProgramProject->AdditionalCompileFlags.ToNameValueArray();
            foreach ((string name, string value) additionalFlag in additionalFlags)
            {
                if (allFlags.ContainsKey(additionalFlag.name))
                {
                    logger.LogWarning($"Meta program returned duplicate flag '{additionalFlag.name}' with value '{additionalFlag.value}'.");
                }

                allFlags.Add(additionalFlag.name, additionalFlag.value);
            }

            Compiler.Compile(
                new CompileOptions(
                    metaProgramProject->Files.ToStringArray(),
                    metaProgramProject->OptimisationLevel,
                    metaProgramProject->OutputType,
                    libraries,
                    metaProgramProject->Name.ToString(),
                    metaProgramProject->Version.ToApplicationVersion(),
                    metaProgramProject->DebugSymbols,
                    metaProgramProject->ExternUnsafe,
                    metaProgramProject->IsMetaProgram,
                    allFlags,
                    metaProgramProject->EmitIiToFile),
                logger,
                executionEngine,
                compileOptions.AllFlags,
                platform);

            logger.PopProjectLayer();
        }
        finally
        {
            if (currentDirectory != null)
            {
                Environment.CurrentDirectory = currentDirectory;
            }
        }
    }

    private static unsafe RaptorProject* CallGetProject(LlvmExecutionEngineRef executionEngine, CompileOptions compileOptions)
    {
        (RaptorString[] flags, RaptorString[] values) = GetRaptorFlags(compileOptions.AllFlags);

        // Add a placeholder so the pointer logic still works, but maintain the length
        int flagsLength = flags.Length;
        if(flagsLength == 0)
        {
            flags = new RaptorString[1];
            values = new RaptorString[1];
        }

        fixed (RaptorString* flagsPtr = &flags[0])
        {
            fixed(RaptorString* valuesPtr = &values[0])
            {
                var raptorFlags = new RaptorCompileFlags
                {
                    Flags = new RaptorSlice<RaptorString> { Ptr = flagsPtr, Length = flags.Length, },
                    Values = new RaptorSlice<RaptorString> { Ptr = valuesPtr, Length = values.Length, }
                };

                return Llvm.CallJitGetProject(executionEngine, &raptorFlags);
            }
        }
    }

    public static unsafe void RunToHandleResult(
        LlvmExecutionEngineRef? executionEngine,
        BuildLogs logs,
        ILogger logger,
        CompilationResult result,
        Dictionary<string, string> metaFlags)
    {
        if (!executionEngine.HasValue)
        {
            return;
        }

        BuildLog[] buildLogs = [.. logs.GetInfo(), .. logs.GetWarnings(), .. logs.GetErrors()];
        RaptorBuildLog[] raptorLogs = GetRaptorLogs(buildLogs);

        (RaptorString[] flags, RaptorString[] values) = GetRaptorFlags(metaFlags);

        // Add a placeholder so the pointer logic still works, but maintain the length
        int raptorLogsLength = raptorLogs.Length;
        if(raptorLogsLength == 0)
        {
            raptorLogs = new RaptorBuildLog[1];
        }

        // Add a placeholder so the pointer logic still works, but maintain the length
        int flagsLength = flags.Length;
        if (flagsLength == 0)
        {
            flags = new RaptorString[1];
            values = new RaptorString[1];
        }

        fixed(RaptorBuildLog* ptr = &raptorLogs[0])
        {
            var raptorBuildLogs = new RaptorSlice<RaptorBuildLog>
            {
                Ptr = (RaptorBuildLog*)Unsafe.AsPointer(ref raptorLogs[0]),
                Length = raptorLogsLength,
            };

            fixed (RaptorString* flagsPtr = &flags[0])
            {
                fixed (RaptorString* valuesPtr = &values[0])
                {
                    var raptorFlags = new RaptorCompileFlags
                    {
                        Flags = new RaptorSlice<RaptorString>
                        {
                            Ptr = (RaptorString*)Unsafe.AsPointer(ref flags[0]),
                            Length = flagsLength,
                        },
                        Values = new RaptorSlice<RaptorString>
                        {
                            Ptr = (RaptorString*)Unsafe.AsPointer(ref values[0]),
                            Length = flagsLength,
                        }
                    };

                    CallJitForResult(executionEngine.Value, &raptorBuildLogs, &raptorFlags, logger, result);
                }
            }
        }
    }

    private static unsafe void CallJitForResult(
        LlvmExecutionEngineRef executionEngine,
        RaptorSlice<RaptorBuildLog>* logs,
        RaptorCompileFlags* flags,
        ILogger logger,
        CompilationResult result)
    {
        var sw = Stopwatch.StartNew();
        logger.Log($"Call meta program for {result.ToString().ToLower()}...");

        switch (result)
        {
            case CompilationResult.Success:
                Llvm.CallJitOnSuccess(executionEngine, logs, flags);
                break;
            case CompilationResult.Failure:
                Llvm.CallJitOnFailure(executionEngine, logs, flags);
                break;
            default:
                throw new CompilerException($"Unknown result type '{result}' for meta program.");
        }

        logger.Log($"Meta program {result.ToString().ToLower()} handling finished in {sw.ElapsedMilliseconds}ms");
    }

    public static unsafe void RunAnalysis(
        LlvmExecutionEngineRef? executionEngine,
        BuildLogs logs,
        ILogger logger,
        Dictionary<string, string> metaFlags,
        TypedAst* typedAst)
    {
        if (!executionEngine.HasValue)
        {
            return;
        }

        BuildLog[] buildLogs = [.. logs.GetInfo(), .. logs.GetWarnings(), .. logs.GetErrors()];
        RaptorBuildLog[] raptorLogs = GetRaptorLogs(buildLogs);

        (RaptorString[] flags, RaptorString[] values) = GetRaptorFlags(metaFlags);

        // Add a placeholder so the pointer logic still works, but maintain the length
        int raptorLogsLength = raptorLogs.Length;
        if (raptorLogsLength == 0)
        {
            raptorLogs = new RaptorBuildLog[1];
        }

        // Add a placeholder so the pointer logic still works, but maintain the length
        int flagsLength = flags.Length;
        if (flagsLength == 0)
        {
            flags = new RaptorString[1];
            values = new RaptorString[1];
        }

        fixed (RaptorBuildLog* ptr = &raptorLogs[0])
        {
            var raptorBuildLogs = new RaptorSlice<RaptorBuildLog>
            {
                Ptr = (RaptorBuildLog*)Unsafe.AsPointer(ref raptorLogs[0]),
                Length = raptorLogsLength,
            };

            fixed (RaptorString* flagsPtr = &flags[0])
            {
                fixed (RaptorString* valuesPtr = &values[0])
                {
                    var raptorFlags = new RaptorCompileFlags
                    {
                        Flags = new RaptorSlice<RaptorString>
                        {
                            Ptr = (RaptorString*)Unsafe.AsPointer(ref flags[0]),
                            Length = flagsLength,
                        },
                        Values = new RaptorSlice<RaptorString>
                        {
                            Ptr = (RaptorString*)Unsafe.AsPointer(ref values[0]),
                            Length = flagsLength,
                        }
                    };

                    var result = (RaptorList<RaptorBuildLog>*)Llvm.CallJitAnalysis(
                        executionEngine.Value,
                        &raptorBuildLogs,
                        &raptorFlags,
                        typedAst);

                    MergeBuildLogs(logs, result);
                }
            }
        }
    }

    private static unsafe void MergeBuildLogs(BuildLogs logs, RaptorList<RaptorBuildLog>* newLogs)
    {
        for(int i = 0; i < newLogs->Count; i++)
        {
            RaptorBuildLog currentLog = newLogs->Arr.Ptr[i];

            if(currentLog.CompilerGenerated)
            {
                continue;
            }

            string errorCode = currentLog.ErrorCode.ToString();
            string description = currentLog.Description.ToString();
            var logLevel = (BuildLogLevel)currentLog.LogType;
            var location = new CodeLocation
            {
                LineNumber = currentLog.Location.Line,
                File = currentLog.Location.File.ToString()
            };

            logs.Add(false, errorCode, description, location, logLevel);
        }
    }

    private static void AddGetProjectEntryPoint(
        Module metaModule,
        BuildState buildState,
        LlvmInfo llvmInfo,
        IrBuilder builder,
        CompileOptions compileOptions,
        StringRepo stringRepo,
        ModuleRegistry moduleRegistry,
        out string? file)
    {
        file = null;
        Struct? projectType = metaModule.GetStruct(
            "Project",
            null,
            new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider()));

        if (projectType == null)
        {
            throw new CompilerException("Could not find struct 'Project'.");
        }

        Struct? compileFlagsType = metaModule.GetStruct(
            "CompileFlags",
            null,
            new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider()));

        if (compileFlagsType == null)
        {
            throw new CompilerException("Could not find struct 'CompileFlags'.");
        }

        var moduleContext = new ModuleContext(
            moduleRegistry.BaseModule,
            moduleRegistry,
            [projectType, compileFlagsType],
            new ConstraintProvider());

        TypeRef expectedReturnType = projectType.Type.PointerType();

        EntryPoint.GenerateEntryPoint(
            llvmInfo,
            buildState,
            builder,
            compileOptions,
            "Main",
            "!@meta.GetProject",
            "GetProject",
            expectedReturnType,
            [compileFlagsType.Type.PointerType()],
            EntryPoint.GetArgsGetProject,
            [moduleRegistry.BaseModule.MutContextPtr(), compileFlagsType.Type.PointerType()],
            null,
            stringRepo,
            moduleRegistry,
            null,
            metaModule,
            false,
            out file);
    }

    private static void AddSuccessFailureEntryPoint(
        string functionName,
        Module metaModule,
        BuildState buildState,
        LlvmInfo llvmInfo,
        IrBuilder builder,
        CompileOptions compileOptions,
        StringRepo stringRepo,
        ModuleRegistry moduleRegistry)
    {
        Struct? buildLogType = metaModule.GetStruct(
            "BuildLog",
            null,
            new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider()));

        if (buildLogType == null)
        {
            throw new CompilerException("Could not find struct 'BuildLog'.");
        }

        Struct? compileFlagsType = metaModule.GetStruct(
            "CompileFlags",
            null,
            new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider()));

        if (compileFlagsType == null)
        {
            throw new CompilerException("Could not find struct 'CompileFlags'.");
        }

        var buildLogSliceType = buildLogType.Type.SliceType();

        EntryPoint.GenerateEntryPoint(
            llvmInfo,
            buildState,
            builder,
            compileOptions,
            "Main",
            $"!@meta.{functionName}",
            functionName,
            moduleRegistry.Primitives.Void,
            [buildLogSliceType.PointerType(), compileFlagsType.Type.PointerType()],
            EntryPoint.GetArgsForOnSuccessFailure,
            [moduleRegistry.BaseModule.MutContextPtr(), buildLogSliceType, compileFlagsType.Type.PointerType()],
            null,
            stringRepo,
            moduleRegistry,
            null,
            null,
            false,
            out string? _);
    }

    private static void AddAnalysisEntryPoint(
        Module metaModule,
        BuildState buildState,
        LlvmInfo llvmInfo,
        IrBuilder builder,
        CompileOptions compileOptions,
        StringRepo stringRepo,
        ModuleRegistry moduleRegistry)
    {
        const string functionName = "Analyse";

        Struct? buildLogType = metaModule.GetStruct(
            "BuildLog",
            null,
            new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider()));

        if (buildLogType == null)
        {
            throw new CompilerException("Could not find struct 'BuildLog'.");
        }

        Struct? compileFlagsType = metaModule.GetStruct(
            "CompileFlags",
            null,
            new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider()));

        if (compileFlagsType == null)
        {
            throw new CompilerException("Could not find struct 'CompileFlags'.");
        }

        Struct? typedAstType = metaModule.GetStruct(
            "TypedAst",
            null,
            new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider()));

        if (typedAstType == null)
        {
            throw new CompilerException("Could not find struct 'TypedAst'.");
        }

        TypeRef buildLogSliceType = buildLogType.Type.SliceType();

        var moduleContext = new ModuleContext(metaModule, moduleRegistry, new ConstraintProvider());
        Struct? buildLogListType = moduleContext.GetStruct("List", [new GenericArgument(buildLogType.Type)], buildState, string.Empty);
        if(buildLogListType == null)
        {
            throw new CompilerException("Could not find struct 'List!<BuildLog>'.");
        }

        EntryPoint.GenerateEntryPoint(
            llvmInfo,
            buildState,
            builder,
            compileOptions,
            "Main",
            $"!@meta.{functionName}",
            functionName,
            moduleRegistry.Primitives.Void,
            [buildLogSliceType.PointerType(), compileFlagsType.Type.PointerType(), typedAstType.Type.PointerType()],
            EntryPoint.GetArgsForAnalyse,
            [moduleRegistry.BaseModule.MutContextPtr(), buildLogListType.Type.Mutable().PointerType(), compileFlagsType.Type.PointerType(), typedAstType.Type.PointerType()],
            null,
            stringRepo,
            moduleRegistry,
            1,
            metaModule,
            false,
            out string? _);
    }

    private static unsafe RaptorBuildLog[] GetRaptorLogs(BuildLog[] buildLogs)
    {
        var raptorLogs = new RaptorBuildLog[buildLogs.Length];
        for (int i = 0; i < raptorLogs.Length; i++)
        {
            BuildLog currentLog = buildLogs[i];

            var raptorLog = new RaptorBuildLog
            {
                CompilerGenerated = currentLog.CompilerGenerated,
                ErrorCode = new RaptorString { Data = currentLog.Code.ToSbytes(), Length = currentLog.Code.Length },
                Description = new RaptorString { Data = currentLog.Description.ToSbytes(), Length = currentLog.Description.Length },
                Location = new RaptorCodeLocation
                {
                    File = new RaptorString { Data = currentLog.Location.File.ToSbytes(), Length = currentLog.Location.File.Length },
                    Line = currentLog.Location.LineNumber,
                },
                LogType = (RaptorBuildLogLevel)currentLog.LogType
            };

            raptorLogs[i] = raptorLog;
        }

        return raptorLogs;
    }

    private static unsafe (RaptorString[] flags, RaptorString[] values) GetRaptorFlags(Dictionary<string, string> flags)
    {
        var raptorFlags = new RaptorString[flags.Count];
        var raptorValues = new RaptorString[flags.Count];

        int counter = -1;
        foreach(KeyValuePair<string, string> pair in flags)
        {
            counter++;

            var raptorFlag = new RaptorString { Data = pair.Key.ToSbytes(), Length = pair.Key.Length };
            var raptorValue = new RaptorString { Data = pair.Value.ToSbytes(), Length = pair.Value.Length };
            raptorFlags[counter] = raptorFlag;
            raptorValues[counter] = raptorValue;
        }

        return (raptorFlags, raptorValues);
    }
}
