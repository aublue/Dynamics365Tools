// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace D365Tools.Cli.Tests.TestSupport;

/// <summary>Runs <c>dvt</c> in process with a temporary configuration directory and captured streams.</summary>
internal sealed class CliHarness : IDisposable
{
    private readonly Dictionary<string, string> _variables = [];

    public CliHarness()
    {
        Directory = Path.Combine(Path.GetTempPath(), "dvt-tests-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        _variables["XDG_CONFIG_HOME"] = Path.Combine(Directory, "config");
        _variables["XDG_CACHE_HOME"] = Path.Combine(Directory, "cache");
        _variables["HOME"] = Directory;
    }

    public string Directory { get; }

    public StringWriter Out { get; } = new();

    public StringWriter Error { get; } = new();

    public bool ColorAllowed { get; set; }

    public string ProfileFile => Path.Combine(Directory, "config", "d365tools", "profiles.json");

    public void SetVariable(string name, string value) => _variables[name] = value;

    public Task<int> RunAsync(params string[] args) => RunAsync(null, args);

    public Task<int> RunAsync(Action<IServiceCollection>? configure, params string[] args)
    {
        var environment = new ProcessEnvironmentVariables(name => _variables.GetValueOrDefault(name));
        var streams = new CliStreams(Out, Error, ColorAllowed);
        return CliApplication.RunAsync(args, streams, environment, CancellationToken.None, configure);
    }

    public void Dispose()
    {
        Out.Dispose();
        Error.Dispose();
        System.IO.Directory.Delete(Directory, recursive: true);
    }
}
