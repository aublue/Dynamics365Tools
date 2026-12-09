// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.I18n;

/// <summary>Rules for placeholder names: one or more ASCII letters, digits or underscores.</summary>
internal static class PlaceholderName
{
    public static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var character in name!)
        {
            if (!IsNameCharacter(character))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsNameCharacter(char character) =>
        character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';
}
