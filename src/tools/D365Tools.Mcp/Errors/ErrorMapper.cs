// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.ServiceModel;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.PowerPlatform.Dataverse.Client.Utils;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Errors;

/// <summary>
/// Maps any exception of a tool call to an error key. Own errors keep their key; Dataverse faults are mapped by
/// fault code (service protection limits carry a retry-after hint); everything else becomes
/// <see cref="McpErrorKeys.Unexpected"/>. Original messages never reach the client; they belong in logs only.
/// </summary>
internal static class ErrorMapper
{
    /// <summary>Retry hint when a throttling fault carries no Retry-After value.</summary>
    public static readonly TimeSpan DefaultRetryAfter = TimeSpan.FromSeconds(30);

    private const string RetryAfterDetail = "Retry-After";

    // Service protection limits: number of requests, combined execution time, concurrent requests.
    private static readonly HashSet<int> ThrottlingCodes = [unchecked((int)0x80072322), unchecked((int)0x80072321), unchecked((int)0x80072326)];

    private static readonly Dictionary<int, TranslationKey> Codes = new()
    {
        [unchecked((int)0x80040217)] = McpErrorKeys.RecordNotFound,
        [unchecked((int)0x80040220)] = McpErrorKeys.AccessDenied,
        [unchecked((int)0x80040203)] = McpErrorKeys.InvalidRequest,
        [unchecked((int)0x80041102)] = McpErrorKeys.InvalidRequest,
        [unchecked((int)0x80041103)] = McpErrorKeys.InvalidRequest,
    };

    /// <summary>Maps an exception.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The error.</returns>
    public static D365Error Map(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (var current = exception; current is not null; current = current.InnerException)
        {
            var error = MapOne(current);
            if (error is not null)
            {
                return error;
            }
        }

        return new D365Error(McpErrorKeys.Unexpected);
    }

    /// <summary>Maps a Dataverse fault code.</summary>
    /// <param name="code">The fault code.</param>
    /// <param name="retryAfter">The Retry-After value of the fault, if any.</param>
    /// <returns>The error.</returns>
    public static D365Error MapCode(int code, TimeSpan? retryAfter)
    {
        if (ThrottlingCodes.Contains(code))
        {
            var seconds = (int)Math.Ceiling((retryAfter ?? DefaultRetryAfter).TotalSeconds);
            return new D365Error(McpErrorKeys.Throttled, new TranslationArgument("seconds", Math.Max(seconds, 1)));
        }

        return Codes.TryGetValue(code, out var key)
            ? new D365Error(key)
            : new D365Error(McpErrorKeys.DataverseFailed, new TranslationArgument("code", "0x" + code.ToString("X8", CultureInfo.InvariantCulture)));
    }

    private static D365Error? MapOne(Exception exception) => exception switch
    {
        D365Exception own => own.Error,
        FaultException<OrganizationServiceFault> fault when fault.Detail is not null => MapCode(fault.Detail.ErrorCode, RetryAfter(fault.Detail)),
        DataverseOperationException operation => MapCode(operation.HResult, null),
        _ => null,
    };

    private static TimeSpan? RetryAfter(OrganizationServiceFault fault) =>
        fault.ErrorDetails is not null && fault.ErrorDetails.TryGetValue(RetryAfterDetail, out var value) && value is TimeSpan span
            ? span
            : null;
}
