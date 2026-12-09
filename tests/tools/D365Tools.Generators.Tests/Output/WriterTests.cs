// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.Output;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Output;

[TestClass]
public sealed class WriterTests
{
    [TestMethod]
    [DataRow("plain ä €", "\"plain ä €\"")]
    [DataRow("a\\b\"c", "\"a\\\\b\\\"c\"")]
    [DataRow("1\n2\r3\t4", "\"1\\n2\\r3\\t4\"")]
    [DataRow("\0\u001f\u007f", "\"\\u0000\\u001f\u007f\"")]
    [DataRow("\u2028\u2029", "\"\\u2028\\u2029\"")]
    [DataRow(" ", "\" \"")]
    public void Quote_EscapesForCSharpAndTypeScript(string value, string expected)
    {
        Assert.AreEqual(expected, StringLiteral.Quote(value));
    }

    [TestMethod]
    public void CodeWriter_IndentsBlocksAndKeepsEmptyLinesBare()
    {
        var text = new CodeWriter(2)
            .Open("a")
            .Open("b")
            .Line("c")
            .Line()
            .Indent()
            .Line("d")
            .Outdent()
            .Close(";")
            .Close()
            .ToString();

        Assert.AreEqual(GeneratedHeader.Text + "a\n{\n  b\n  {\n    c\n\n      d\n  };\n}\n", text);
    }

    [TestMethod]
    public void Diagnostic_ToString_IncludesFileWhenKnown()
    {
        Assert.AreEqual("f.json: error c: m", new Diagnostic("c", "m", "f.json").ToString());
        Assert.AreEqual("error c: m", new Diagnostic("c", "m").ToString());
    }
}
