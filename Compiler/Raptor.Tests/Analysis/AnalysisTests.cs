using Raptor.Compilation;
using Raptor.Compilation.BuildLogging;

namespace Raptor.Tests.Analysis;

[TestFixture]
public class AnalysisTests
{
    private const string OutputFile = "../../../../Raptor.Tests/Analysis/Scripts/analysis_output.txt";

    [Test]
    public void None()
    {
        TestAnalysis(
            "None",
            Lines("None", "  exprType: void", "  line: 0"));
    }

    [Test]
    public void ArrayBulkInit()
    {
        TestAnalysis(
            "ArrayBulkInit",
            Lines(
                "ArrayBulkInit",
                "  exprType: internal-array-3$1$0_3i32",
                "  line: 5",
                "  length: 3",
                "  elementsType: i32",
                "  arrType: internal-array-3$1$0_3i32",
                "  Integer [10]"));
    }

    [Test]
    public void ArrayDirectInit()
    {
        TestAnalysis(
            "ArrayDirectInit",
            Lines(
                "ArrayDirectInit",
                "  exprType: internal-array-3$1$0_3i32",
                "  line: 5",
                "  elementsType: i32",
                "  arrType: internal-array-3$1$0_3i32",
                "  Integer [1]",
                "  Integer [2]",
                "  Integer [3]"));
    }

    [Test]
    public void BinaryBitwise()
    {
        TestAnalysis(
            "BinaryBitwise",
            Lines("BinaryBitwise", "  exprType: i32", "  line: 5", "  op: 0", "  Variable [a]", "  Variable [b]"));
    }

    [Test]
    public void Binary()
    {
        TestAnalysis(
            "Binary",
            Lines("Binary", "  exprType: i32", "  line: 5", "  op: 0", "  Variable [a]", "  Variable [b]"));
    }

    [Test]
    public void BitwiseNot()
    {
        TestAnalysis(
            "BitwiseNot",
            Lines("BitwiseNot", "  exprType: i32", "  line: 5", "  Variable [a]"));
    }

    [Test]
    public void Block()
    {
        TestAnalysis(
            "Block",
            Lines("Block", "  exprType: void", "  line: 6", "  isNewScope: true", "  Integer [1]"));
    }

    [Test]
    public void Bool()
    {
        TestAnalysis(
            "Bool",
            Lines("Bool", "  exprType: bool", "  line: 5", "  value: true"));
    }

    [Test]
    public void Break()
    {
        TestAnalysis(
            "Break",
            Lines("Break", "  exprType: void", "  line: 7"));
    }

    [Test]
    public void Call()
    {
        TestAnalysis(
            "Call",
            Lines(
                "Call",
                "  exprType: void",
                "  line: 5",
                "  provider: Function",
                "    name: Callee",
                "    moduleName: AnalysisTarget",
                "    returnType: void",
                "    accessModifier: 0",
                "    externSource: 0",
                "    isUnsafe: false",
                "    sourcePackage: AnalysisTarget",
                "    line: 5",
                "    arg: context",
                "      type: Context*",
                "    arg: x",
                "      type: i32",
                "  Integer [5]"));
    }

    [Test]
    public void Cast()
    {
        TestAnalysis(
            "Cast",
            Lines("Cast", "  exprType: i64", "  line: 5", "  toCastTo: i64", "  Variable [a]"));
    }

    [Test]
    public void Constraint()
    {
        // TODO: This is a little hacky, and really the issue here is that the type names for the generic constraints are kinda shit
        TestAnalysis(
            "Constraint",
            Lines(
                "Constraint",
                "  exprType: void",
                "  line: 6",
                "  name: Printable",
                "  accessModifier: 0",
                "  genericArgDescription: U",
                "  function: Print",
                "    returnType: void",
                "    arg: context",
                "      type: Context*",
                "    arg: val"),
            true);
    }

    [Test]
    public void Continue()
    {
        TestAnalysis(
            "Continue",
            Lines("Continue", "  exprType: void", "  line: 7"));
    }

    [Test]
    public void Default()
    {
        TestAnalysis(
            "Default",
            Lines("Default", "  exprType: i32", "  line: 7", "  type: i32"));
    }

