// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Mcp.Tests.TestSupport;

/// <summary>A string writer that counts flushes, to check that lines reach the stream immediately.</summary>
internal sealed class FlushCountingWriter : StringWriter
{
    public int Flushes { get; private set; }

    public override void Flush()
    {
        Flushes++;
        base.Flush();
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        Flushes++;
        return base.FlushAsync(cancellationToken);
    }
}
