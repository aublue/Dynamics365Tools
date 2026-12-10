// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Writes;

/// <summary>What only write tools get: the write operations, the session safeguards, the user dialog and the audit.</summary>
/// <param name="Writer">The write operations (counted as roundtrips with the reads of the call).</param>
/// <param name="Session">The session safeguards.</param>
/// <param name="Confirmation">Asks the user, when the client supports it.</param>
/// <param name="Audit">Collects what the audit line records about the write.</param>
internal sealed record WriteAccess(IDataverseWriter Writer, WriteSession Session, IConfirmationChannel Confirmation, WriteAudit Audit);

/// <summary>
/// The audit details of one write call, filled in while the call runs so that failures are audited as well. Holds
/// column names only, never values or tokens.
/// </summary>
internal sealed class WriteAudit
{
    /// <summary>The stage of a previewed call (a token was issued).</summary>
    public const string Preview = "preview";

    /// <summary>The stage of a call that sent the write to Dataverse.</summary>
    public const string Execute = "execute";

    /// <summary>The stage of a call the user declined.</summary>
    public const string Declined = "declined";

    /// <summary>Gets or sets the operation (<c>create</c>, <c>update</c> ...).</summary>
    public string? Operation { get; set; }

    /// <summary>Gets or sets the table.</summary>
    public string? Table { get; set; }

    /// <summary>Gets or sets the record id.</summary>
    public Guid? Id { get; set; }

    /// <summary>Gets or sets the names of the changed columns.</summary>
    public IReadOnlyList<string>? Columns { get; set; }

    /// <summary>Gets or sets how far the call got: <see cref="Preview"/>, <see cref="Execute"/> or <see cref="Declined"/>.</summary>
    public string? Stage { get; set; }

    /// <summary>Gets or sets how the write was confirmed: <c>token</c> or <c>elicitation</c>.</summary>
    public string? Confirmation { get; set; }
}
