// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.I18n;
using D365Tools.Generators.Modules;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.I18n;

[TestClass]
public sealed class ReferenceIndexTests
{
    private static readonly IReadOnlyList<IKeyReferenceNaming> Namings =
    [
        new CSharpI18nModule(new CSharpOutputConfig { Output = "cs", Namespace = "N" }),
        new TypeScriptI18nModule(new TypeScriptOutputConfig { Output = "ts" }),
    ];

    private static ReferenceIndex Index(params string[] contents) => new(contents, Namings);

    [TestMethod]
    [DataRow("var key = TextKeys.Account.Validation.NameRequired;")]
    [DataRow("var key = Account.Validation.NameRequired;")]
    [DataRow("var key = Account\n    . Validation.NameRequired;")]
    [DataRow("translate(account_validation_nameRequired);")]
    [DataRow("x.account_validation_nameRequired.key")]
    public void IsUsed_ReferenceInAnyForm_IsFound(string content)
    {
        Assert.IsTrue(Index("// other file", content).IsUsed("account.validation.nameRequired"));
    }

    [TestMethod]
    [DataRow("var key = NameRequired;")]
    [DataRow("var key = Validation.NameRequiredX;")]
    [DataRow("var key = XValidation.NameRequired;")]
    [DataRow("translate(account_validation_nameRequired2);")]
    [DataRow("\"account.validation.nameRequired\"")]
    public void IsUsed_PartialOrStringReference_IsNotFound(string content)
    {
        Assert.IsFalse(Index(content).IsUsed("account.validation.nameRequired"));
    }

    [TestMethod]
    public void IsUsed_WithoutNamings_IsFalse()
    {
        Assert.IsFalse(new ReferenceIndex(["a_b A.B"], []).IsUsed("a.b"));
    }
}
