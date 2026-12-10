// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Testing.Data;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.ConfigData.Tests.TestSupport;

/// <summary>Reads the writes an import sent.</summary>
internal static class Sent
{
    public static List<ExecuteMultipleRequest> Batches(InMemoryOrganizationService service) =>
        service.Diagnostics.Requests.OfType<ExecuteMultipleRequest>().ToList();

    public static List<OrganizationRequest> Requests(InMemoryOrganizationService service) =>
        Batches(service).SelectMany(batch => batch.Requests).ToList();

    /// <summary>One line per request: message, table and the sorted column names.</summary>
    public static List<string> Lines(InMemoryOrganizationService service) => Requests(service).Select(Line).ToList();

    private static string Line(OrganizationRequest request) => request switch
    {
        CreateRequest create => $"Create {create.Target.LogicalName} {Columns(create.Target)}",
        UpdateRequest update => $"Update {update.Target.LogicalName} {Columns(update.Target)}",
        DeleteRequest delete => $"Delete {delete.Target.LogicalName}",
        AssociateRequest associate => $"Associate {associate.Relationship.SchemaName} {associate.Target.LogicalName}->{associate.RelatedEntities[0].LogicalName}",
        DisassociateRequest disassociate => $"Disassociate {disassociate.Relationship.SchemaName} {disassociate.Target.LogicalName}->{disassociate.RelatedEntities[0].LogicalName}",
        _ => request.RequestName,
    };

    private static string Columns(Entity entity) => string.Join(",", entity.Attributes.Keys.Order(System.StringComparer.Ordinal));
}

/// <summary>Reads placeholder values of errors.</summary>
internal static class ErrorArguments
{
    public static object? Arg(this D365Tools.Runtime.Errors.D365Exception error, string name) =>
        error.Error.Arguments.TryGetValue(name, out var value) ? value : null;
}
