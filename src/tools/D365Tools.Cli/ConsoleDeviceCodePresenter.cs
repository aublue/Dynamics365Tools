// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Msal;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>Shows the device code on standard error, so that JSON on standard output stays clean.</summary>
internal sealed class ConsoleDeviceCodePresenter : IDeviceCodePresenter
{
    private readonly CliStreams _streams;
    private readonly ITranslator _translator;

    /// <summary>Creates the presenter.</summary>
    /// <param name="streams">The writers.</param>
    /// <param name="translator">Translates the prompt.</param>
    public ConsoleDeviceCodePresenter(CliStreams streams, ITranslator translator)
    {
        _streams = streams;
        _translator = translator;
    }

    /// <inheritdoc/>
    public Task PresentAsync(DeviceCodePrompt prompt, CancellationToken cancellationToken)
    {
        var text = _translator.Translate(
            CliKeys.DeviceCodePrompt,
            TranslationArguments.Create(
                new TranslationArgument("url", prompt.VerificationUrl),
                new TranslationArgument("code", prompt.UserCode)));
        return _streams.Error.WriteLineAsync(text.AsMemory(), cancellationToken);
    }
}
