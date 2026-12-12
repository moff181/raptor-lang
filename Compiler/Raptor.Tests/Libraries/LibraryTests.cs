using Raptor.Compilation;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.Meta;

namespace Raptor.Tests.Libraries;

[TestFixture]
public class LibraryTests
{
    [TestCase("Function", "5\n")]
    [TestCase("OptionalParams", "5, 6\n5, 20\n1, 2\ngeneric: 7\ngeneric: 8\n")]
    [TestCase("OptionalParamsOverloaded", "i32: 7\nbool: true\nbool: false\n")]
    [TestCase("OptionalParamsStructDefault", "5, 6\n1, 2\n")]
    [TestCase("AccessGetField", "5, 10\n")]
    [TestCase("AccessPubField", "5, 10\n")]
    [TestCase("AccessPubFieldAndMutate", "4, 9\n")]
    [TestCase("Struct", "5, 10\n5, 10\n")]
    [TestCase("StructValueCopies", "5\n5\n")]
    [TestCase("Context", "test\n0.1.2-prerelease\n")]
    [TestCase("UnsafeFunctionInsideUnsafe", "5\n")]
    [TestCase("OverloadOnPointerMutability", "i32*\ni32 mut*\n")]
    [TestCase("Enum", "5, 10\n5, 10\n")]
    [TestCase("EnumValues", "100\n200\n")]
    [TestCase("EnumValueCopies", "5\n5\n")]
    [TestCase("ConstraintExportedMet", "5\n")]
    [TestCase("GenericEnumPubGenericTypeFromCallingModule", "Integer value: 100\nDone\n")]
    [TestCase("GenericEnumPrivateGenericTypeFromCallingModule", "Integer value: 200\nDone\n")]
    [TestCase("GenericStructPubGenericTypeFromCallingModule", "Integer value: 100\nDone\n")]
    [TestCase("GenericStructPrivateGenericTypeFromCallingModule", "Integer value: 200\nDone\n")]
    [TestCase("GenericFunctionPrivateGenericTypeFromCallingModule", "Here's an arbitrary number: 42\nDone\n")]
    [TestCase("GenericFunctionPubGenericTypeFromCallingModule", "Done\n")]
    [TestCase("FunctionPointersInLibrary", "50\n")]
    [TestCase("GenericEnumUsedInBothLibraryAndExe", "Wrapped value: 10\n")]
    [TestCase("GenericStructUsedInBothLibraryAndExe", "Wrapped value: 20\n")]
    [TestCase("GenericFunctionUsedInBothLibraryAndExe", "Wrapped value: 30\nWrapped value: 40\n")]
    [TestCase("OperatorOverload", "4, 6\n")]
    [TestCase("Slices", "1\n2\n3\n")]
    [TestCase("VarargsFunction", "1\n2\n3\n")]
    [TestCase("GenericFunctionVarargs", "Count: 3 \nDone\n")]
    [TestCase("ExportedGenericFunctionAccessPrivate", "Print: 42\nGeneric\nPrint i32: 43\n")]
    [TestCase("GlobalVariables", "5\n6.530000\n5, 10\n")]
    [TestCase("GenericFunctionCallPrivateGenericFunction", "5\n")]
    [TestCase("DefaultValues", "1, 2\n1, 20\n")]
    [TestCase("ShorthandDefaultValues", "1, 2\n1, 20\n")]
    public void TestResult(string folderName, string result)
    {
        string libFile = FullPath(folderName, "Lib.raptor");

        try
        {
            BuildLog[] libBuildLogs = TestRunner.Compile([libFile], OutputType.Lib, name: "testLib");
            Assert.IsEmpty(libBuildLogs);

            TestRunner.PersistLibrary();

            string exeFile = FullPath(folderName, "Exe.raptor");
            TestRunner.TestResult([exeFile], result, ["testLib"]);

            TidyUp(folderName);
        }
        catch (Exception)
        {
            TidyUp(folderName);
            throw;
        }
    }

