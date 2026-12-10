// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Writes;

/// <summary><c>create</c>: one new record; the preview costs no roundtrip, the write one.</summary>
internal sealed class CreateTool() : WriteTool(WriteOperations.Create)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var name = arguments.RequiredString("table");
        var values = arguments.RequiredObject("values");
        var (table, validator) = await MetadataLookup.TableAsync(context, name, cancellationToken);
        var changes = ChangeSet.Build(table, validator, values, context.Settings.Access, update: false);
        return new WritePlan(
            WriteOperations.Create,
            table.Name,
            null,
            new JsonObject { ["values"] = changes.Preview },
            (writer, token) => writer.CreateAsync(changes.Apply(new Entity(table.Name)), token))
        {
            Columns = changes.Columns,
        };
    }
}

/// <summary><c>update</c>: changes columns of one record; the preview reads its name (one roundtrip), the write one.</summary>
internal sealed class UpdateTool() : WriteTool(WriteOperations.Update)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var name = arguments.RequiredString("table");
        var id = arguments.RequiredGuid("id");
        var values = arguments.RequiredObject("values");
        var (table, validator) = await MetadataLookup.TableAsync(context, name, cancellationToken);
        var changes = ChangeSet.Build(table, validator, values, context.Settings.Access, update: true);
        return new WritePlan(
            WriteOperations.Update,
            table.Name,
            id,
            new JsonObject { ["values"] = changes.Preview },
            async (writer, token) =>
            {
                await writer.UpdateAsync(changes.Apply(new Entity(table.Name, id)), token);
                return id;
            })
        {
            Columns = changes.Columns,
            NameSource = table,
        };
    }
}

/// <summary><c>delete</c>: deletes one record; the preview reads its name (one roundtrip), the write one.</summary>
internal sealed class DeleteTool() : WriteTool(WriteOperations.Delete)
{
    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var name = arguments.RequiredString("table");
        var id = arguments.RequiredGuid("id");
        var (table, _) = await MetadataLookup.TableAsync(context, name, cancellationToken);
        return new WritePlan(
            WriteOperations.Delete,
            table.Name,
            id,
            new JsonObject(),
            async (writer, token) =>
            {
                await writer.DeleteAsync(table.Name, id, token);
                return id;
            })
        {
            NameSource = table,
        };
    }
}

/// <summary>
/// <c>associate</c> and <c>disassociate</c>: link or unlink exactly one related record through a one-to-many or
/// many-to-many relationship of the table. No roundtrip for the preview, one for the write.
/// </summary>
internal sealed class RelationshipTool : WriteTool
{
    private readonly bool _disassociate;

    private RelationshipTool(string operation, bool disassociate)
        : base(operation)
    {
        _disassociate = disassociate;
    }

    /// <summary>Creates the <c>associate</c> tool.</summary>
    public static RelationshipTool Associate() => new(WriteOperations.Associate, disassociate: false);

    /// <summary>Creates the <c>disassociate</c> tool.</summary>
    public static RelationshipTool Disassociate() => new(WriteOperations.Disassociate, disassociate: true);

    protected override async Task<WritePlan> PlanAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken)
    {
        var name = arguments.RequiredString("table");
        var id = arguments.RequiredGuid("id");
        var relationshipName = arguments.RequiredString("relationship");
        var relatedName = arguments.RequiredString("relatedTable");
        var relatedId = arguments.RequiredGuid("relatedId");
        var (table, _) = await MetadataLookup.TableAsync(context, name, cancellationToken);
        context.Settings.Access.EnsureTable(relatedName);
        var relationship = Find(table, relationshipName, relatedName);
        if (relationship.Column is { } lookup)
        {
            context.Settings.Access.EnsureColumn(relationship.Table, lookup);
        }

        var details = new JsonObject
        {
            ["relationship"] = relationship.Name,
            ["relatedTable"] = relationship.Table,
            ["relatedId"] = relatedId.ToString(),
        };
        var sdkRelationship = new Relationship(relationship.Name);
        if (string.Equals(relationship.Table, table.Name, StringComparison.OrdinalIgnoreCase))
        {
            // A self-referencing relationship needs a role; the given record is the referenced (parent) side.
            sdkRelationship.PrimaryEntityRole = EntityRole.Referenced;
        }

        var related = new EntityReferenceCollection { new EntityReference(relationship.Table, relatedId) };
        return new WritePlan(Descriptor.Name, table.Name, id, details, async (writer, token) =>
        {
            await (_disassociate
                ? writer.DisassociateAsync(table.Name, id, sdkRelationship, related, token)
                : writer.AssociateAsync(table.Name, id, sdkRelationship, related, token));
            return id;
        });
    }

    private static RelationshipInfo Find(TableInfo table, string name, string relatedTable) =>
        table.Relationships.FirstOrDefault(relationship =>
            relationship.Kind != RelationshipKinds.ManyToOne
            && string.Equals(relationship.Name, name, StringComparison.OrdinalIgnoreCase)
            && string.Equals(relationship.Table, relatedTable, StringComparison.OrdinalIgnoreCase))
        ?? throw new D365Exception(
            McpErrorKeys.RelationshipUnknown,
            new TranslationArgument("table", table.Name),
            new TranslationArgument("relationship", name),
            new TranslationArgument("relatedTable", relatedTable));
}
