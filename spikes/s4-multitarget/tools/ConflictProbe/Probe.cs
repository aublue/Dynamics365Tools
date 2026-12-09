// SPDX-License-Identifier: AGPL-3.0-only
using Microsoft.Xrm.Sdk;

namespace S4.Probe;

public static class Probe
{
    public static Entity Make() => new Entity("account");

    public static void Main(string[] args) { if (args.Length > 0) { var n = System.Reflection.AssemblyName.GetAssemblyName(args[0]); System.Console.WriteLine(n + " token=" + System.Convert.ToHexString(n.GetPublicKeyToken() ?? System.Array.Empty<byte>())); return; } Show(); }

    private static void Show() => System.Console.WriteLine(typeof(Entity).Assembly.Location + " " + typeof(Entity).Assembly.GetName().Version);
}
