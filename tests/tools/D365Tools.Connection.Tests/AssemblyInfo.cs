// SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Microsoft.VisualStudio.TestTools.UnitTesting;

// The tests exercise Linux behaviour (file modes, secret-tool, sh); CI runs on Linux only.
[assembly: SupportedOSPlatform("linux")]
[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]
