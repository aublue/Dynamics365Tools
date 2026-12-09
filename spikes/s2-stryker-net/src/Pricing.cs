// SPDX-License-Identifier: AGPL-3.0-only

namespace S2.Spike;

/// <summary>Tracing abstraction, stands in for ITracingService.</summary>
public interface ITracer
{
    /// <summary>Writes a trace message.</summary>
    /// <param name="message">The message.</param>
    void Trace(string message);
}

/// <summary>Sample logic with branches and a trace call.</summary>
public sealed class Pricing(ITracer tracer)
{
    /// <summary>Applies a discount for quantities of ten or more.</summary>
    /// <param name="quantity">Item count.</param>
    /// <param name="unitPrice">Price per item.</param>
    /// <returns>The total price.</returns>
    public decimal Total(int quantity, decimal unitPrice)
    {
        tracer.Trace("Total quantity=" + quantity);
        var total = quantity * unitPrice;
        if (quantity >= 10)
        {
            total *= 0.9m;
        }

        return total;
    }

    /// <summary>Clamps a value to an upper bound.</summary>
    /// <param name="value">The value.</param>
    /// <param name="max">Upper bound.</param>
    /// <returns>The clamped value.</returns>
    public int ClampToMax(int value, int max)
    {
        tracer.Trace("Clamp");
        // Stryker disable once Equality : value == max yields max either way (equivalent mutant)
        return value > max ? max : value;
    }
}
