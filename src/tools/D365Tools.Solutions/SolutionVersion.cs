// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>The part of a solution version that <see cref="SolutionVersion.Bump"/> increases.</summary>
public enum VersionPart
{
    /// <summary>The first number; the others become 0.</summary>
    Major,

    /// <summary>The second number; build and revision become 0.</summary>
    Minor,

    /// <summary>The third number; the revision becomes 0.</summary>
    Build,

    /// <summary>The fourth number.</summary>
    Revision,
}

/// <summary>A solution version, four non-negative numbers <c>major.minor.build.revision</c>.</summary>
/// <param name="Major">The major number.</param>
/// <param name="Minor">The minor number.</param>
/// <param name="Build">The build number.</param>
/// <param name="Revision">The revision number.</param>
public readonly record struct SolutionVersion(int Major, int Minor, int Build, int Revision)
{
    /// <summary>Parses <c>x.y.z.w</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The version.</returns>
    /// <exception cref="D365Exception">The text is not four numbers separated by dots.</exception>
    public static SolutionVersion Parse(string text)
    {
        var parts = text.Split('.');
        var numbers = new int[4];
        var valid = parts.Length == 4;
        for (var i = 0; valid && i < 4; i++)
        {
            valid = int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]);
        }

        return valid
            ? new SolutionVersion(numbers[0], numbers[1], numbers[2], numbers[3])
            : throw Invalid(text);
    }

    /// <summary>Increases one part and resets the parts after it.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The new version.</returns>
    /// <exception cref="D365Exception">The part cannot be increased any further.</exception>
    public SolutionVersion Bump(VersionPart part)
    {
        try
        {
            return part switch
            {
                VersionPart.Major => new SolutionVersion(checked(Major + 1), 0, 0, 0),
                VersionPart.Minor => new SolutionVersion(Major, checked(Minor + 1), 0, 0),
                VersionPart.Build => new SolutionVersion(Major, Minor, checked(Build + 1), 0),
                _ => new SolutionVersion(Major, Minor, Build, checked(Revision + 1)),
            };
        }
        catch (OverflowException)
        {
            throw Invalid(ToString());
        }
    }

    /// <summary>Formats the version as <c>x.y.z.w</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString() =>
        string.Join('.', new[] { Major, Minor, Build, Revision }.Select(number => number.ToString(CultureInfo.InvariantCulture)));

    private static D365Exception Invalid(string value) => new(SolutionErrorKeys.VersionInvalid, new TranslationArgument("value", value));
}
