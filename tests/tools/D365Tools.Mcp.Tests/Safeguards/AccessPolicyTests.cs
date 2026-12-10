// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Mcp.Safeguards;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Safeguards;

[TestClass]
public sealed class AccessPolicyTests
{
    [TestMethod]
    public void Default_DeniesContentTablesAndSecretColumns()
    {
        var policy = AccessPolicy.Default;

        foreach (var table in new[] { "annotation", "email", "activitymimeattachment", "post", "postcomment" })
        {
            Assert.IsFalse(policy.IsTableAllowed(table), table);
        }

        Assert.IsTrue(policy.IsTableAllowed("account"));
        Assert.IsTrue(policy.IsColumnDenied("systemuser", "x_password"));
        Assert.IsTrue(policy.IsColumnDenied("account", "clientsecret"));
        Assert.IsTrue(policy.IsColumnDenied("account", "accesstoken"));
        Assert.IsTrue(policy.IsColumnDenied("account", "credentials"));
        Assert.IsFalse(policy.IsColumnDenied("account", "name"));
        Assert.AreEqual(0, policy.AllowedTables.Count);
        Assert.AreEqual(5, policy.DeniedTables.Count);
    }

    [TestMethod]
    public void AllowList_RestrictsTables_AndDenyWins()
    {
        var policy = new AccessPolicy(["account", " Contact "], ["contact"], []);

        Assert.IsTrue(policy.IsTableAllowed("account"));
        Assert.IsTrue(policy.IsTableAllowed("ACCOUNT"));
        Assert.IsFalse(policy.IsTableAllowed("contact"));
        Assert.IsFalse(policy.IsTableAllowed("lead"));
    }

    [TestMethod]
    public void BlankEntries_AreIgnored()
    {
        var policy = new AccessPolicy([" ", ""], [""], ["", " "]);

        Assert.AreEqual(0, policy.AllowedTables.Count);
        Assert.AreEqual(0, policy.DeniedTables.Count);
        Assert.IsTrue(policy.IsTableAllowed("lead"));
        Assert.IsFalse(policy.IsColumnDenied("lead", "subject"));
    }

    [TestMethod]
    public void ColumnPatterns_SupportTablesAndWildcards()
    {
        var policy = new AccessPolicy([], [], ["systemuser.*phone*", "Revenue", "*.x_*"]);

        Assert.IsTrue(policy.IsColumnDenied("systemuser", "mobilephone"));
        Assert.IsTrue(policy.IsColumnDenied("SystemUser", "Phone"));
        Assert.IsFalse(policy.IsColumnDenied("contact", "mobilephone"));
        Assert.IsTrue(policy.IsColumnDenied("account", "revenue"));
        Assert.IsFalse(policy.IsColumnDenied("account", "revenue_base"));
        Assert.IsFalse(policy.IsColumnDenied("account", "annualrevenue"));
        Assert.IsTrue(policy.IsColumnDenied("lead", "x_note"));
        Assert.IsFalse(policy.IsColumnDenied("lead", "ax_note"));
    }

    [TestMethod]
    public void Pattern_WithEmptyTablePart_MatchesNoTable()
    {
        var policy = new AccessPolicy([], [], [".x"]);

        Assert.IsFalse(policy.IsColumnDenied("t", "x"));
    }

    [TestMethod]
    public void Patterns_TreatRegexCharactersLiterally()
    {
        var policy = new AccessPolicy([], [], ["a+b"]);

        Assert.IsTrue(policy.IsColumnDenied("t", "a+b"));
        Assert.IsFalse(policy.IsColumnDenied("t", "aab"));
    }

    [TestMethod]
    public void EnsureTable_Denied_ThrowsWithTable()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => AccessPolicy.Default.EnsureTable("email"));

        Assert.AreEqual("mcp.access.tableDenied", exception.ErrorCode);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("table", out var table));
        Assert.AreEqual("email", table);
        AccessPolicy.Default.EnsureTable("account");
    }

    [TestMethod]
    public void EnsureColumn_Denied_ThrowsWithTableAndColumn()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => AccessPolicy.Default.EnsureColumn("account", "x_secret"));

        Assert.AreEqual("mcp.access.columnDenied", exception.ErrorCode);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("table", out var table));
        Assert.AreEqual("account", table);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("column", out var column));
        Assert.AreEqual("x_secret", column);
        AccessPolicy.Default.EnsureColumn("account", "name");
    }
}
