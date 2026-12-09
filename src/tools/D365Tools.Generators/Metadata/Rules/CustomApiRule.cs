// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;

namespace D365Tools.Generators.Metadata.Rules;

/// <summary>A bound custom API names its table; an unbound one must not.</summary>
internal sealed class CustomApiRule : ISnapshotRule
{
    /// <inheritdoc/>
    public IEnumerable<Diagnostic> Check(MetadataSnapshot snapshot) =>
        snapshot.CustomApis
            .Where(api => api.BindingType == CustomApiBinding.Global != api.BoundTable is null)
            .Select(api => new Diagnostic(
                DiagnosticCodes.MetadataInvalid,
                $"The custom API \"{api.UniqueName}\" has binding type {MetadataNames.Json(api.BindingType)} and must {(api.BoundTable is null ? "name its" : "not name a")} bound table.",
                SnapshotFiles.CustomApis(snapshot)));
}
