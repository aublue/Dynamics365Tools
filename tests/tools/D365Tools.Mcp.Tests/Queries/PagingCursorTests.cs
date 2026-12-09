// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Text;
using D365Tools.Mcp.Queries;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Queries;

[TestClass]
public sealed class PagingCursorTests
{
    private static string Encode(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [TestMethod]
    public void EncodeDecode_RoundTrips()
    {
        var cursor = new PagingCursor(3, "<cookie page=\"2\"/>", 4, 50);

        var text = cursor.Encode();

        Assert.AreEqual(cursor, PagingCursor.Decode(text, 50));
        Assert.IsFalse(text.Contains('=', StringComparison.Ordinal));
        Assert.AreEqual(cursor, PagingCursor.Decode(Encode("""{"p":3,"c":"<cookie page=\"2\"/>","s":4,"n":50}"""), 50));
    }

    [TestMethod]
    public void Decode_WithoutCookie_Works()
    {
        Assert.AreEqual(new PagingCursor(1, null, 0, 1), PagingCursor.Decode(Encode("""{"p":1,"s":0,"n":1}"""), 1));
    }

    [TestMethod]
    [DataRow("not base64!")]
    [DataRow("e30")]
    [DataRow("bnVsbA")]
    [DataRow("W10")]
    public void Decode_Garbage_Throws(string text)
    {
        Assert.AreEqual("mcp.query.cursorInvalid", Assert.ThrowsExactly<D365Exception>(() => PagingCursor.Decode(text, 50)).ErrorCode);
    }

    [TestMethod]
    [DataRow("""{"p":0,"s":0,"n":10}""")]
    [DataRow("""{"p":1,"s":-1,"n":10}""")]
    [DataRow("""{"p":1,"s":10,"n":10}""")]
    [DataRow("""{"p":1,"s":0,"n":0}""")]
    [DataRow("""{"p":1,"s":0,"n":51}""")]
    public void Decode_OutOfRange_Throws(string json)
    {
        Assert.AreEqual("mcp.query.cursorInvalid", Assert.ThrowsExactly<D365Exception>(() => PagingCursor.Decode(Encode(json), 50)).ErrorCode);
    }

    [TestMethod]
    [DataRow("""{"p":1,"s":9,"n":10}""")]
    [DataRow("""{"p":1,"s":0,"n":50}""")]
    public void Decode_Bounds_AreAccepted(string json)
    {
        Assert.IsNotNull(PagingCursor.Decode(Encode(json), 50));
    }
}
