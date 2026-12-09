// SPDX-License-Identifier: AGPL-3.0-only

namespace S2.Spike;

/// <summary>Sample with a loop (timeout mutants) and an untested method (NoCoverage).</summary>
public static class Counter
{
    /// <summary>Counts down from a start value to zero.</summary>
    /// <param name="start">Start value.</param>
    /// <returns>Number of steps.</returns>
    public static int Steps(int start)
    {
        var steps = 0;
        for (var i = start; i > 0; i--)
        {
            steps++;
        }

        return steps;
    }

    /// <summary>Doubles a value; deliberately untested.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Twice the value.</returns>
    public static int Double(int value) => value * 2;
}
