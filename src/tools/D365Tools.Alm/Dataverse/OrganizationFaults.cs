// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Alm.Dataverse;

/// <summary>Recognizes the Dataverse faults that mean "somebody else was faster".</summary>
internal static class OrganizationFaults
{
    /// <summary>A record with the same id exists (0x80040237).</summary>
    public const int DuplicateRecord = unchecked((int)0x80040237);

    /// <summary>The row version does not match (0x80060882).</summary>
    public const int ConcurrencyVersionMismatch = unchecked((int)0x80060882);

    /// <summary>The record does not exist (0x80040217).</summary>
    public const int ObjectDoesNotExist = unchecked((int)0x80040217);

    /// <summary>Whether the exception is an organization service fault with one of the codes.</summary>
    /// <param name="exception">The exception.</param>
    /// <param name="codes">The error codes.</param>
    /// <returns>Whether it matches.</returns>
    public static bool Is(Exception exception, params int[] codes) =>
        exception is FaultException<OrganizationServiceFault> fault && Array.IndexOf(codes, fault.Detail.ErrorCode) >= 0;
}
