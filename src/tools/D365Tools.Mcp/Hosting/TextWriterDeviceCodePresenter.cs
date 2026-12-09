// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Msal;
using D365Tools.Mcp.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Hosting;

/// <summary>Shows the device code sign-in prompt on a text writer (standard error for the stdio server).</summary>
public sealed class TextWriterDeviceCodePresenter : IDeviceCodePresenter
{
    private readonly TextWriter _writer;

    /// <summary>Creates the presenter.</summary>
    /// <param name="writer">The target.</param>
    public TextWriterDeviceCodePresenter(TextWriter writer)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    /// <inheritdoc/>
    public async Task PresentAsync(DeviceCodePrompt prompt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var text = EnglishMessages.Default.Text(
            McpTextKeys.DeviceCodePrompt,
            new TranslationArgument("url", prompt.VerificationUrl),
            new TranslationArgument("code", prompt.UserCode));
        await _writer.WriteLineAsync(text.AsMemory(), cancellationToken);
        await _writer.FlushAsync(cancellationToken);
    }
}
