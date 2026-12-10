// SPDX-License-Identifier: MIT

using System;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Turns an exception that leaves a plug-in into the platform exception the user sees. A
/// <see cref="D365Exception"/> becomes its translated text with the error code in the user's language; any other
/// exception becomes the generic <c>plugin.unexpected</c> error with the correlation id. The details of the
/// original exception go to the log only.
/// </summary>
public static class PluginErrorMapper
{
    /// <summary>Maps an exception and logs it.</summary>
    /// <param name="execution">The execution the exception came from.</param>
    /// <param name="exception">The exception.</param>
    /// <returns>The exception to throw to the platform.</returns>
    public static InvalidPluginExecutionException Map(PluginExecution execution, Exception exception)
    {
        Guard.NotNull(execution);
        Guard.NotNull(exception);
        var error = exception is D365Exception known ? known.Error : Unexpected(execution);
        var properties = new[] { new LogProperty("errorCode", error.ErrorCode) }
            .Concat(error.Arguments.Select(argument => new LogProperty(argument.Name, argument.Value)))
            .ToArray();
        execution.Log.LogError("plugin.failed", exception, properties);
        return new InvalidPluginExecutionException(Format(execution, error));
    }

    private static D365Error Unexpected(PluginExecution execution)
    {
        return new D365Error(
            PluginTextKeys.Plugin.Unexpected,
            new TranslationArgument("correlationId", execution.Context.CorrelationId));
    }

    private static string Format(PluginExecution execution, D365Error error)
    {
        var catalog = new CompositeTranslationCatalog(execution.Get<ITranslationCatalog>(), PluginTextCatalog.Instance);
        var translator = new Translator(catalog, execution.Get<ILanguageProvider>());
        return ErrorMessageFormatter.Format(translator, error);
    }
}
