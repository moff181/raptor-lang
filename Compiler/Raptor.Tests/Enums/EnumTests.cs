using Raptor.Compilation.BuildLogging;

namespace Raptor.Tests.Enums;

[TestFixture]
public class EnumTests
{
    [TestCase("EmptyVariant", "Done")]
    [TestCase("SettingValue", "2")]
    [TestCase("Variants", "1, 2, 3\n4\n")]
    [TestCase("VariantsWithValues", "1, 2, 3\n4\n4\n5\n")]
    [TestCase("SwitchMutEnumMutPointerField", "10")]
    [TestCase("SwitchNonMutEnumMutPointerField", "10")]
    [TestCase("Comparison", "a == b\na != c\nOne == One\nsame\n")]
    [TestCase("ComparisonThroughPointer", "not equal\nequal\n")]
    public void TestResult(string file, string result)
    {
        TestRunner.TestResult([Path.Combine("Enums/Scripts", $"{file}.raptor")], result);
    }

    [TestCase("EmptyEnum", LogRepo.InvalidEnumStructure)]
    [TestCase("DuplicateEnum", LogRepo.DuplicateType)]
    [TestCase("DuplicateItem", LogRepo.DuplicateEnumItem)]
    [TestCase("InsideFunction", LogRepo.ExprAtWrongLevel)]
    [TestCase("InvalidItemLookup", LogRepo.InvalidEnumInit)]
    [TestCase("ContainsItself", LogRepo.InvalidField)]
    [TestCase("ContainsVoid", LogRepo.InvalidField)]
    [TestCase("PublicEnumPrivateField", LogRepo.PrivateStructNonPrivateField)]
    [TestCase("ComparisonTaggedUnion", LogRepo.InvalidBinaryOperation)]
    [TestCase("ComparisonUnsupportedOperator", LogRepo.InvalidBinaryOperation)]
    [TestCase("ComparisonDifferentEnums", LogRepo.InvalidArguments)]
    [TestCase("ComparisonEnumToInt", LogRepo.InvalidArguments)]
    public void TestError(string file, params string[] errors)
    {
        TestRunner.TestErrors([Path.Combine("Enums/Scripts", $"{file}.raptor")], errors);
    }
}
