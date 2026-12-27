using TodontExport.Core;

namespace TodontExport.Tests;

[TestClass]
public sealed class ChoiceParserTests
{
    [TestMethod]
    [DataRow("", true, true)]
    [DataRow("   ", false, false)]
    [DataRow("y", false, true)]
    [DataRow("YES", false, true)]
    [DataRow(" n ", true, false)]
    [DataRow("No", true, false)]
    public void YesNo_understood(string input, bool defaultAnswer, bool expected) =>
        Assert.AreEqual(expected, ChoiceParser.ParseYesNo(input, defaultAnswer));

    [TestMethod]
    [DataRow("maybe")]
    [DataRow("yy")]
    [DataRow("1")]
    public void YesNo_not_understood(string input) =>
        Assert.IsNull(ChoiceParser.ParseYesNo(input, true));

    [TestMethod]
    public void Numbers_empty_means_default()
    {
        var sel = ChoiceParser.ParseNumbers("  ", 5, allowNone: true);
        Assert.IsTrue(sel.IsDefault);
        Assert.IsNull(sel.Problem);
    }

    [TestMethod]
    public void Numbers_zero_means_none_only_when_allowed()
    {
        Assert.IsTrue(ChoiceParser.ParseNumbers("0", 3, allowNone: true).IsNone);
        Assert.IsNotNull(ChoiceParser.ParseNumbers("0", 3, allowNone: false).Problem);
    }

    [TestMethod]
    [DataRow("1,3", new[] { 1, 3 })]
    [DataRow("3 1", new[] { 1, 3 })]
    [DataRow("2-4", new[] { 2, 3, 4 })]
    [DataRow("4-2, 1", new[] { 1, 2, 3, 4 })]
    [DataRow("1,1,1", new[] { 1 })]
    [DataRow(" 5 ;2 ", new[] { 2, 5 })]
    public void Numbers_understood(string input, int[] expected)
    {
        var sel = ChoiceParser.ParseNumbers(input, 5, allowNone: false);
        Assert.IsNull(sel.Problem);
        CollectionAssert.AreEqual(expected, sel.Numbers.ToArray());
    }

    [TestMethod]
    [DataRow("6")]
    [DataRow("0-2")]
    [DataRow("a")]
    [DataRow("1-2-3")]
    [DataRow("1,x")]
    [DataRow("-")]
    public void Numbers_not_understood(string input) =>
        Assert.IsNotNull(ChoiceParser.ParseNumbers(input, 5, allowNone: false).Problem);

    [TestMethod]
    public void Export_folder_name_uses_utc()
    {
        var t = new DateTimeOffset(2026, 11, 28, 9, 5, 7, TimeSpan.FromHours(-6));
        Assert.AreEqual("ms-todo-export-20261128-150507", OutputLocation.ExportFolderName(t));
    }
}
