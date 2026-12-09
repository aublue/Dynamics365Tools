// SPDX-License-Identifier: AGPL-3.0-only

// Fixture only (not compiled): the unused-key check finds the reference below.
namespace Acme.Sample;

internal static class Usage
{
    public static object Text => Acme.Texts.TextKeys.Used.Text;
}
