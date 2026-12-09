// SPDX-License-Identifier: AGPL-3.0-only

using System;

namespace D365Tools.Connection.Tokens;

/// <summary>Builds the OAuth scope for a Dataverse environment.</summary>
public static class DataverseScope
{
    /// <summary>Returns the <c>.default</c> scope of the environment, for example <c>https://contoso.crm.dynamics.com/.default</c>.</summary>
    /// <param name="environmentUrl">The absolute environment URL; path and query are ignored.</param>
    /// <returns>The scope.</returns>
    public static string For(Uri environmentUrl)
    {
        ArgumentNullException.ThrowIfNull(environmentUrl);
        return environmentUrl.GetLeftPart(UriPartial.Authority) + "/.default";
    }
}
