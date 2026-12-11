// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>Writes the result of one command: text or JSON on standard output, diagnostics on standard error.</summary>
internal sealed class CliOutput
{
    private readonly CliStreams _streams;
    private readonly OutputSettings _settings;
    private readonly ITranslator _translator;

    /// <summary>Creates the output of a run.</summary>
    /// <param name="streams">The writers.</param>
    /// <param name="settings">The global options.</param>
    /// <param name="translator">Translates diagnostics.</param>
    public CliOutput(CliStreams streams, OutputSettings settings, ITranslator translator)
    {
        _streams = streams;
        _settings = settings;
        _translator = translator;
    }

    /// <summary>Gets the writer for text results.</summary>
    public TextWriter Out => _streams.Out;

    /// <summary>Gets a value indicating whether JSON output was requested.</summary>
    public bool Json => _settings.Json;

    /// <summary>Writes a result: the JSON model with <c>--json</c>, otherwise the text; nothing when quiet text is wanted.</summary>
    /// <typeparam name="T">The JSON model type.</typeparam>
    /// <param name="model">The JSON model, a stable schema.</param>
    /// <param name="text">Renders the text form; <see langword="null"/> prints nothing without <c>--json</c>.</param>
    public void Result<T>(T model, Action<TextWriter>? text = null)
    {
        if (_settings.Json)
        {
            _streams.Out.WriteLine(CliJson.Serialize(model));
        }
        else
        {
            text?.Invoke(_streams.Out);
        }
    }

    /// <summary>Translates a text, for example the text form of a result.</summary>
    /// <param name="key">The text key.</param>
    /// <param name="arguments">The placeholder values.</param>
    /// <returns>The text.</returns>
    public string Text(TranslationKey key, params TranslationArgument[] arguments) =>
        _translator.Translate(key, TranslationArguments.Create(arguments));

    /// <summary>Translates an error, for example a problem listed in a result.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The text.</returns>
    public string Text(D365Error error) => _translator.Translate(error.Key, error.Arguments);

    /// <summary>Writes a diagnostic line to standard error when <c>--verbose</c> is set.</summary>
    /// <param name="key">The text key.</param>
    /// <param name="arguments">The placeholder values.</param>
    public void Detail(TranslationKey key, params TranslationArgument[] arguments)
    {
        if (_settings.Verbose)
        {
            _streams.Error.WriteLine(_translator.Translate(key, TranslationArguments.Create(arguments)));
        }
    }
}
