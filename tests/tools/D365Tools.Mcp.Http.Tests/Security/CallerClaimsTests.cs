// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Security.Claims;
using D365Tools.Mcp.Http.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Http.Tests.Security;

[TestClass]
public sealed class CallerClaimsTests
{
    private static ClaimsPrincipal User(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(Array.ConvertAll(claims, claim => new Claim(claim.Type, claim.Value)), "test"));

    [TestMethod]
    public void ObjectIdOf_ReadsTheRawOidClaim()
    {
        Assert.AreEqual("id-1", CallerClaims.ObjectIdOf(User(("oid", "id-1"), ("sub", "subject"))));
        Assert.IsNull(CallerClaims.ObjectIdOf(User(("http://schemas.microsoft.com/identity/claims/objectidentifier", "id-1"))));
    }

    [TestMethod]
    public void HasRole_MatchesAnyRoleClaimExactly()
    {
        var user = User(("roles", "Mcp.Other"), ("roles", "Mcp.Read"));

        Assert.IsTrue(CallerClaims.HasRole(user, "Mcp.Read"));
        Assert.IsFalse(CallerClaims.HasRole(user, "mcp.read"));
        Assert.IsFalse(CallerClaims.HasRole(user, null));
        Assert.IsFalse(CallerClaims.HasRole(User(("roles", string.Empty)), string.Empty));
        Assert.IsFalse(CallerClaims.HasRole(User(("scp", "Mcp.Read")), "Mcp.Read"));
    }

    [TestMethod]
    public void HasScope_SplitsTheSpaceSeparatedScopes()
    {
        var user = User(("scp", "openid mcp.access profile"));

        Assert.IsTrue(CallerClaims.HasScope(user, "mcp.access"));
        Assert.IsFalse(CallerClaims.HasScope(user, "MCP.ACCESS"));
        Assert.IsFalse(CallerClaims.HasScope(user, "mcp"));
        Assert.IsFalse(CallerClaims.HasScope(user, null));
        Assert.IsFalse(CallerClaims.HasScope(User(("scp", " ")), string.Empty));
        Assert.IsFalse(CallerClaims.HasScope(User(("roles", "mcp.access")), "mcp.access"));
    }

    [TestMethod]
    public void Methods_RejectNullUsers()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CallerClaims.ObjectIdOf(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CallerClaims.HasRole(null!, "role"));
        Assert.ThrowsExactly<ArgumentNullException>(() => CallerClaims.HasScope(null!, "scope"));
    }
}
