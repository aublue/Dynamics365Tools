// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Generators.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Hosting;

[TestClass]
public sealed class GeneratorArgumentsTests
{
    [TestMethod]
    public void Parse_NoArguments_UsesDefaults()
    {
        var arguments = GeneratorArguments.Parse([], out var error);

        Assert.IsNull(error);
        Assert.IsNotNull(arguments);
        Assert.IsFalse(arguments.Check);
        Assert.IsFalse(arguments.Help);
        Assert.IsNull(arguments.Root);
        Assert.IsEmpty(arguments.Configs);
    }

    [TestMethod]
    public void Parse_AllOptions_AreRead()
    {
        var arguments = GeneratorArguments.Parse(["--config", "a.json", "--check", "--root", "r", "--config", "--check"], out var error);

        Assert.IsNull(error);
        Assert.IsNotNull(arguments);
        Assert.IsTrue(arguments.Check);
        Assert.AreEqual("r", arguments.Root);
        CollectionAssert.AreEqual(new[] { "a.json", "--check" }, (System.Collections.ICollection)arguments.Configs);
    }

    [TestMethod]
    [DataRow("--help")]
    [DataRow("-h")]
    public void Parse_Help_IsRecognized(string option)
    {
        Assert.IsTrue(GeneratorArguments.Parse([option], out _)?.Help);
    }

    [TestMethod]
    [DataRow("--root")]
    [DataRow("--config")]
    public void Parse_OptionWithoutValue_Fails(string option)
    {
        Assert.IsNull(GeneratorArguments.Parse(["--check", option], out var error));
        Assert.AreEqual($"Option {option} needs a value.", error);
    }

    [TestMethod]
    public void Parse_UnknownArgument_FailsAndStops()
    {
        Assert.IsNull(GeneratorArguments.Parse(["--force", "--check"], out var error));
        Assert.AreEqual("Unknown argument \"--force\".", error);
    }
}
