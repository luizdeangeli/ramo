using System;

namespace SourceGit.Models
{
    /// <summary>
    ///     The question that git or SSH sends to the askpass program.
    /// </summary>
    public static class AskpassPrompt
    {
        /// <summary>
        ///     The same program is called for user names (`Username for 'https://host': `) and for the confirmation of unknown SSH
        ///     hosts, which are not secrets. Anything else is hidden while it's typed.
        /// </summary>
        public static bool IsSecret(string prompt)
        {
            return !prompt.StartsWith("Username for ", StringComparison.Ordinal) &&
                !prompt.Contains("(yes/no", StringComparison.OrdinalIgnoreCase);
        }
    }
}