    [Test]
    public void Defer()
    {
        TestAnalysis(
            "Defer",
            Lines("Defer", "  exprType: void", "  line: 5", "  Call", "    Function [Cleanup]"));
    }

    [Test]
    public void Dereference()
    {
        TestAnalysis(
            "Dereference",
            Lines("Dereference", "  exprType: i32", "  line: 5", "  Variable [p]"));
    }

    [Test]
    public void Enum()
    {
        TestAnalysis(
            "Enum",
            Lines("Enum", "  exprType: void", "  line: 3", "  type: AnalysisTarget.Color"));
    }

    [Test]
    public void EnumComparison()
    {
        TestAnalysis(
            "EnumComparison",
            Lines(
                "EnumComparison",
                "  exprType: bool",
                "  line: 11",
                "  op: 4",
                "  Variable [a]",
                "  Variable [b]"));
    }

    [Test]
    public void EnumInit()
    {
        TestAnalysis(
            "EnumInit",
            Lines(
                "EnumInit",
                "  exprType: AnalysisTarget.Shape",
                "  line: 11",
                "  type: AnalysisTarget.Shape",
                "  variantName: Circle",
                "  field: radius",
                "    Integer [5]"));
    }

    [Test]
    public void Float()
    {
        TestAnalysis(
            "Float",
            Lines("Float", "  exprType: f32", "  line: 5", "  value: 1.5"));
    }

    [Test]
    public void For()
    {
        TestAnalysis(
            "For",
            Lines(
                "For",
                "  exprType: void",
                "  line: 5",
                "  VariableDeclaration [i]",
                "  Integer [0]",
                "  Integer [3]",
                "  Break"));
    }

    [Test]
    public void Function()
    {
        TestAnalysis(
            "Function",
            Lines(
                "Function",
                "  exprType: void",
                "  line: 3",
                "  name: Run",
                "  moduleName: AnalysisTarget",
                "  returnType: i32",
                "  accessModifier: 0",
                "  externSource: 0",
                "  isUnsafe: false",
                "  sourcePackage: AnalysisTarget",
                "  line: 3",
                "  arg: context",
                "    type: Context*",
                "  arg: a",
                "    type: i32",
                "  arg: b",
                "    type: bool",
                "  Return",
                "    Variable [a]"));
    }

    [Test]
    public void FunctionLookup()
    {
        TestAnalysis(
            "FunctionLookup",
            Lines(
                "FunctionLookup",
                "  exprType: fn<void, Context mut*>*",
                "  line: 5",
                "  name: Callee",
                "  moduleName: AnalysisTarget",
                "  returnType: void",
                "  accessModifier: 0",
                "  externSource: 0",
                "  isUnsafe: false",
                "  sourcePackage: AnalysisTarget",
                "  line: 5",
                "  arg: context",
                "    type: Context*"));
    }

    [Test]
    public void GetPtr()
    {
        TestAnalysis(
            "GetPtr",
            Lines("GetPtr", "  exprType: i32*", "  line: 6", "  Variable [x]"));
    }

    [Test]
    public void GlobalVariable()
    {
        TestAnalysis(
            "GlobalVariable",
            Lines(
                "GlobalVariable",
                "  exprType: void",
                "  line: 3",
                "  name: counter",
                "  type: i32",
                "  accessModifier: 0"));
    }

    [Test]
    public void If()
    {
        TestAnalysis(
            "If",
            Lines(
                "If",
                "  exprType: void",
                "  line: 5",
                "  Variable [b]",
                "  Integer [1]",
                "  Else",
                "    Integer [2]"));
    }

    [Test]
    public void Integer()
    {
        TestAnalysis(
            "Integer",
            Lines("Integer", "  exprType: i32", "  line: 5", "  value: 42"));
    }

    [Test]
    public void Invert()
    {
        TestAnalysis(
            "Invert",
            Lines("Invert", "  exprType: bool", "  line: 5", "  Variable [b]"));
    }

    [Test]
    public void MetaFunctionName()
    {
        TestAnalysis(
            "MetaFunctionName",
            Lines("MetaFunctionName", "  exprType: string", "  line: 5"));
    }

