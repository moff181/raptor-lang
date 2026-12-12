using Raptor.Compilation;
using Raptor.Compilation.BuildLogging;

namespace Raptor.Tests.Meta;

[TestFixture]
public class MetaTests
{
    [TestCase("Line", "7")]
    [TestCase("FileName", "FileName.raptor")]
    [TestCase("Function", "Main")]
    [TestCase("MetaIfTrue", "Hello\n")]
    [TestCase("MetaIfFalse", "World\n")]
    [TestCase("MetaIfHasNoScopeTrue", "Hello\n")]
    [TestCase("MetaIfHasNoScopeFalse", "World\n")]
    [TestCase("MetaIfBasicBinOps", "Hello\n")]
    [TestCase("MetaIfInvert", "World\n")]
    [TestCase("MetaIfReflectionPrimitive", "PrimitiveReflection\n")]
    [TestCase("MetaIfReflectionStruct", "StructReflection\n")]
    [TestCase("Sizeof", "4\n8\n0\n16\n")]
    [TestCase("Default", "x: 0\nptr: 0\nslice: 0\n0\nDone\n")]
    [TestCase("MetaIfEnumComparison", "One == One\n")]
    public void TestResult(string file, string result)
    {
        TestRunner.TestResult([Path.Combine("Meta/Scripts", $"{file}.raptor")], result);
    }

    [TestCase("FunctionOutsideFunction", LogRepo.ExprAtWrongLevel, LogRepo.ExprAtWrongLevel)]
    [TestCase("MetaIfReflectionPrimitiveSizeUnavailable", LogRepo.FieldNotAvailableAtCompileTime, LogRepo.ValueNotMeta)]
    [TestCase("MetaIfReflectionPrimitiveKindUnavailable", LogRepo.FieldNotAvailableAtCompileTime, LogRepo.ValueNotMeta)]
    [TestCase("MetaIfReflectionStructSizeUnavailable", LogRepo.FieldNotAvailableAtCompileTime, LogRepo.ValueNotMeta)]
    [TestCase("MetaIfReflectionStructKindUnavailable", LogRepo.FieldNotAvailableAtCompileTime, LogRepo.ValueNotMeta)]
    [TestCase("DefaultOutsideUnsafe", LogRepo.DefaultOutsideUnsafe)]
    public void TestError(string file, params string[] errors)
    {
        TestRunner.TestErrors([Path.Combine("Meta/Scripts", $"{file}.raptor")], errors);
    }

    [Test]
    public void TestFilePath()
    {
        string partialPath = Path.Combine("Meta/Scripts/FilePath.raptor");
        TestRunner.TestResult([partialPath], Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../", partialPath)));
    }

    [TestCase("Info", "Done", BuildLogLevel.Info, "This is some info")]
    [TestCase("Warn", "Done", BuildLogLevel.Warn, "This is a warning")]
    public void TestResultWithLog(string fileName, string result, BuildLogLevel logLevel, string logDescription)
    {
        BuildLog[] buildLogs = TestRunner.TestResult([Path.Combine("Meta/Scripts", $"{fileName}.raptor")], result);

        Assert.AreEqual(1, buildLogs.Length);

        BuildLog log = buildLogs[0];
        Assert.AreEqual(LogRepo.MetaLog, log.Code);
        Assert.AreEqual(logLevel, log.LogType);
        Assert.AreEqual(logDescription, log.Description);
    }

    [Test]
    public void TestErrorWithLog()
    {
        BuildLog[] buildLogs = TestRunner.TestErrors([Path.Combine("Meta/Scripts/Error.raptor")], [LogRepo.MetaLog]);

        Assert.AreEqual(1, buildLogs.Length);

        BuildLog log = buildLogs[0];
        Assert.AreEqual("This is an error", log.Description);
    }

    [Test]
    public void TestNonBuildLog()
    {
        var logger = new StoreLogger();
        BuildLog[] buildLogs = TestRunner.TestResult([Path.Combine("Meta/Scripts/Log.raptor")], "Done", logger: logger);

        Assert.AreEqual(0, buildLogs.Length);
        Assert.AreEqual(1, logger.StringLogs.Count(x => x == "Hello, world!"));
    }

    [Test]
    public void Os()
    {
        var platform = TargetPlatform.DetectHost();
        string result = platform.OperatingSystem.ToString() + "\n";
        TestRunner.TestResult([Path.Combine("Meta/Scripts", $"Os.raptor")], result + result);
    }
}