    [TestCase("FunctionNotExported", LogRepo.UnknownFunction)]
    [TestCase("AccessGetFieldAndMutate", LogRepo.InvalidMutation)]
    [TestCase("AccessPrivateField", LogRepo.InaccessibleField)]
    [TestCase("StructNotExported", LogRepo.InaccessibleType)]
    [TestCase("UnsafeFunctionOutsideUnsafe", LogRepo.UseUnsafeFunctionOutsideUnsafe)]
    [TestCase("EnumNotExported", LogRepo.InaccessibleType)]
    [TestCase("ConstraintExportedNotMet", LogRepo.InvalidGenericArgument)]
    [TestCase("ConstraintNotExportedMet", LogRepo.InaccessibleConstraint)]
    [TestCase("ConstraintNotExportedNotMet", LogRepo.InaccessibleConstraint)]
    [TestCase("GenericFunctionFromDifferentModulePrivate", LogRepo.UnknownFunction)]
    [TestCase("GenericStructOtherModuleConstraintNotMet", LogRepo.InvalidGenericArgument)]
    [TestCase("GenericEnumOtherModuleConstraintNotMet", LogRepo.InvalidGenericArgument)]
    [TestCase("GenericFunctionOtherModuleConstraintNotMet", LogRepo.InvalidGenericArgument)]
    [TestCase("GlobalVariablesNotExported", LogRepo.UnknownVariableOrFunction)]
    public void TestExeErrors(string folderName, params string[] errors)
    {
        string libFile = FullPath(folderName, "Lib.raptor");

        try
        {
            BuildLog[] libBuildLogs = TestRunner.Compile([libFile], OutputType.Lib, name: "testLib");
            Assert.IsEmpty(libBuildLogs);

            TestRunner.PersistLibrary();

            string exeFile = FullPath(folderName, "Exe.raptor");
            TestRunner.TestErrors([exeFile], errors, OutputType.Exe, ["testLib"]);

            TidyUp(folderName);
        }
        catch (Exception)
        {
            TidyUp(folderName);
            throw;
        }
    }

    [TestCase("MainModuleInLibrary", LogRepo.MainModuleInLibrary)]
    [TestCase("ReturnTypeNotExported", LogRepo.ExportedFunctionRequiresExportedTypes)]
    [TestCase("ReturnTypeNotExportedPointer", LogRepo.ExportedFunctionRequiresExportedTypes)]
    [TestCase("ArgumentTypeNotExported", LogRepo.ExportedFunctionRequiresExportedTypes)]
    [TestCase("ArgumentTypeNotExportedPointer", LogRepo.ExportedFunctionRequiresExportedTypes)]
    [TestCase("ModuleNameDoesNotMatchLibraryName", LogRepo.InvalidModuleName)]
    [TestCase("GlobalVariableTypeNotExported", LogRepo.ExportedGlobalVariableRequiresExportedType)]
    public void TestLibErrors(string folderName, params string[] errors)
    {
        string libFile = FullPath(folderName, "Lib.raptor");

        try
        {
            TestRunner.TestErrors([libFile], errors, OutputType.Lib, name: "testLib");
            TidyUp(folderName);
        }
        catch (Exception)
        {
            TidyUp(folderName);
            throw;
        }
    }

    [TestCase("GenericEnumGenericTypeFromOtherModule", "Integer value: 100\nDone\n")]
    [TestCase("GenericStructGenericTypeFromOtherModule", "Integer value: 100\nDone\n")]
    [TestCase("GenericFunctionGenericTypeFromOtherModule", "Done\n")]
    public void GenericTypeFromOtherModule(string dir, string expectedResult)
    {
        try
        {
            string lib = FullPath(dir, "Lib.raptor");

            BuildLog[] libBuildLogs = TestRunner.Compile([lib], OutputType.Lib, name: "testLib");
            Assert.IsEmpty(libBuildLogs);
            
            TestRunner.PersistLibrary();

            string exe1 = FullPath(dir, "Exe1.raptor");
            string exe2 = FullPath(dir, "Exe2.raptor");
            string exe3 = FullPath(dir, "Exe3.raptor");

            TestRunner.TestResult([exe1, exe2, exe3], expectedResult, ["testLib"]);

            TidyUp(dir);
        }
        catch (Exception)
        {
            TidyUp(dir);
            throw;
        }
    }

    [Test]
    public void TransitiveDependencyLoadsSuccessfully()
    {
        const string dir = "TransitiveDependency";

        try
        {
            CompileAndPersistLib(dir, "BaseLib.raptor", "baseLib");
            CompileAndPersistLib(dir, "MiddleLib.raptor", "middleLib", ["baseLib"]);

            TestRunner.TestResult(
                [FullPath(dir, "Exe.raptor")],
                "20\n",
                ["baseLib", "middleLib"]);
        }
        finally
        {
            TidyUp("baseLib");
            TidyUp("middleLib");
        }
    }

