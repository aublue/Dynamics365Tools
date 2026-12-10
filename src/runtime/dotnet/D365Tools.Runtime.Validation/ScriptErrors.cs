// SPDX-License-Identifier: MIT

using System;
using System.Text.RegularExpressions;
using Acornima;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Jint;

namespace D365Tools.Runtime.Validation;

/// <summary>Maps failures of the engine and of the bundle to the keyed error <c>validation.scriptFailed</c>.</summary>
internal static class ScriptErrors
{
    /// <summary>
    /// True for the exceptions the engine raises for a broken or misbehaving script: parse errors, JavaScript errors,
    /// exceeded statement, recursion and memory limits (all <see cref="JintException"/> or
    /// <see cref="ParseErrorException"/>), the timeout and a regular expression timeout.
    /// </summary>
    public static bool IsEngineFailure(Exception exception) =>
        exception is JintException
            or ParseErrorException
            or TimeoutException
            or RegexMatchTimeoutException;

    /// <summary>The error for a script that could not be run; <paramref name="reason"/> is a code for the log.</summary>
    public static D365Exception Failed(string reason, Exception? cause = null)
    {
        return new D365Exception(
            new D365Error(ValidationTextKeys.Validation.ScriptFailed, new TranslationArgument("reason", reason)),
            cause);
    }
}
