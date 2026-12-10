// SPDX-License-Identifier: AGPL-3.0-only

using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Metadata;

/// <summary>
/// Where metadata comes from: the environment (live) or a local snapshot folder. Sources do not cache; the
/// <see cref="MetadataCache"/> does. Calls to the environment go through the reader so that they are counted.
/// </summary>
internal interface IMetadataSource
{
    /// <summary>Loads the index: every table with its columns (names, display names, types).</summary>
    /// <param name="reader">The Dataverse read operations of the current call.</param>
    /// <param name="previous">The previous index; a live source refreshes it by delta when it carries a stamp.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The index and what changed.</returns>
    Task<IndexLoad> LoadIndexAsync(IDataverseReader reader, MetadataIndex? previous, CancellationToken cancellationToken);

    /// <summary>Loads the full description of one table.</summary>
    /// <param name="reader">The Dataverse read operations of the current call.</param>
    /// <param name="table">The logical name of a table that is in the index.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The table.</returns>
    Task<TableInfo> LoadTableAsync(IDataverseReader reader, string table, CancellationToken cancellationToken);

    /// <summary>Loads a global choice.</summary>
    /// <param name="reader">The Dataverse read operations of the current call.</param>
    /// <param name="name">The name of the choice.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The choice, or null when it does not exist.</returns>
    Task<ChoiceSetInfo?> LoadChoiceSetAsync(IDataverseReader reader, string name, CancellationToken cancellationToken);
}
