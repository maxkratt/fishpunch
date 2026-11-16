using System;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Reads launch arguments written <c>-name value</c>, <c>-name=value</c>, <c>--name value</c> or <c>--name=value</c>.
    /// </summary>
    internal static class FishPunchCommandLine
    {
        /// <summary>
        /// Finds the value of <paramref name="name"/>, ignoring case. The last occurrence wins.
        /// </summary>
        /// <returns>True when the argument is present with a value.</returns>
        internal static bool TryGetValue(string[] arguments, string name, out string value)
        {
            value = null;

            if (arguments is null)
                return false;

            for (int i = 0; i < arguments.Length; i++)
            {
                string argument = arguments[i];

                if (string.IsNullOrEmpty(argument) || argument[0] != '-')
                    continue;

                string trimmed = argument.TrimStart('-');
                int equalsIndex = trimmed.IndexOf('=');
                string argumentName = equalsIndex < 0 ? trimmed : trimmed.Substring(0, equalsIndex);

                if (!string.Equals(argumentName, name, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (equalsIndex >= 0)
                    value = trimmed.Substring(equalsIndex + 1);
                else if (i + 1 < arguments.Length && !IsArgumentName(arguments[i + 1]))
                    value = arguments[i + 1];
            }

            return !string.IsNullOrEmpty(value);
        }

        /// <summary>
        /// True for an argument that starts a new name rather than being a value. A negative number is a value.
        /// </summary>
        private static bool IsArgumentName(string argument) => !string.IsNullOrEmpty(argument) && argument[0] == '-' && !(argument.Length > 1 && char.IsDigit(argument[1]));
    }
}
