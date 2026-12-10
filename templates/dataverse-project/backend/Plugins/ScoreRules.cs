// SPDX-License-Identifier: MIT

using System;
using Acme.Texts;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace Acme.Plugins;

/// <summary>The business rules of the score, free of any platform type so they are easy to test.</summary>
public static class ScoreRules
{
    /// <summary>The largest weight accepted.</summary>
    public const decimal MaximumWeight = 10m;

    /// <summary>The highest score.</summary>
    public const decimal MaximumScore = 100m;

    /// <summary>Throws a keyed error unless the weight is above 0 and at most <see cref="MaximumWeight"/>.</summary>
    /// <param name="weight">The requested weight.</param>
    public static void EnsureWeight(decimal weight)
    {
        if (weight <= 0m || weight > MaximumWeight)
        {
            throw new D365Exception(
                TextKeys.Score.WeightInvalid,
                new TranslationArgument("maximum", MaximumWeight),
                new TranslationArgument("weight", weight));
        }
    }

    /// <summary>Scores a credit limit: one point per 1,000 of credit limit times the weight, at most <see cref="MaximumScore"/>.</summary>
    /// <param name="creditLimit">The credit limit, or <see langword="null"/> when it is not part of the score.</param>
    /// <param name="weight">The weight.</param>
    /// <returns>The score.</returns>
    public static decimal Score(decimal? creditLimit, decimal weight)
    {
        return Math.Min(MaximumScore, (creditLimit ?? 0m) / 1000m * weight);
    }

    /// <summary>Gets the text key of the rating of a score.</summary>
    /// <param name="score">The score.</param>
    /// <returns>The key of high, medium or low.</returns>
    public static TranslationKey Rating(decimal score)
    {
        if (score >= 75m)
        {
            return TextKeys.Rating.High;
        }

        return score >= 40m ? TextKeys.Rating.Medium : TextKeys.Rating.Low;
    }
}
