// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Testing;

/// <summary>Thrown by the assertion helpers of the recording fakes. Test frameworks report it as a failed test.</summary>
public sealed class FakeAssertionException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What was expected and what was found.</param>
    public FakeAssertionException(string message)
        : base(message)
    {
    }
}