    [Test]
    public void Negation()
    {
        TestAnalysis(
            "Negation",
            Lines("Negation", "  exprType: i32", "  line: 5", "  Variable [a]"));
    }

    [Test]
    public void OperatorOverload()
    {
        TestAnalysis(
            "OperatorOverload",
            Lines(
                "OperatorOverload",
                "  exprType: AnalysisTarget.Vec2",
                "  line: 16",
                "  op: 0",
                "  Call",
                "    Variable [a]",
                "    Variable [b]"));
    }

    [Test]
    public void Panic()
    {
        TestAnalysis(
            "Panic",
            Lines("Panic", "  exprType: void", "  line: 5", "  String [boom]"));
    }

    [Test]
    public void Reflection()
    {
        TestAnalysis(
            "Reflection",
            Lines("Reflection", "  exprType: Type*", "  line: 5", "  type: i32"));
    }

    [Test]
    public void Return()
    {
        TestAnalysis(
            "Return",
            Lines("Return", "  exprType: void", "  line: 5", "  Integer [7]"));
    }

    [Test]
    public void SizeOf()
    {
        TestAnalysis(
            "SizeOf",
            Lines("SizeOf", "  exprType: i32", "  line: 5", "  type: i32"));
    }

    [Test]
    public void SliceAccess()
    {
        TestAnalysis(
            "SliceAccess",
            Lines("SliceAccess", "  exprType: i32*", "  line: 5", "  Variable [s]", "  Integer [0]"));
    }

    [Test]
    public void Slice()
    {
        TestAnalysis(
            "Slice",
            Lines(
                "Slice",
                "  exprType: i32[]",
                "  line: 5",
                "  sliceType: i32[]",
                "  arrType: internal-array-5$1$0_3i32",
                "  Variable [arr]",
                "  Start",
                "    Integer [1]",
                "  End",
                "    Integer [3]"));
    }

    [Test]
    public void Store()
    {
        TestAnalysis(
            "Store",
            Lines(
                "Store",
                "  exprType: i32",
                "  line: 5",
                "  VariableDeclaration [x]",
                "  Integer [1]",
                "Store",
                "  exprType: i32",
                "  line: 6",
                "  Variable [x]",
                "  Integer [2]"));
    }

    [Test]
    public void String()
    {
        TestAnalysis(
            "String",
            Lines("String", "  exprType: string", "  line: 5", "  value: hello"));
    }

    [Test]
    public void StructAccess()
    {
        TestAnalysis(
            "StructAccess",
            Lines(
                "StructAccess",
                "  exprType: i32",
                "  line: 11",
                "  fieldName: x",
                "  toAccessType: AnalysisTarget.Vec2*",
                "  Variable [v]"));
    }

    [Test]
    public void Struct()
    {
        TestAnalysis(
            "Struct",
            Lines("Struct", "  exprType: void", "  line: 3", "  type: AnalysisTarget.Vec2"));
    }

    [Test]
    public void StructInit()
    {
        TestAnalysis(
            "StructInit",
            Lines(
                "StructInit",
                "  exprType: AnalysisTarget.Vec2",
                "  line: 11",
                "  type: AnalysisTarget.Vec2",
                "  field: x",
                "    Integer [5]",
                "  field: y",
                "    Integer [10]",
                "  spread: none",
                "StructInit",
                "  exprType: AnalysisTarget.Vec2",
                "  line: 12",
                "  type: AnalysisTarget.Vec2",
                "  field: x",
                "    Integer [1]",
                "  spread",
                "    Variable [v]"));
    }

    [Test]
    public void Switch()
    {
        TestAnalysis(
            "Switch",
            Lines(
                "Switch",
                "  exprType: void",
                "  line: 5",
                "  Variable [x]",
                "  Case [1]",
                "    Integer [10]",
                "  Default",
                "    Integer [20]"));
    }

    [Test]
    public void Unsafe()
    {
        TestAnalysis(
            "Unsafe",
            Lines("Unsafe", "  exprType: void", "  line: 9", "  flag: 1", "  Call", "    Function [Dangerous]"));
    }

    [Test]
    public void Using()
    {
        TestAnalysis(
            "Using",
            Lines(
                "Using",
                "  exprType: void",
                "  line: 5",
                "  Call",
                "    Function [NewContext]",
                "  Block",
                "    Call",
                "      Function [Inner]"));
    }