    [Test]
    public void TransitiveDependencyChainLoadsSuccessfully()
    {
        const string dir = "TransitiveDependencyChain";

        try
        {
            CompileAndPersistLib(dir, "BaseLib.raptor", "baseLib");
            CompileAndPersistLib(dir, "MiddleLib.raptor", "middleLib", ["baseLib"]);
            CompileAndPersistLib(dir, "TopLib.raptor", "topLib", ["baseLib", "middleLib"]);

            TestRunner.TestResult(
                [FullPath(dir, "Exe.raptor")],
                "20\n",
                ["baseLib", "middleLib", "topLib"]);
        }
        finally
        {
            TidyUp("baseLib");
            TidyUp("middleLib");
            TidyUp("topLib");
        }
    }

    [Test]
    public void TransitiveDependencyMissingDependency()
    {
        const string dir = "TransitiveDependency";

        try
        {
            CompileAndPersistLib(dir, "BaseLib.raptor", "baseLib");
            CompileAndPersistLib(dir, "MiddleLib.raptor", "middleLib", ["baseLib"]);

            TestRunner.TestErrors(
                [FullPath(dir, "Exe.raptor")],
                [LogRepo.MissingLibraryDependency],
                libraries: ["middleLib"]);
        }
        finally
        {
            TidyUp("baseLib");
            TidyUp("middleLib");
        }
    }

    [Test]
    public void TransitiveDependencyIncompatibleVersion()
    {
        const string dir = "TransitiveDependency";

        try
        {
            CompileAndPersistLib(dir, "BaseLib.raptor", "baseLib");

            var baseLibDependency = new IncludedLibrary(
                "baseLib",
                new ApplicationVersion(1, 0, 0, string.Empty),
                new ApplicationVersion(1, 99, 99, string.Empty),
                LibrarySource.Raptor);

            BuildLog[] middleLibLogs = TestRunner.Compile(
                [FullPath(dir, "MiddleLib.raptor")],
                OutputType.Lib,
                includedLibraries: [baseLibDependency],
                name: "middleLib");
            Assert.IsEmpty(middleLibLogs);

            TestRunner.PersistLibrary("middleLib");

            TestRunner.TestErrors(
                [FullPath(dir, "Exe.raptor")],
                [LogRepo.IncompatibleLibraryDependencies],
                libraries: ["baseLib", "middleLib"]);
        }
        finally
        {
            TidyUp("baseLib");
            TidyUp("middleLib");
        }
    }

    [Test]
    public void SharedTransitiveDependencyLoadsSuccessfully()
    {
        const string dir = "SharedTransitiveDependency";

        try
        {
            CompileAndPersistLib(dir, "BaseLib.raptor", "baseLib");
            CompileAndPersistLib(dir, "LibA.raptor", "libA", ["baseLib"]);
            CompileAndPersistLib(dir, "LibB.raptor", "libB", ["baseLib"]);

            TestRunner.TestResult(
                [FullPath(dir, "Exe.raptor")],
                "11\n12\n11\n",
                ["baseLib", "libA", "libB"]);
        }
        finally
        {
            TidyUp("baseLib");
            TidyUp("libA");
            TidyUp("libB");
        }
    }

    [Test]
    public void SharedGenericTypeAcrossLibraries()
    {
        const string dir = "SharedGenericType";

        try
        {
            CompileAndPersistLib(dir, "BaseLib.raptor", "baseLib");
            CompileAndPersistLib(dir, "LibA.raptor", "libA", ["baseLib"]);
            CompileAndPersistLib(dir, "LibB.raptor", "libB", ["baseLib"]);

            TestRunner.TestResult(
                [FullPath(dir, "Exe.raptor")],
                "1\n2\n1\n",
                ["baseLib", "libA", "libB"]);
        }
        finally
        {
            TidyUp("baseLib");
            TidyUp("libA");
            TidyUp("libB");
        }
    }

    private static void CompileAndPersistLib(string dir, string fileName, string libName, string[]? dependencies = null)
    {
        BuildLog[] buildLogs = TestRunner.Compile(
            [Path.Combine("Libraries", dir, fileName)],
            OutputType.Lib,
            libraries: dependencies,
            name: libName);
        Assert.IsEmpty(buildLogs);
        TestRunner.PersistLibrary(libName);
    }

    private string FullPath(string folder, string fileName)
    {
        return Path.Combine("Libraries", folder, fileName);
    }

    private static void TidyUp(string folderName)
    {
        var platform = TargetPlatform.DetectHost();
        File.Delete(platform.StaticLibraryFileName(folderName));
        File.Delete($"{folderName}.raptormanifest");
        File.Delete($"{folderName}.pdb");
        File.Delete(platform.ObjectFileName(folderName));
    }
}
