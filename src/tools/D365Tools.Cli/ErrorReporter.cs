// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using D365Tools.Connection.Logging;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>Prints errors as <c>error &lt;key&gt;: &lt;text&gt;</c> (or JSON) and maps them to exit codes. Output is always redacted.</summary>
internal sealed class ErrorReporter
{
    private const string RedPrefix = "\u001b[31m";
    private const string ResetSuffix = "\u001b[0m";

    private readonly CliStreams _streams;
    private readonly CliRuntime _runtime;
    private readonly ITranslator _translator;

    /// <summary>Creates the reporter.</summary>
    /// <param name="streams">The writers.</param>
    /// <param name="runtime">The settings of the current run.</param>
    /// <param name="translator">Translates error texts.</param>
    public ErrorReporter(CliStreams streams, CliRuntime runtime, ITranslator translator)
    {
        _streams = streams;
        _runtime = runtime;
        _translator = translator;
    }

    /// <summary>Reports an exception that escaped a command.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The exit code.</returns>
    public int Report(Exception exception)
    {
        var error = exception switch
        {
            D365Exception known => known.Error,
            OperationCanceledException => new D365Error(CliKeys.Cancelled),
            _ => new D365Error(CliKeys.Unexpected, new TranslationArgument("reason", SecretRedactor.Describe(exception))),
        };
        var code = Write(error);
        WriteCause(exception);
        return code;
    }

    /// <summary>Reports command-line parse errors.</summary>
    /// <param name="messages">The parser's messages.</param>
    /// <returns>The usage exit code.</returns>
    public int ReportUsage(IEnumerable<string> messages)
    {
        foreach (var message in messages)
        {
            Write(new D365Error(CliKeys.UsageInvalid, new TranslationArgument("reason", message)));
        }

        return ExitCodes.Usage;
    }

    private int Write(D365Error error)
    {
        var code = ExitCodes.For(error.Key);
        var text = SecretRedactor.Redact(_translator.Translate(error.Key, error.Arguments));
        if (_runtime.Settings.Json)
        {
            _streams.Error.WriteLine(CliJson.Serialize(new ErrorDocument(new ErrorView(error.ErrorCode, text, code))));
        }
        else
        {
            _streams.Error.WriteLine($"{Prefix()} {error.ErrorCode}: {text}");
        }

        return code;
    }

    private string Prefix() =>
        _streams.ColorAllowed && !_runtime.Settings.NoColor ? RedPrefix + "error" + ResetSuffix : "error";

    private void WriteCause(Exception exception)
    {
        if (_runtime.Settings.Verbose && exception.InnerException is { } inner)
        {
            _streams.Error.WriteLine("  caused by " + SecretRedactor.Describe(inner));
        }
    }

    /// <summary>The JSON form of an error, written to standard error.</summary>
    /// <param name="Error">The error.</param>
    [SuppressMessage("Design", "CA1812:Avoid uninstantiated internal classes", Justification = "Serialized to JSON.")]
    internal sealed record ErrorDocument(ErrorView Error);

    /// <summary>The error object of the JSON error document.</summary>
    /// <param name="Key">The error key.</param>
    /// <param name="Message">The English text.</param>
    /// <param name="ExitCode">The exit code.</param>
    internal sealed record ErrorView(string Key, string Message, int ExitCode);
}