    [Test]
    public void Variable()
    {
        TestAnalysis(
            "Variable",
            Lines("Variable", "  exprType: i32", "  line: 5", "  name: a"));
    }

    [Test]
    public void VariableDeclaration()
    {
        TestAnalysis(
            "VariableDeclaration",
            Lines("VariableDeclaration", "  exprType: i32", "  line: 5", "  name: declared"));
    }

    [Test]
    public void While()
    {
        TestAnalysis(
            "While",
            Lines("While", "  exprType: void", "  line: 5", "  Variable [b]", "  Break"));
    }

    [Test]
    public void AddInfo()
    {
        BuildLog log = CompileWithLog("InfoMeta.raptor");

        Assert.AreEqual(BuildLogLevel.Info, log.LogType);
        Assert.AreEqual("Some info", log.Description);
        Assert.AreEqual("NoFile", log.Location.File);
        Assert.AreEqual(12, log.Location.LineNumber);
    }

    [Test]
    public void AddWarn()
    {
        BuildLog log = CompileWithLog("WarnMeta.raptor");

        Assert.AreEqual(BuildLogLevel.Warn, log.LogType);
        Assert.AreEqual("Some warning", log.Description);
        Assert.AreEqual("NoFile", log.Location.File);
        Assert.AreEqual(12, log.Location.LineNumber);
    }

    [Test]
    public void AddError()
    {
        BuildLog log = CompileWithLog("ErrorMeta.raptor");

        Assert.AreEqual(BuildLogLevel.Error, log.LogType);
        Assert.AreEqual("Some error", log.Description);
        Assert.AreEqual("NoFile", log.Location.File);
        Assert.AreEqual(12, log.Location.LineNumber);
    }

    private static string Lines(params string[] lines)
    {
        return string.Join("\n", lines) + "\n";
    }

    private static void TestAnalysis(string element, string expected, bool startsWith = false)
    {
        try
        {
            File.Delete(OutputFile);

            BuildLog[] logs = TestRunner.Compile(
                [ScriptPath("Shared.raptor"), ScriptPath($"{element}/Meta.raptor")],
                isMetaProgram: true);

            BuildLog[] errors = logs.Where(x => x.LogType == BuildLogLevel.Error).ToArray();
            Assert.IsEmpty(errors, string.Join('\n', errors.Select(x => $"{x.Code} - {x.Description}")));
            Assert.IsTrue(File.Exists(OutputFile), "The meta program did not write the analysis output.");

            if (startsWith)
            {
                StringAssert.StartsWith(expected, File.ReadAllText(OutputFile).Replace("\r\n", "\n"));
            }
            else
            {
                Assert.AreEqual(expected, File.ReadAllText(OutputFile).Replace("\r\n", "\n"));
            }
        }
        finally
        {
            TidyUp();
        }
    }

    private static BuildLog CompileWithLog(string metaFile)
    {
        try
        {
            BuildLog[] logs = TestRunner.Compile([ScriptPath($"BuildLogs/{metaFile}")], isMetaProgram: true);

            BuildLog[] matching = logs.Where(x => x.Code == "Test001").ToArray();
            Assert.AreEqual(1, matching.Length, $"Expected exactly one Test001 log but found logs: {string.Join(", ", logs.Select(x => x.Code))}");
            return matching[0];
        }
        finally
        {
            var platform = TargetPlatform.DetectHost();
            File.Delete(platform.ExecutableFileName("test"));
            File.Delete(Path.Combine("bin", platform.ExecutableFileName("test")));
        }
    }

    private static string ScriptPath(string relativePath)
    {
        return Path.Combine("Analysis/Scripts", relativePath);
    }

    private static void TidyUp()
    {
        var platform = TargetPlatform.DetectHost();
        File.Delete(OutputFile);
        File.Delete(platform.StaticLibraryFileName("AnalysisTarget"));
        File.Delete("AnalysisTarget.raptormanifest");
        File.Delete(platform.ObjectFileName("AnalysisTarget"));
        File.Delete("AnalysisTarget.pdb");
    }
}
