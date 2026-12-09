// SPDX-License-Identifier: AGPL-3.0-only
// Writes a throwaway strong-name key pair (.snk, PRIVATEKEYBLOB, RSA 2048) without sn.exe.
using System;
using System.IO;
using System.Security.Cryptography;

static class Program
{
    static void Main(string[] args)
    {
        using var rsa = RSA.Create(2048);
        var p = rsa.ExportParameters(true);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(new byte[] { 0x07, 0x02, 0x00, 0x00, 0x00, 0x24, 0x00, 0x00 }); // PRIVATEKEYBLOB, CALG_RSA_SIGN
        w.Write(0x32415352); // "RSA2"
        w.Write(p.Modulus!.Length * 8);
        var exp = new byte[4];
        for (int i = 0; i < p.Exponent!.Length; i++) exp[i] = p.Exponent[p.Exponent.Length - 1 - i];
        w.Write(exp);
        foreach (var part in new[] { p.Modulus, p.P, p.Q, p.DP, p.DQ, p.InverseQ, p.D })
        {
            var b = (byte[])part!.Clone();
            Array.Reverse(b);
            w.Write(b);
        }
        File.WriteAllBytes(args[0], ms.ToArray());
    }
}
