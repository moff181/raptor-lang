using Raptor.Compilation.Ast;
using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.CodeGen;
using Raptor.Compilation.CodeGen.Abstractions;
using Raptor.Compilation.Lexing;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.LlvmWrappers.CLayer;
using Raptor.Compilation.Manifests;
using Raptor.Compilation.Meta;
using Raptor.Compilation.Modules;
using Raptor.Compilation.Parsing;
using Raptor.Compilation.Utility;
using Raptor.Compilation.Variables;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Raptor.Compilation;

public static class Compiler
{
    private const int ManifestVersion = 1;

    public static void Compile(
        CompileOptions compileOptions,
        ILogger logger,
        LlvmExecutionEngineRef? parentJit,
        Dictionary<string, string> parentCompileFlags,
        TargetPlatform platform)
    {
        RemakeDirectory("obj");
        RemakeDirectory("bin");

        if (!compileOptions.UnsafeExtern)
        {
            // TODO: this should probably have a proper build log
            logger.LogWarning("UnsafeExtern is disabled. This is not advised as extern functions cannot be analysed for safety or correctness.");
        }

        var sw = Stopwatch.StartNew();

        var buildLogs = new BuildLogs(logger);

        var baseModule = new BaseModule();
        var moduleRegistry = new ModuleRegistry(baseModule);

        StateLexer[] lexers = PerformLexing(compileOptions.Files, buildLogs, logger);
        if (buildLogs.Errored())
        {
            logger.Log("Errors were detected during the lexing phase. Aborting compilation.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        var internalBuildState = new BuildState(CodeLocation.None, buildLogs);
        LoadLibraries(compileOptions.Libraries, logger, internalBuildState, moduleRegistry, compileOptions);

        FileAst[] ast = PerformParsing(lexers, compileOptions.OutputType, logger, moduleRegistry, compileOptions.Name, compileOptions);
        if (buildLogs.Errored())
        {
            logger.Log("Errors were detected during the parsing phase. Aborting compilation.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        moduleRegistry.ValidateAllModulesDeclared();
        if (buildLogs.Errored())
        {
            logger.Log("Compilation aborted due to module error.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        RegisterTypes(ast, logger, compileOptions.Name);
        if (buildLogs.Errored())
        {
            logger.Log("Errors were detected during type registration. Aborting compilation.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        ProcessDefinitions(ast, logger, buildLogs, compileOptions.Name);
        if (buildLogs.Errored())
        {
            logger.Log("Errors were detected during definition processing. Aborting compilation.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        var reflectionRepo = new ReflectionRepo();
        FileCodeGen[] codeGen = Analyse(
            ast,
            logger,
            internalBuildState,
            compileOptions.UnsafeExtern,
            reflectionRepo,
            moduleRegistry,
            compileOptions.Name,
            platform);
        if (buildLogs.Errored())
        {
            logger.Log("Errors were detected during analysis. Aborting compilation.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        (LlvmInfo llvmInfo, IrBuilder builder) = SetupLlvm(compileOptions, logger, moduleRegistry.Primitives, platform);

        FinaliseTypeSizes(internalBuildState, llvmInfo, logger, moduleRegistry);

        PerformMetaAnalysis(
            codeGen,
            compileOptions.Name,
            compileOptions.UnsafeExtern,
            reflectionRepo,
            llvmInfo,
            parentJit,
            buildLogs,
            logger,
            parentCompileFlags,
            platform);

        if(buildLogs.Errored())
        {
            logger.Log("Errors were detected during meta analysis. Aborting compilation.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        var stringRepo = new StringRepo(baseModule);
        CodeGen(codeGen, logger, llvmInfo, builder, internalBuildState, stringRepo, reflectionRepo, moduleRegistry, compileOptions.Name);

        if (compileOptions.IsMetaProgram)
        {
            long metaTotalTimeMs = sw.ElapsedMilliseconds;
            logger.LogSuccess($"Meta program compilation completed in {metaTotalTimeMs}ms.");

            string[] libraryFullPaths = compileOptions.Libraries
                .Select(lib =>
                    {
                        string libDir = GetLibraryDirectory($"{lib.Name}.raptormanifest")
                            ?? throw new CompilerException("Could not fine library directory");

                        return Path.Combine(libDir, platform.StaticLibraryFileName(lib.Name));
                    })
                .ToArray();

            MetaProgram.CompileFromMetaProgram(
                builder,
                llvmInfo,
                internalBuildState,
                logger,
                compileOptions,
                libraryFullPaths,
                stringRepo,
                moduleRegistry,
                platform);
            return;
        }

        if (compileOptions.OutputType == OutputType.Exe)
        {
            Stopwatch entryPointSw = Stopwatch.StartNew();

            EntryPoint.GenerateEntryPoint(
                llvmInfo,
                internalBuildState,
                builder,
                compileOptions,
                "Main",
                "main",
                "Main",
                moduleRegistry.Primitives.Void,
                [moduleRegistry.Primitives.I32, moduleRegistry.Primitives.I8.PointerType().PointerType()],
                EntryPoint.GetArgsForMain,
                [baseModule.MutContextPtr(), baseModule.GetString().Type.SliceType()],
                [baseModule.MutContextPtr()],
                stringRepo,
                moduleRegistry,
                null,
                null,
                true,
                out string? _);

            logger.Log($"Entry point created in {entryPointSw.ElapsedMilliseconds}ms.");
        }

        if(buildLogs.Errored())
        {
            logger.Log("Errors were detected with the entry point. Aborting compilation.");
            MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Failure, parentCompileFlags);
            return;
        }

        builder.Finalise();

        if (compileOptions.EmitIiToFile)
        {
            WriteIiToFile(llvmInfo, logger, compileOptions.Name);
        }

        OutputBitcode(llvmInfo, logger, compileOptions.Name, compileOptions.OptimisationLevel, platform);

        long linkingDurationMs = PerformLinking(logger, compileOptions, platform);

        if(compileOptions.OutputType == OutputType.Lib)
        {
            OutputManifest(
                logger,
                moduleRegistry,
                compileOptions.Name,
                compileOptions.Version,
                compileOptions.Libraries);
        }
        
        MetaProgram.RunToHandleResult(parentJit, buildLogs, logger, CompilationResult.Success, parentCompileFlags);

        long totalTimeMs = sw.ElapsedMilliseconds;
        logger.LogSuccess($"Compilation completed in {totalTimeMs}ms ({totalTimeMs - linkingDurationMs}ms excluding linking).");
    }

    private static void RemakeDirectory(string name)
    {
        if(Directory.Exists(name))
        {
            Directory.Delete(name, true);
        }

        Directory.CreateDirectory(name);
    }

    private static StateLexer[] PerformLexing(string[] files, BuildLogs buildLogs, ILogger logger)
    {
        var myLock = new object();

        var sw = Stopwatch.StartNew();

        var lexers = new ConcurrentBag<StateLexer>();
        Parallel.ForEach(files, (file) =>
        {
            if (!File.Exists(file))
            {
                buildLogs.Add(true, LogRepo.UnknownFile, $"Could not find file: '{file}'.", CodeLocation.None, BuildLogLevel.Error);
                return;
            }

            var stringLexer = new StringLexer(file);
            List<LexerState> states = stringLexer.ReadStates();
            if (states.Count == 0)
            {
                buildLogs.Add(
                    true,
                    LogRepo.EmptyFile,
                    $"An empty file was found: '{file}'. Consider deleting it or excluding it from the build",
                    CodeLocation.None,
                    BuildLogLevel.Error);
                return;
            }

            if (stringLexer.UnterminatedStringLocation != null)
            {
                buildLogs.Add(
                    true,
                    LogRepo.UnterminatedString,
                    "String literal was not terminated before the end of the file.",
                    stringLexer.UnterminatedStringLocation.Value,
                    BuildLogLevel.Error);
                return;
            }

            lexers.Add(new StateLexer(states, buildLogs));
        });

        logger.Log($"Lexing performed in {sw.ElapsedMilliseconds}ms.");

        return lexers.ToArray();
    }

    private static FileAst[] PerformParsing(
        StateLexer[] lexers,
        OutputType outputType,
        ILogger logger,
        ModuleRegistry moduleRegistry,
        string packageName,
        CompileOptions compileOptions)
    {
        var sw = Stopwatch.StartNew();

        var ast = new ConcurrentBag<FileAst>();
        Parallel.ForEach(lexers, (lexer) =>
        {
            var parser = new Parser(lexer, outputType, false, moduleRegistry.Primitives, packageName, compileOptions);
            ast.Add(parser.ParseTopLevel(moduleRegistry));
        });

        logger.Log($"Parsing performed in {sw.ElapsedMilliseconds}ms.");

        return ast.ToArray();
    }

    private static void LoadLibraries(
        IncludedLibrary[] libraries,
        ILogger logger,
        BuildState buildState,
        ModuleRegistry moduleRegistry,
        CompileOptions compileOptions)
    {
        if (libraries.Length == 0)
        {
            logger.Log("No libraries to load. Skipping.");
            return;
        }

        var sw = Stopwatch.StartNew();
        Dictionary<string, LoadingLibrary> loadingLibraries = GetLoadingLibraries(libraries, logger, buildState);

        if (!ValidateLibraries(loadingLibraries, buildState))
        {
            return;
        }

        var typeLookupFromDependencies = new Dictionary<string, TypeRef>();
        foreach (LoadingLibrary loadingLibrary in loadingLibraries.Values)
        {
            LoadLibrary(
                loadingLibrary,
                buildState,
                moduleRegistry,
                loadingLibraries,
                ref typeLookupFromDependencies,
                compileOptions);
        }

        logger.Log($"Library loading completed in {sw.ElapsedMilliseconds}ms.");
    }

    private static Dictionary<string, LoadingLibrary> GetLoadingLibraries(
        IncludedLibrary[] libraries,
        ILogger logger,
        BuildState buildState)
    {
        var loadingLibraries = new Dictionary<string, LoadingLibrary>();

        foreach (IncludedLibrary library in libraries)
        {
            logger.Log($"Loading library '{library.Name}'");
            if(library.Source != LibrarySource.Raptor)
            {
                continue;
            }

            string manifest = $"{library.Name}.raptormanifest";

            string? libraryDir = GetLibraryDirectory(manifest);

            if (libraryDir == null)
            {
                buildState.Add(LogRepo.MissingLibrary, $"Could not find manifest file for {library.Name}.");
                continue;
            }

            byte[] bytes = File.ReadAllBytes(Path.Combine(libraryDir, manifest));
            var reader = new ByteReader(bytes);

            int manifestVersion = reader.ReadInt();
            if (manifestVersion > ManifestVersion)
            {
                throw new CompilerException(
                    $"Could not read manifest for {library.Name}, as its manifest version is {manifestVersion} but this compiler version only supports manifest version {ManifestVersion}.");
            }

            LoadingLibrary loadingLibrary = GetLoadingLibrary(reader);
            loadingLibraries.Add(loadingLibrary.Name, loadingLibrary);
        }

        return loadingLibraries;
    }

    private static LoadingLibrary GetLoadingLibrary(ByteReader reader)
    {
        string libraryName = reader.ReadString();
        var applicationVersion = new ApplicationVersion(
            reader.ReadInt(),
            reader.ReadInt(),
            reader.ReadInt(),
            reader.ReadString());

        var dependencies = new List<IncludedLibrary>();
        int dependenciesCount = reader.ReadInt();
        for (int i = 0; i < dependenciesCount; i++)
        {
            string dependencyName = reader.ReadString();

            var dependencyMinimumVersion = new ApplicationVersion(
                reader.ReadInt(),
                reader.ReadInt(),
                reader.ReadInt(),
                reader.ReadString());

            var dependencyMaximumVersion = new ApplicationVersion(
                reader.ReadInt(),
                reader.ReadInt(),
                reader.ReadInt(),
                reader.ReadString());

            LibrarySource source = (LibrarySource)reader.ReadInt();

            dependencies.Add(
                new IncludedLibrary(dependencyName, dependencyMinimumVersion, dependencyMaximumVersion, source));
        }

        return new LoadingLibrary(libraryName, applicationVersion, dependencies.ToArray(), reader);
    }

    private static bool ValidateLibraries(Dictionary<string, LoadingLibrary> libraries, BuildState buildState)
    {
        bool valid = true;

        foreach(LoadingLibrary library in libraries.Values)
        {
            foreach (IncludedLibrary dependency in library.Dependencies)
            {
                if (!libraries.TryGetValue(dependency.Name, out LoadingLibrary? dependencyLibrary))
                {
                    buildState.Add(
                        LogRepo.MissingLibraryDependency,
                        $"Library '{library.Name}' requires library '{dependency.Name}' but it was not found.");
                    valid = false;
                    continue;
                }

                if (!dependencyLibrary.Satisfies(dependency.MinimumVersion, dependency.MaximumVersion))
                {
                    buildState.Add(
                        LogRepo.IncompatibleLibraryDependencies,
                        $"Library '{library.Name}' requires library '{dependency.Name}' to be between version {dependency.MinimumVersion} and {dependency.MaximumVersion}, but the found version is {dependencyLibrary.Version}.");
                    valid = false;
                }
            }
        }

        return valid;
    }

    private static void LoadLibrary(
        LoadingLibrary loadingLibrary,
        BuildState buildState,
        ModuleRegistry moduleRegistry,
        Dictionary<string, LoadingLibrary> loadingLibraries,
        ref Dictionary<string, TypeRef> typeLookupFromDependencies,
        CompileOptions compileOptions)
    {
        if(loadingLibrary.Loaded)
        {
            return;
        }

        foreach (IncludedLibrary dependency in loadingLibrary.Dependencies)
        {
            LoadLibrary(
                loadingLibraries[dependency.Name],
                buildState,
                moduleRegistry,
                loadingLibraries,
                ref typeLookupFromDependencies,
                compileOptions);
        }

        typeLookupFromDependencies = moduleRegistry.LoadLibrary(
            loadingLibrary.Reader,
            buildState,
            typeLookupFromDependencies,
            loadingLibrary.Name,
            compileOptions);

        loadingLibrary.Loaded = true;
    }

    private static string? GetLibraryDirectory(string manifestName)
    {
        // Check the compiling folder
        if(File.Exists(Path.Combine(Environment.CurrentDirectory, manifestName)))
        {
            return Environment.CurrentDirectory;
        }

        // Check the compiler folder
        if(File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, manifestName)))
        {
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        return null;
    }

    private static void RegisterTypes(FileAst[] asts, ILogger logger, string packageName)
    {
        var sw = Stopwatch.StartNew();

        foreach (FileAst ast in asts)
        {
            foreach (ITopLevelExpr expr in ast.Ast)
            {
                expr.RegisterTypes(ast.ModuleContext, new GenericLookup(packageName));
            }
        }

        logger.Log($"Types registered in {sw.ElapsedMilliseconds}ms.");
    }

    private static void ProcessDefinitions(FileAst[] asts, ILogger logger, BuildLogs buildLogs, string packageName)
    {
        var sw = Stopwatch.StartNew();

        // Handle generic structs firsts, so that they have a chance to error before anything trying to use them
        foreach (FileAst ast in asts)
        {
            foreach (ITopLevelExpr expr in ast.Ast)
            {
                if (expr is GenericStructExpr)
                {
                    expr.ProcessDefinitions(ast.ModuleContext, new GenericLookup(packageName));
                }
            }
        }

        if(buildLogs.Errored())
        {
            return;
        }

        foreach (FileAst ast in asts)
        {
            foreach (ITopLevelExpr expr in ast.Ast)
            {
                if (expr is not GenericStructExpr)
                {
                    expr.ProcessDefinitions(ast.ModuleContext, new GenericLookup(packageName));
                }
            }
        }

        logger.Log($"Processed definitions in {sw.ElapsedMilliseconds}ms.");
    }

    private static FileCodeGen[] Analyse(
        FileAst[] asts,
        ILogger logger,
        BuildState buildState,
        bool unsafeExtern,
        ReflectionRepo reflectionRepo,
        ModuleRegistry moduleRegistry,
        string packageName,
        TargetPlatform platform)
    {
        var sw = Stopwatch.StartNew();

        moduleRegistry.BaseModule.RegisterSliceFunctions(buildState, moduleRegistry, packageName);

        var varInfos = new VariableInfos();

        var fileCodeGens = new Dictionary<string, FileCodeGen>();

        // Handle generic structs firsts, so that they have a chance to error before anything trying to use them
        foreach (FileAst ast in asts)
        {
            var codegens = new List<ICodeGen>();
            foreach (ITopLevelExpr expr in ast.Ast)
            {
                if (expr is GenericStructExpr)
                {
                    codegens.Add(
                        expr.Analyse(
                            new AnalysisContext(
                                ast.ModuleContext,
                                varInfos,
                                UnsafeFlag.None,
                                new GenericLookup(packageName),
                                null,
                                null,
                                unsafeExtern,
                                reflectionRepo,
                                platform),
                            false));
                }
            }

            AddOrUpdateFileCodeGen(fileCodeGens, new FileCodeGen(ast.File, ast.ModuleContext, codegens.ToArray()));
        }

        if(buildState.BuildLogs.Errored())
        {
            return fileCodeGens.Values.ToArray();
        }

        foreach (FileAst ast in asts)
        {
            var codegens = new List<ICodeGen>();
            foreach (ITopLevelExpr expr in ast.Ast)
            {
                if (expr is not GenericStructExpr)
                {
                    codegens.Add(
                        expr.Analyse(
                            GetAnalysisContext(ast.ModuleContext, varInfos, packageName, unsafeExtern, reflectionRepo, platform),
                            false));
                }
            }

            AddOrUpdateFileCodeGen(fileCodeGens, new FileCodeGen(ast.File, ast.ModuleContext, codegens.ToArray()));
        }

        moduleRegistry.AnalysePartiallyGenerated(unsafeExtern, reflectionRepo, platform);

        logger.Log($"Performed analysis in {sw.ElapsedMilliseconds}ms.");
        return fileCodeGens.Values.ToArray();
    }

    private static void AddOrUpdateFileCodeGen(Dictionary<string, FileCodeGen> fileCodeGens, FileCodeGen newFileCodeGen)
    {
        string file = newFileCodeGen.File;

        if(fileCodeGens.TryGetValue(file, out FileCodeGen? existing))
        {
            fileCodeGens[file] = new FileCodeGen(
                file,
                newFileCodeGen.ModuleContext,
                existing.Ast.Concat(newFileCodeGen.Ast).ToArray());
        }
        else
        {
            fileCodeGens.Add(file, newFileCodeGen);
        }
    }

    private static AnalysisContext GetAnalysisContext(
        ModuleContext moduleContext,
        VariableInfos varInfos,
        string packageName,
        bool unsafeExtern,
        ReflectionRepo reflectionRepo,
        TargetPlatform platform)
    {
        return new AnalysisContext(
            moduleContext,
            varInfos,
            UnsafeFlag.None,
            new GenericLookup(packageName),
            null,
            null,
            unsafeExtern,
            reflectionRepo,
            platform);
    }

    private static unsafe void PerformMetaAnalysis(
        FileCodeGen[] files,
        string packageName,
        bool unsafeExtern,
        ReflectionRepo reflectionRepo,
        LlvmInfo llvmInfo,
        LlvmExecutionEngineRef? parentJit,
        BuildLogs buildLogs,
        ILogger logger,
        Dictionary<string, string> metaFlags,
        TargetPlatform platform)
    {
        var sw = Stopwatch.StartNew();

        var allocator = new MetaAllocator();

        var fileAsts = new List<IntPtr>();

        foreach (FileCodeGen file in files)
        {
            var analysisFileElements = new List<IntPtr>();

            foreach(ICodeGen ast in file.Ast)
            {
                AnalysisContext analysisContext = GetAnalysisContext(
                    file.ModuleContext,
                    new VariableInfos(),
                    packageName,
                    unsafeExtern,
                    reflectionRepo,
                    platform);

                TypedExpression* typedExpression = ast.AsTypedExpression(analysisContext, allocator, llvmInfo);
                analysisFileElements.Add((IntPtr)typedExpression);
            }

            string[] orderedUsings = file.ModuleContext.UsingNames.ToArray();
            RaptorString* usings = allocator.Alloc<RaptorString>(orderedUsings.Length);
            for (int i = 0; i < orderedUsings.Length; i++)
            {
                usings[i] = new RaptorString(orderedUsings[i]);
            }

            TypedExpression** body = (TypedExpression**)allocator.Alloc<IntPtr>(analysisFileElements.Count);
            for (int i = 0; i < analysisFileElements.Count; i++)
            {
                body[i] = (TypedExpression*)analysisFileElements[i];
            }

            var typedFileAst = new TypedFileAst
            {
                File = new RaptorString(file.File),
                Body = new RaptorSlice<nint> { Ptr = (nint*)body, Length = analysisFileElements.Count },
                Module = new RaptorString(file.ModuleContext.ModuleName().Name),
                Usings = new RaptorSlice<RaptorString> { Ptr = usings, Length = orderedUsings.Length },
            };

            var typedFileAstPtr = allocator.Alloc<TypedFileAst>();
            *typedFileAstPtr = typedFileAst;

            fileAsts.Add((nint)typedFileAstPtr);
        }

        nint* filesSlicePtr = allocator.Alloc<IntPtr>(fileAsts.Count);
        for(int i = 0; i < fileAsts.Count; i++)
        {
            filesSlicePtr[i] = fileAsts[i];
        }

        var filesSlice = new RaptorSlice<nint>
        {
            Ptr = filesSlicePtr,
            Length = fileAsts.Count,
        };

        var typedAstPtr = allocator.Alloc<TypedAst>();
        *typedAstPtr = new TypedAst
        {
            Files = filesSlice
        };

        MetaProgram.RunAnalysis(parentJit, buildLogs, logger, metaFlags, typedAstPtr);
        logger.Log($"Meta analysis finished in {sw.ElapsedMilliseconds}ms.");
    }

    private static unsafe (LlvmInfo, IrBuilder builder) SetupLlvm(
        CompileOptions compileOptions,
        ILogger logger,
        Primitives primitives,
        TargetPlatform platform)
    {
        var sw = Stopwatch.StartNew();

        Llvm.LlvmInitTargets();

        string targetStr = platform.Triple;
        var targetRef = new LlvmTargetRef();
        Llvm.GetTargetFromTriple(targetStr.ToSbytes(), &targetRef);
        sbyte[] empty = new[] { (sbyte)0 };
        LlvmTargetMachineRef targetMachine;
        fixed (sbyte* emptyPtr = empty)
        {
            var llvmOptLevel = compileOptions.OptimisationLevel switch
            {
                OptimisationLevel.None => LlvmCodeGenOptLevel.None,
                OptimisationLevel.Less => LlvmCodeGenOptLevel.Less,
                OptimisationLevel.Default => LlvmCodeGenOptLevel.Default,
                OptimisationLevel.Full => LlvmCodeGenOptLevel.Aggressive,
                _ => throw new CompilerException($"Unknown optimisation level: {compileOptions.OptimisationLevel}"),
            };

            targetMachine = Llvm.CreateTargetMachine(
                targetRef,
                targetStr.ToSbytes(),
                "generic".ToSbytes(),
                emptyPtr,
                llvmOptLevel,
                LlvmRelocMode.PIC_,
                LlvmCodeModel.Medium);
        }

        LlvmContextRef llvmContext = Llvm.ContextCreate();
        LlvmModuleRef llvmModule = Llvm.ModuleCreateWithNameInContext("NativeBinary".ToSbytes(), llvmContext);

        Llvm.SetTarget(llvmModule, targetStr.ToSbytes());
        Llvm.SetModuleDataLayout(llvmModule, Llvm.CreateTargetDataLayout(targetMachine));

        var llvmInfo = new LlvmInfo(llvmContext, llvmModule, targetMachine, primitives);

        // These just seem to be magic values from the LLVM docs. No idea what the number 3 has to do with anything.
        const string debugInfoVersion = "Debug Info Version";
        const uint debugInfoVersionValue = 3;
        Llvm.AddModuleFlag(
            llvmModule,
            LlvmModuleFlagBehavior.LLVMModuleFlagBehaviorRequire,
            debugInfoVersion.ToSbytes(),
            debugInfoVersionValue);

        var builder = new IrBuilder(
            llvmInfo,
            new LlvmFileRefRepo(compileOptions.DebugSymbols),
            compileOptions.DebugSymbols,
            compileOptions.OptimisationLevel != OptimisationLevel.None,
            platform);

        logger.Log($"LLVM setup in {sw.ElapsedMilliseconds}ms.");

        return (llvmInfo, builder);
    }

    private static void FinaliseTypeSizes(
        BuildState internalBuildState,
        LlvmInfo llvmInfo,
        ILogger logger,
        ModuleRegistry moduleRegistry)
    {
        var sw = Stopwatch.StartNew();
        moduleRegistry.FinaliseTypeSizes(internalBuildState, llvmInfo);
        logger.Log($"Type size finalisation completed in {sw.ElapsedMilliseconds}ms");
    }

    private static void CodeGen(
        FileCodeGen[] asts,
        ILogger logger,
        LlvmInfo llvmInfo,
        IrBuilder builder,
        BuildState internalBuildState,
        StringRepo stringRepo,
        ReflectionRepo reflectionRepo,
        ModuleRegistry moduleRegistry,
        string packageName)
    {
        var sw = Stopwatch.StartNew();

        moduleRegistry.BaseModule.RegisterIntrinsics(internalBuildState, moduleRegistry, packageName);
        moduleRegistry.BaseModule.CodeGenSliceFunctions(builder, llvmInfo, moduleRegistry);

        foreach (FileCodeGen ast in asts)
        {
            foreach (ICodeGen expr in ast.Ast)
            {
                expr.CodeGen(new CodeGenContext(
                    builder,
                    ast.ModuleContext,
                    llvmInfo,
                    new Scope(),
                    new GenericLookup(packageName),
                    null,
                    null,
                    stringRepo,
                    reflectionRepo));
            }
        }

        moduleRegistry.CodeGenPartiallyGeneratedGenericStructs(builder, llvmInfo, stringRepo, reflectionRepo);

        logger.Log($"IR code generated in {sw.ElapsedMilliseconds}ms.");
    }

    private static unsafe void WriteIiToFile(LlvmInfo llvmInfo, ILogger logger, string outputName)
    {
        var sw = Stopwatch.StartNew();

        Llvm.PrintModuleToFile(llvmInfo.Module, Path.Combine("obj", $"{outputName}.ii").ToSbytes());

        logger.Log($"IR text output in {sw.ElapsedMilliseconds}ms.");
    }

    private static unsafe void OutputBitcode(
        LlvmInfo llvmInfo,
        ILogger logger,
        string outputName,
        OptimisationLevel optimisationLevel,
        TargetPlatform platform)
    {
        var sw = Stopwatch.StartNew();

        Llvm.ValidateModule(llvmInfo.Module);

        if (optimisationLevel != OptimisationLevel.None)
        {
            Llvm.RunOptimisationPasses(llvmInfo.Module, llvmInfo.TargetMachine, (int)optimisationLevel);
            logger.Log($"IR optimised at level {optimisationLevel} in {sw.ElapsedMilliseconds}ms.");
        }

        Llvm.TargetMachineEmitToFile(
            llvmInfo.TargetMachine,
            llvmInfo.Module,
            Path.Combine("obj", platform.ObjectFileName(outputName)).ToSbytes());

        logger.Log($"IR bitcode output in {sw.ElapsedMilliseconds}ms.");
    }

    private static long PerformLinking(ILogger logger, CompileOptions compileOptions, TargetPlatform platform)
    {
        var sw = Stopwatch.StartNew();

        IncludedLibrary[] libraries = compileOptions.Libraries;
        var libraryPaths = new string[libraries.Length];
        for (int i = 0; i < libraries.Length; i++)
        {
            string libFileName = platform.StaticLibraryFileName(libraries[i].Name);
            string libFolder = GetLibraryDirectory(libFileName)
                ?? throw new CompilerException($"Library directory for {libraries[i].Name} not found.");

            libraryPaths[i] = Path.Combine(libFolder, libFileName);
        }

        string outputName = compileOptions.Name;
        string objectPath = Path.Combine("obj", platform.ObjectFileName(outputName));

        LinkerInvocation invocation = platform.OperatingSystem switch
        {
            OperatingSystemKind.Windows => GetWindowsLinkerInvocation(compileOptions, objectPath, libraryPaths, platform),
            OperatingSystemKind.Linux => GetLinuxLinkerInvocation(compileOptions, objectPath, libraryPaths, platform),
            _ => throw new CompilerException($"Linking is not supported for {platform.OperatingSystem}."),
        };

        RunLinker(logger, invocation);

        long elapsedMs = sw.ElapsedMilliseconds;
        logger.Log($"Linking performed in {elapsedMs}ms.");
        return elapsedMs;
    }

    private record LinkerInvocation(string FileName, string[] Arguments, string? StandardInput = null);

    private static LinkerInvocation GetWindowsLinkerInvocation(
        CompileOptions compileOptions,
        string objectPath,
        string[] libraryPaths,
        TargetPlatform platform)
    {
        string outputPath = Path.Combine("bin", compileOptions.OutputType == OutputType.Exe
            ? platform.ExecutableFileName(compileOptions.Name)
            : platform.StaticLibraryFileName(compileOptions.Name));

        var args = new List<string> { objectPath };
        args.AddRange(libraryPaths);

        if (compileOptions.OutputType == OutputType.Exe)
        {
            args.AddRange(["-defaultlib:libcmt", "-defaultlib:libvcruntime", "-defaultlib:libucrt", $"-out:{outputPath}"]);
            if (compileOptions.DebugSymbols)
            {
                args.Add("/DEBUG");
            }

            // lld-link only enables these by default when /DEBUG is absent, so set them explicitly
            // to make the linker's behaviour depend on the optimisation level alone.
            args.AddRange(compileOptions.OptimisationLevel switch
            {
                OptimisationLevel.None => ["/OPT:NOREF", "/OPT:NOICF"],
                OptimisationLevel.Less => ["/OPT:REF", "/OPT:NOICF"],
                _ => ["/OPT:REF", "/OPT:ICF"],
            });

            return new LinkerInvocation("lld-link", args.ToArray());
        }

        // llvm-lib merges the contents of any libraries passed to it into the output library
        args.Add($"-out:{outputPath}");
        return new LinkerInvocation("llvm-lib", args.ToArray());
    }

    private static LinkerInvocation GetLinuxLinkerInvocation(
        CompileOptions compileOptions,
        string objectPath,
        string[] libraryPaths,
        TargetPlatform platform)
    {
        if (compileOptions.OutputType == OutputType.Exe)
        {
            // The C compiler driver is used to link, as it knows where the C runtime start files and libc live
            // Code is compiled with the static relocation model, which can't go into a position independent executable
            var args = new List<string> { objectPath };

            // Libraries can depend on each other in any order, so let the linker search them repeatedly
            if (libraryPaths.Length > 0)
            {
                args.Add("-Wl,--start-group");
                args.AddRange(libraryPaths);
                args.Add("-Wl,--end-group");
            }

            args.AddRange(["-lm", "-o", Path.Combine("bin", platform.ExecutableFileName(compileOptions.Name))]);
            if (compileOptions.DebugSymbols)
            {
                args.Add("-g");
            }

            return new LinkerInvocation(GetToolFromEnvironment("CC", "cc"), args.ToArray());
        }

        // To match llvm-lib on Windows, the contents of any libraries are merged into the output library. ar can only
        // do this through an MRI script. MRI scripts can't quote paths, so copy the libraries somewhere with simple
        // names first.
        var script = new StringBuilder();
        script.AppendLine($"create {Path.Combine("bin", platform.StaticLibraryFileName(compileOptions.Name))}");
        script.AppendLine($"addmod {objectPath}");
        for (int i = 0; i < libraryPaths.Length; i++)
        {
            string copiedLibrary = Path.Combine("obj", $"__dependency{i}{platform.StaticLibraryExtension}");
            File.Copy(libraryPaths[i], copiedLibrary, true);
            script.AppendLine($"addlib {copiedLibrary}");
        }

        script.AppendLine("save");
        script.AppendLine("end");

        return new LinkerInvocation(GetToolFromEnvironment("AR", "ar"), ["-M"], script.ToString());
    }

    private static string GetToolFromEnvironment(string variable, string fallback)
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static void RunLinker(ILogger logger, LinkerInvocation invocation)
    {
        var startInfo = new ProcessStartInfo
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = invocation.StandardInput != null,
            FileName = invocation.FileName,
        };

        foreach (string argument in invocation.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var p = new Process { StartInfo = startInfo };

        try
        {
            p.Start();
        }
        catch(Exception e)
        {
            logger.LogError($"Could not run the linker '{invocation.FileName}': {e.Message}");
            return;
        }

        if (invocation.StandardInput != null)
        {
            p.StandardInput.Write(invocation.StandardInput);
            p.StandardInput.Close();
        }

        // Read both streams concurrently, so that a full buffer on one can't deadlock the linker
        Task<string> standardErrorTask = p.StandardError.ReadToEndAsync();
        string standardOutput = p.StandardOutput.ReadToEnd();
        string standardError = standardErrorTask.Result;
        p.WaitForExit();

        if (!string.IsNullOrWhiteSpace(standardOutput))
        {
            logger.Log(standardOutput);
        }

        if (!string.IsNullOrWhiteSpace(standardError))
        {
            logger.LogError(standardError);
        }
        else if (p.ExitCode != 0)
        {
            logger.LogError($"The linker '{invocation.FileName}' failed with exit code {p.ExitCode}.");
        }
    }

    private static void OutputManifest(
        ILogger logger,
        ModuleRegistry moduleRegistry,
        string applicationName,
        ApplicationVersion applicationVersion,
        IncludedLibrary[] includedLibraries)
    {
        var sw = Stopwatch.StartNew();

        var writer = new ByteWriter();
        moduleRegistry.SerialiseToManifest(writer, applicationName, applicationVersion, includedLibraries, ManifestVersion);
        File.WriteAllBytes(Path.Combine("bin", $"{applicationName}.raptormanifest"), writer.ToArray());

        logger.Log($"Manifest output in {sw.ElapsedMilliseconds}ms.");
    }
}
