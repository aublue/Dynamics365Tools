// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Net;
using System.ServiceModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// Turns a failed Web API answer into the exception the SDK client would throw: a Dataverse error
/// (<c>{"error":{"code":"0x80040217","message":…}}</c>) becomes a <see cref="FaultException{OrganizationServiceFault}"/>
/// with the same error code, so callers keep recognizing faults by code. HTTP 401 and answers without a Dataverse
/// error become translated <see cref="D365Exception"/>s.
/// </summary>
internal static class WebApiFaults
{
    /// <summary>Creates the exception of a failed answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The answer body (may be empty or not JSON).</param>
    /// <param name="host">The server host (for the 401 message).</param>
    /// <returns>The exception to throw.</returns>
    public static Exception Create(HttpStatusCode status, string body, string host)
    {
        if (status == HttpStatusCode.Unauthorized)
        {
            return new D365Exception(ConnectionErrorKeys.WindowsAuthenticationFailed, new TranslationArgument("host", host));
        }

        return Parse(body) is { } fault
            ? new FaultException<OrganizationServiceFault>(fault, new FaultReason(fault.Message))
            : new D365Exception(ConnectionErrorKeys.WebApiRequestFailed, new TranslationArgument("status", (int)status));
    }

    /// <summary>Reads the Dataverse error of an answer body.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The fault, or <see langword="null"/> when the body carries no error code.</returns>
    public static OrganizationServiceFault? Parse(string body)
    {
        var error = TryParse(body)?["error"] as JsonObject;
        var code = (error?["code"] as JsonValue)?.GetValue<string>();
        return Code(code) is { } value
            ? new OrganizationServiceFault { ErrorCode = value, Message = (error!["message"] as JsonValue)?.GetValue<string>() ?? code! }
            : null;
    }

    private static int? Code(string? code) =>
        code is not null && code.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(code.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? unchecked((int)value)
            : null;

    private static JsonObject? TryParse(string body)
    {
        try
        {
            return JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        // Stryker disable once Block : an empty catch block also returns null, so both mutants behave the same.
        {
            return null;
        }
    }
}
