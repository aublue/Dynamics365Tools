// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Writes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace D365Tools.Mcp.Tests.Writes;

[TestClass]
public sealed class ElicitationChannelTests
{
    private static readonly ClientCapabilities Forms = new() { Elicitation = new ElicitationCapability() };

    private static ElicitResult Result(string action, string? confirm) => new()
    {
        Action = action,
        Content = confirm is null ? null : new Dictionary<string, JsonElement> { ["confirm"] = JsonElement.Parse(confirm) },
    };

    private static ElicitationChannel Channel(ClientCapabilities? capabilities, Func<ElicitRequestParams, ElicitResult> answer) =>
        new(capabilities, (request, _) => ValueTask.FromResult(answer(request)), NullLogger.Instance);

    [TestMethod]
    public async Task Ask_AcceptedWithConfirm_IsAccepted()
    {
        ElicitRequestParams? sent = null;
        var channel = Channel(Forms, request =>
        {
            sent = request;
            return Result("accept", "true");
        });

        Assert.AreEqual(ConfirmationAnswer.Accepted, await channel.AskAsync("Delete it?", CancellationToken.None));

        Assert.AreEqual("Delete it?", sent!.Message);
        var field = (ElicitRequestParams.BooleanSchema)sent.RequestedSchema!.Properties["confirm"];
        Assert.AreEqual("Execute this change", field.Title);
        Assert.IsFalse(field.Default);
        CollectionAssert.AreEqual(new[] { "confirm" }, new List<string>(sent.RequestedSchema.Required!));
        Assert.AreEqual(1, sent.RequestedSchema.Properties.Count);
    }

    [TestMethod]
    [DataRow("accept", "false")]
    [DataRow("accept", "\"true\"")]
    [DataRow("accept", null)]
    [DataRow("decline", "true")]
    [DataRow("cancel", "true")]
    public async Task Ask_AnythingElse_IsDeclined(string action, string? confirm)
    {
        var channel = Channel(Forms, _ => Result(action, confirm));

        Assert.AreEqual(ConfirmationAnswer.Declined, await channel.AskAsync("m", CancellationToken.None));
    }

    [TestMethod]
    public async Task Ask_AcceptedWithoutTheField_IsDeclined()
    {
        var channel = Channel(Forms, _ => new ElicitResult { Action = "accept", Content = new Dictionary<string, JsonElement>() });

        Assert.AreEqual(ConfirmationAnswer.Declined, await channel.AskAsync("m", CancellationToken.None));
    }

    [TestMethod]
    public async Task Ask_WithoutFormElicitation_IsUnavailable_WithoutAsking()
    {
        var asked = 0;
        ElicitResult Answer(ElicitRequestParams _)
        {
            asked++;
            return Result("accept", "true");
        }

        foreach (var capabilities in new ClientCapabilities?[]
        {
            null,
            new(),
            new() { Elicitation = new ElicitationCapability { Url = new UrlElicitationCapability() } },
        })
        {
            var channel = Channel(capabilities, Answer);
            Assert.IsFalse(channel.SupportsForms);
            Assert.AreEqual(ConfirmationAnswer.Unavailable, await channel.AskAsync("m", CancellationToken.None));
        }

        Assert.AreEqual(0, asked);
    }

    [TestMethod]
    public void SupportsForms_ExplicitFormCapability()
    {
        var capabilities = new ClientCapabilities
        {
            Elicitation = new ElicitationCapability { Form = new FormElicitationCapability(), Url = new UrlElicitationCapability() },
        };

        Assert.IsTrue(Channel(capabilities, _ => Result("accept", "true")).SupportsForms);
        Assert.IsTrue(Channel(Forms, _ => Result("accept", "true")).SupportsForms);
    }

    [TestMethod]
    public async Task Ask_FailingElicitation_IsUnavailable()
    {
        var channel = Channel(Forms, _ => throw new McpException("client failed"));

        Assert.AreEqual(ConfirmationAnswer.Unavailable, await channel.AskAsync("m", CancellationToken.None));
    }

    [TestMethod]
    public async Task Ask_PassesTheCancellationToken()
    {
        using var cancellation = new CancellationTokenSource();
        CancellationToken seen = default;
        var channel = new ElicitationChannel(Forms, (_, token) =>
        {
            seen = token;
            return ValueTask.FromResult(Result("accept", "true"));
        }, NullLogger.Instance);

        await channel.AskAsync("m", cancellation.Token);

        Assert.AreEqual(cancellation.Token, seen);
    }

    [TestMethod]
    public async Task NoChannel_IsAlwaysUnavailable()
    {
        Assert.AreEqual(ConfirmationAnswer.Unavailable, await NoConfirmationChannel.Instance.AskAsync("m", CancellationToken.None));
    }

    [TestMethod]
    public void Constructor_Validates()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ElicitationChannel(Forms, null!, NullLogger.Instance));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ElicitationChannel(Forms, (_, _) => default, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ElicitationChannel.For(null!, NullLogger.Instance));
    }
}
