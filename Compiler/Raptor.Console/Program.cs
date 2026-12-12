using Raptor.Compilation;
using Raptor.Compilation.BuildLogging;
using Raptor.Compilation.Meta;
using System.Diagnostics;

namespace Raptor.Console;

internal class Program
{
    public static void Main(string[] args)
    {
        var logger = new Logger(string.Empty);

        if (args.Length > 0 && args[0].ToLower() == "/new")
        {
            ProjectCreator.Create(args, logger);
            return;
        }

        var files = new List<string>();
        var flags = new Dictionary<string, string>();
        var switches = new List<string>();

        foreach (string current in args)
        {
            (string, string)? flag = ParseCommandLineFlag(current);
            if (flag != null)
            {
                if(flags.ContainsKey(flag.Value.Item1))
                {
                    logger.LogError($"Duplicate flag detected: {flag.Value.Item1}");
                    return;
                }

                flags.Add(flag.Value.Item1, flag.Value.Item2);
                continue;
            }

            string? @switch = ParseSwitch(current);
            if(@switch != null)
            {
                if(switches.Contains(@switch))
                {
                    logger.LogError($"Duplicate switch detected: {@switch}");
                    return;
                }

                switches.Add(@switch);
                continue;
            }

            files.Add(current);
        }

        bool withInternals = !GetOr(flags, "noInternals", false, logger);
        bool withStandardLibrary = !GetOr(flags, "noStandardLibrary", false, logger);
        bool debugSymbols = GetOr(flags, "debugSymbols", false, logger);
        bool unsafeExtern = !GetOr(flags, "noUnsafeExtern", false, logger);
        bool emitIiToFile = GetOr(flags, "emitIiToFile", false, logger);

        bool isMetaProgram = switches.Any(x => x.ToLower() == "meta");

        if(switches.Any(x => x.ToLower() == "new"))
        {
            logger.LogError("The '/new' switch must be the first argument.");
            return;
        }

        string outputName = GetOr(flags, "outputName", "RaptorProgram");
        OutputType outputType = GetOr(flags, "outputType", OutputType.Exe, logger);

        logger = isMetaProgram
            ? new Logger("Meta")
            : new Logger(outputName);

        var libraries = new List<IncludedLibrary>();
        if(withInternals)
        {
            libraries.Add(
                new IncludedLibrary("internals", ApplicationVersion.Min, ApplicationVersion.Max, LibrarySource.Raptor));
        }

        if (withStandardLibrary)
        {
            libraries.Add(
                new IncludedLibrary("Raptor", ApplicationVersion.Min, ApplicationVersion.Max, LibrarySource.Raptor));
        }

        Stopwatch sw = Stopwatch.StartNew();

        var allFlags = new Dictionary<string, string>();
        allFlags.Add("outputName", outputName);
        allFlags.Add("outputType", outputType.ToString());
        allFlags.Add("debugSymbols", debugSymbols.ToString().ToLower());
        allFlags.Add("noUnsafeExtern", (!unsafeExtern).ToString().ToLower());

        TargetPlatform platform = TargetPlatform.DetectHost();

#if !DEBUG
        try
        {
#endif
            Compiler.Compile(
                new CompileOptions(
                    files.ToArray(),
                    OptimisationLevel.None,
                    outputType,
                    libraries.ToArray(),
                    outputName,
                    new ApplicationVersion(0, 1, 2, "prerelease"),
                    debugSymbols,
                    unsafeExtern,
                    isMetaProgram,
                    allFlags,
                    emitIiToFile),
                logger,
                null,
                new Dictionary<string, string>(),
                platform);
#if !DEBUG
        }
        catch (CompilerException e)
        {
            logger.LogError($"A fatal error was detected during compilation: {e.Message}.");
        }
        catch(Exception)
        {
            logger.LogError("A fatal error was detected during compilation.");
        }
#endif

        new Logger(string.Empty).LogSuccess($"Overall compilation completed in {sw.ElapsedMilliseconds}ms.");
    }

    private static OutputType GetOr(Dictionary<string, string> flags, string key, OutputType defaultValue, ILogger logger)
    {
        string value = GetOr(flags, key, defaultValue.ToString());

        if (Enum.TryParse(value, out OutputType result))
        {
            return result;
        }

        logger.LogWarning($"Invaid value for flag '{key}'. Expected 'Exe' or 'Lib'. Defaulting to '{defaultValue}'");
        return defaultValue;
    }

    private static bool GetOr(Dictionary<string, string> flags, string key, bool defaultValue, ILogger logger)
    {
        string value = GetOr(flags, key, defaultValue ? "true" : "false");

        if (bool.TryParse(value, out bool result))
        {
            return result;
        }

        logger.LogWarning($"Invaid value for flag '{key}'. Expected 'true' or 'false'. Defaulting to '{defaultValue}'");
        return defaultValue;
    }

    private static string GetOr(Dictionary<string, string> flags, string key, string defaultValue)
    {
        foreach (KeyValuePair<string, string> pair in flags)
        {
            if(pair.Key.ToLower() == key.ToLower())
            {
                return pair.Value;
            }
        }

        return defaultValue;
    }

    private static (string, string)? ParseCommandLineFlag(string arg)
    {
        if(!arg.StartsWith('-'))
        {
            return null;
        }

        arg = arg.Substring(1);

        if(!arg.Contains(':'))
        {
            return (arg, "true");
        }

        string[] split = arg.Split(':');
        
        string name = split[0];
        string value = split[1];

        return (name, value);
    }

    private static string? ParseSwitch(string arg)
    {
        if(!arg.StartsWith('/'))
        {
            return null;
        }

        return arg.Substring(1);
    }
}
