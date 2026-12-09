// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.IO;

namespace D365Tools.Generators.Metadata.Rules;

/// <summary>A check on a snapshot whose files were read successfully.</summary>
internal interface ISnapshotRule
{
    /// <summary>Returns the problems found.</summary>
    IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot);
}

/// <summary>File paths for the diagnostics of snapshot rules.</summary>
internal static class SnapshotFiles
{
    /// <summary>The file of a table, relative to the configuration directory.</summary>
    public static string Of(MetadataSnapshot snapshot, TableMetadata table) =>
        RelativePath.Combine(snapshot.Folder, MetadataSnapshot.TableFileName(table.LogicalName));

    /// <summary>The file of the global choices, relative to the configuration directory.</summary>
    public static string OptionSets(MetadataSnapshot snapshot) =>
        RelativePath.Combine(snapshot.Folder, MetadataSnapshot.OptionSetsFileName);

    /// <summary>The file of the custom APIs, relative to the configuration directory.</summary>
    public static string CustomApis(MetadataSnapshot snapshot) =>
        RelativePath.Combine(snapshot.Folder, MetadataSnapshot.CustomApisFileName);
}
