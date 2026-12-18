namespace Raptor.Tests.Lists;

[TestFixture]
public class ListTests
{
    [TestCase("NewList", "3\n1\n2\n3\n")]
    [TestCase("NewListSyntax", "3\n1\n2\n3\n")]
    [TestCase("Add", "5\n10\n20\n30\n40\n50\n")]
    [TestCase("IndexMut", "10\n20\n30\n")]
    [TestCase("NewListWith", "alloc count: 1\nfree count: 1\ntotal alloc size: 16\n")]
    [TestCase("IndexOutOfBounds", "The program panicked with message: Index out of bounds")]
    [TestCase("TempAllocator", "0\n1\n2\n3\n4\n5\n6\n7\n8\n9\nDone\n")]
    [TestCase("Contains", "List contains 20\n")]
    public void TestResult(string file, string result)
    {
        TestRunner.TestResult([Path.Combine("Lists/Scripts", $"{file}.raptor")], result);
    }
}
