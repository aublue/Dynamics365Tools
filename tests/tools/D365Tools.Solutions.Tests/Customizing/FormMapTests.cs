// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class FormMapTests
{
    private static readonly IReadOnlySet<string> Required = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ownerid", "dtm5_code" };

    [TestMethod]
    [DataRow("a")]
    [DataRow("b")]
    [DataRow("c")]
    [DataRow("e")]
    public void Render_MatchesTheGoldenMap(string probe)
    {
        var map = FormMap.Render(FormLayoutTests.Probe(probe), Required);
        var golden = Path.Combine(AppContext.BaseDirectory, "FormFixtures", "uci-probe-" + probe + ".map.txt");
        if (Environment.GetEnvironmentVariable("D365T_UPDATE_GOLDEN") is { Length: > 0 } target)
        {
            File.WriteAllText(Path.Combine(target, "uci-probe-" + probe + ".map.txt"), map + "\n");
        }

        Assert.AreEqual(File.ReadAllText(golden).TrimEnd('\n'), map);
    }
}
