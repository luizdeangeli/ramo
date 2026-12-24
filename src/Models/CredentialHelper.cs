using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SourceGit.Models
{
    public static partial class CredentialHelper
    {
        [GeneratedRegex(@"^credential\.(?:(.*?)\.)?helper(?: (.*))?$")]
        private static partial Regex REG_CONFIG();

        /// <summary>
        ///     Reads the output of `git config --get-regexp` for the helpers, in the order that git calls them. The ones that are
        ///     only for an URL have it between parentheses.
        /// </summary>
        public static List<string> Parse(string output)
        {
            var helpers = new List<string>();
            foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var match = REG_CONFIG().Match(line);
                if (!match.Success)
                    continue;

                var suffix = match.Groups[1].Success ? $" ({Remote.HidePassword(match.Groups[1].Value)})" : string.Empty;
                var value = match.Groups[2].Value.Trim();

                // An empty value discards the helpers that came before.
                if (value.Length > 0)
                    helpers.Add(value + suffix);
                else if (suffix.Length > 0)
                    helpers.RemoveAll(x => x.EndsWith(suffix, StringComparison.Ordinal));
                else
                    helpers.Clear();
            }

            return helpers;
        }
    }
}
