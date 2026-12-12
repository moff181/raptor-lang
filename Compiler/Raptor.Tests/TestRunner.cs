using Raptor.Compilation;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.Meta;
using System.Diagnostics;

namespace Raptor.Tests;

public static class TestRunner
{
    public static BuildLog[] TestResult(
        string[] files,
        string result,
        string[]? libraries = null,
        StoreLogger? logger = null,
        string? arguments = null,
        bool isMetaProgram = false,
        bool includeStandardLibrary = false)
    {
        var platform = TargetPlatform.DetectHost();
        string exeName = platform.ExecutableFileName("test");

        // Meta programs compile the final project in the directory of the meta program, then restore the working directory
        string projectDirectory = isMetaProgram
            ? GetProjectDirectory(files[0])
            : Environment.CurrentDirectory;

        try
        {
            BuildLog[] buildLogs = Compile(
                files,
                libraries: libraries,
                logger: logger,
                isMetaProgram: isMetaProgram,
                includedLibraries: includeStandardLibrary
                    ? [new IncludedLibrary("Raptor", ApplicationVersion.Min, ApplicationVersion.Max, LibrarySource.Raptor)]
                    : null);

            var errors = buildLogs.Where(x => x.LogType == BuildLogLevel.Error);
            Assert.AreEqual(
                0,
                errors.Count(),
                $"Test failed with {errors.Count()} errors: {string.Join('\n', buildLogs.Select(x => $"{x.Code} - {x.Description}"))}");

            string expected = result.Replace("\r\n", "\n");
            string actual = Run(Path.Combine(projectDirectory, "bin", exeName), arguments ?? string.Empty);

            Assert.AreEqual(expected, actual);
            return buildLogs;
        }
        catch
        {
            throw;
        }
        finally
        {
            // Without an extension (e.g. on Linux) the name can clash with a directory, such as a project called "test"
            if (File.Exists(exeName))
            {
                File.Delete(exeName);
            }

            if (isMetaProgram)
            {
                CleanProjectDirectory(projectDirectory, deleteGeneratedFiles: false);
            }
        }
    }

    public static BuildLog[] TestErrors(
        string[] files,
        string[] expectedErrors,
        OutputType outputType = OutputType.Exe,
        string[]? libraries = null,
        bool unsafeExtern = false,
        bool isMetaProgram = false,
        string name = "test")
    {
        BuildLog[] buildLogs = Compile(files, outputType, libraries, unsafeExtern: unsafeExtern, isMetaProgram: isMetaProgram, name: name);
        string[] errorCodes = buildLogs.Select(x => x.Code).ToArray();

        Assert.AreEqual(expectedErrors.Length, errorCodes.Length);
        for (int i = 0; i < errorCodes.Length; i++)
        {
            Assert.AreEqual(expectedErrors[i], errorCodes[i]);
        }

        return buildLogs;
    }

    public static BuildLog[] Compile(
        string[] files,
        OutputType outputType = OutputType.Exe,
        string[]? libraries = null,
        StoreLogger? logger = null,
        bool unsafeExtern = false,
        bool isMetaProgram = false,
        string name = "test",
        ApplicationVersion? version = null,
        IncludedLibrary[]? includedLibraries = null)
    {
        logger ??= new StoreLogger();

        var libs = new List<IncludedLibrary>();
        libs.Add(new IncludedLibrary("internals", ApplicationVersion.Min, ApplicationVersion.Max, LibrarySource.Raptor));
        if (includedLibraries != null)
        {
            libs.AddRange(includedLibraries);
        }
        else if (libraries != null)
        {
            libs.AddRange(
                libraries.Select(
                    x => new IncludedLibrary(x, ApplicationVersion.Min, ApplicationVersion.Max, LibrarySource.Raptor)));
        }

        // TODO: disabling for now for speed of running tests, but probably worth re-enabling later
        const bool debugSymbols = false;

        var compileOptions = new CompileOptions(
            files.Select(GetTestFile).ToArray(),
            OptimisationLevel.None,
            outputType,
            libs.ToArray(),
            name,
            version ?? new ApplicationVersion(0, 1, 2, "prerelease"),
            debugSymbols,
            unsafeExtern,
            isMetaProgram,
            new Dictionary<string, string>(),
            false);

        Compiler.Compile(compileOptions, logger, null, new Dictionary<string, string>(), TargetPlatform.DetectHost());

        return logger.BuildLogs.ToArray();
    }

    public static void PersistLibrary(string name = "testLib", string? projectDirectory = null)
    {
        projectDirectory ??= Environment.CurrentDirectory;

        var platform = TargetPlatform.DetectHost();
        string libFileName = platform.StaticLibraryFileName(name);
        string libPath = Path.Combine(projectDirectory, libFileName);
        string manifestPath = Path.Combine(projectDirectory, $"{name}.raptormanifest");

        File.Delete(libPath);
        File.Delete(manifestPath);
        File.Copy(Path.Combine(projectDirectory, "bin", libFileName), libPath);
        File.Copy(Path.Combine(projectDirectory, "bin", $"{name}.raptormanifest"), manifestPath);
    }

    public static string GetProjectDirectory(string metaProgramFile)
    {
        return Path.GetDirectoryName(Path.GetFullPath(GetTestFile(metaProgramFile)))
            ?? throw new InvalidOperationException($"Could not get directory of '{metaProgramFile}'.");
    }

    public static void CleanProjectDirectory(string directory, bool deleteGeneratedFiles = true)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (string subDirectory in new[] { "bin", "obj" })
        {
            string path = Path.Combine(directory, subDirectory);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }

        File.Delete(Path.Combine(directory, "meta.ii"));

        if (!deleteGeneratedFiles)
        {
            return;
        }

        foreach (string file in Directory.GetFiles(directory))
        {
            if (!file.EndsWith(".raptor", StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(file);
            }
        }
    }

    private static string GetTestFile(string partialPath)
    {
        return Path.Combine("../../../../Raptor.Tests/", partialPath);
    }

    private static string Run(string exePath, string arguments)
    {
        var p = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                FileName = exePath,
                Arguments = arguments,
            }
        };
        p.Start();
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();

        File.Delete(exePath);

        return output.Replace("\r\n", "\n");
    }
}
