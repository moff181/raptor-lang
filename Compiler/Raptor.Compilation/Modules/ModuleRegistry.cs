using Raptor.Compilation.Ast.Abstractions;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.LlvmWrappers;
using Raptor.Compilation.Manifests;
using Raptor.Compilation.Utility;
using Raptor.Compilation.Variables;
using System.Collections.Concurrent;

namespace Raptor.Compilation.Modules;

public class ModuleRegistry
{
    private readonly ConcurrentDictionary<string, Module> _modules = new();
    private readonly List<PartiallyGeneratedGenericType> _partiallyGeneratedGenericStructs = new();
    private readonly List<PartiallyGeneratedGenericFunction> _partiallyGeneratedGenericFuncs = new();
    private readonly List<PartiallyGeneratedArray> _partiallyGeneratedArrays = new();

    // Use of this is expected to come with an error.
    public readonly TypeRef Unknown = TypeRef.Primitive("unknown", TypeVariety.Void);

    public ModuleRegistry(BaseModule baseModule)
    {
        BaseModule = baseModule;
        _modules.GetOrAdd(string.Empty, baseModule);
        Primitives = new Primitives();
        ExternCFunctions = new();
    }

    public BaseModule BaseModule { get; }

    public Primitives Primitives { get; }

    public Function GetStackSave() => BaseModule.GetStackSave(this);

    public Function GetStackRestore() => BaseModule.GetStackRestore(this);

    public Dictionary<string, Function> ExternCFunctions { get; }

    public Module Get(string name, bool isDeclaration)
    {
        Module mod = _modules.GetOrAdd(name, _ => new Module(new ModuleName(name)));

        if (isDeclaration)
        {
            mod.Declared = true;
        }

        return mod;
    }

    public void ValidateAllModulesDeclared()
    {
        foreach (KeyValuePair<string, Module> pair in _modules)
        {
            if (pair.Value.Declared)
            {
                continue;
            }

            foreach (BuildState usingLocation in pair.Value.UsingLocations)
            {
                usingLocation.Add(LogRepo.UndeclaredModule, $"Unknown module: '{pair.Key}'.");
            }
        }
    }

    public void FinaliseTypeSizes(BuildState buildState, LlvmInfo llvmInfo)
    {
        var allTypes = new Dictionary<TypeRef, Struct>();
        foreach(Module module in _modules.Values)
        {
            Dictionary<TypeRef, Struct> types = module.GetAllTypes();
            foreach(KeyValuePair<TypeRef, Struct> pair in types)
            {
                allTypes.Add(pair.Key, pair.Value);
            }
        }

        foreach (Module module in _modules.Values)
        {
            module.FinaliseTypeSizes(buildState, llvmInfo, allTypes, this);
        }
    }

    public void RegisterPartiallyGeneratedGenericStruct(PartiallyGeneratedGenericType partiallyGeneratedGenericType)
    {
        _partiallyGeneratedGenericStructs.Add(partiallyGeneratedGenericType);
    }

    public void RegisterPartiallyGeneratedGenericFunction(PartiallyGeneratedGenericFunction partiallyGeneratedGenericFunc)
    {
        _partiallyGeneratedGenericFuncs.Add(partiallyGeneratedGenericFunc);
    }

    public void RegisterPartiallyGeneratedArray(PartiallyGeneratedArray partiallyGeneratedArray)
    {
        _partiallyGeneratedArrays.Add(partiallyGeneratedArray);
    }

    public void AnalysePartiallyGenerated(bool unsafeExtern, ReflectionRepo reflectionRepo, TargetPlatform platform)
    {
        // The length of this may change during the analysis
        for (int i = 0; i < _partiallyGeneratedGenericStructs.Count; i++)
        {
            _partiallyGeneratedGenericStructs[i].Analyse(
                new VariableInfos(),
                UnsafeFlag.None,
                unsafeExtern,
                reflectionRepo,
                platform);
        }

        // The length of this may change during the analysis
        for (int i = 0; i < _partiallyGeneratedGenericFuncs.Count; i++)
        {
            _partiallyGeneratedGenericFuncs[i].Analyse(
                new VariableInfos(),
                UnsafeFlag.None,
                unsafeExtern,
                reflectionRepo,
                platform);
        }
    }

    public void CodeGenPartiallyGeneratedGenericStructs(
        IrBuilder builder,
        LlvmInfo llvmInfo,
        StringRepo stringRepo,
        ReflectionRepo reflectionRepo)
    {
        foreach (var partiallyGeneratedGenericStruct in _partiallyGeneratedGenericStructs)
        {
            partiallyGeneratedGenericStruct.CodeGen(builder, llvmInfo, new Scope(), stringRepo, reflectionRepo);
        }

        foreach (var partiallyGeneratedGenericFunc in _partiallyGeneratedGenericFuncs)
        {
            partiallyGeneratedGenericFunc.CodeGen(builder, llvmInfo, new Scope(), stringRepo, reflectionRepo);
        }

        foreach (var partiallyGeneratedArray in _partiallyGeneratedArrays)
        {
            partiallyGeneratedArray.CodeGen(builder, llvmInfo, stringRepo);
        }
    }

    public void SerialiseToManifest(
        ByteWriter writer,
        string applicationName,
        ApplicationVersion version,
        IncludedLibrary[] includedLibraries,
        int manifestVersion)
    {
        writer.WriteInt(manifestVersion);

        writer.WriteString(applicationName);

        writer.WriteInt(version.Major);
        writer.WriteInt(version.Minor);
        writer.WriteInt(version.Patch);
        writer.WriteString(version.Description);

        writer.WriteInt(includedLibraries.Length);
        foreach(IncludedLibrary lib in includedLibraries)
        {
            writer.WriteString(lib.Name);

            writer.WriteInt(lib.MinimumVersion.Major);
            writer.WriteInt(lib.MinimumVersion.Minor);
            writer.WriteInt(lib.MinimumVersion.Patch);
            writer.WriteString(lib.MinimumVersion.Description);

            writer.WriteInt(lib.MaximumVersion.Major);
            writer.WriteInt(lib.MaximumVersion.Minor);
            writer.WriteInt(lib.MaximumVersion.Patch);
            writer.WriteString(lib.MaximumVersion.Description);

            writer.WriteInt((int)lib.Source);
        }

        Struct[] exportedStructs = _modules.Values.SelectMany(x => x.GetAllExportedStructs()).ToArray();
        writer.WriteInt(exportedStructs.Length);
        foreach(Struct currentStruct in exportedStructs)
        {
            writer.WriteString(currentStruct.ModuleName().Name);
            writer.WriteString(currentStruct.Name);
        }

        foreach(Module module in _modules.Values)
        {
            module.Serialise(writer, Primitives);
        }
    }

    public Dictionary<string, TypeRef> LoadLibrary(
        ByteReader reader,
        BuildState buildState,
        Dictionary<string, TypeRef> typeLookupFromDependencies,
        string packageName,
        CompileOptions compileOptions)
    {
        int numberOfStructs = reader.ReadInt();
        var typeLookup = typeLookupFromDependencies.Clone();
        
        for (int i = 0; i < numberOfStructs; i++)
        {
            var moduleName = new ModuleName(reader.ReadString());
            string name = reader.ReadString();

            TypeRef type = TypeRef.Struct(name, moduleName);

            typeLookup.Add(type.FullName, type);
        }

        while(reader.HasNext())
        {
            Module module = Module.Deserialise(reader, packageName, typeLookup, buildState, this, compileOptions);
            _modules.GetOrAdd(module.Name.Name, module);
        }

        return typeLookup;
    }
}
