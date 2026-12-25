using System;
using System.Collections.Generic;
using System.Text;

namespace SourceGit.Models
{
    public record GitIgnoreFile(string DisplayName, string FullPath, string Pattern, bool IsLocalOnly)
    {
        /// <summary>
        ///     The rule that only matches the given file or folder. Without the leading slash, it would match the same name in any
        ///     folder.
        /// </summary>
        public static string GetRuleOfPath(string path, bool isFolder)
        {
            var rule = $"/{Escape(path.Trim('/'))}";
            return isFolder && rule.Length > 1 ? $"{rule}/" : rule;
        }

        /// <param name="folder">Empty for all the folders</param>
        public static string GetRuleOfExtension(string folder, string extension)
        {
            var name = $"*{Escape(extension)}";
            return string.IsNullOrEmpty(folder) ? name : $"/{Escape(folder.Trim('/'))}/{name}";
        }

        /// <param name="pattern">A rule for the root of the repository, where the special characters of the names are escaped</param>
        public static List<GitIgnoreFile> GetSupported(string repo, string gitDir, string pattern)
        {
            var supported = new List<GitIgnoreFile>();

            // .gitignore in repository root.
            supported.Add(new(".gitignore", $"{repo}/.gitignore", pattern, false));

            // If pattern points to a file/directory that in sub-directory of repository, we should also support .gitignore in that sub-directory.
            var normalizedPattern = pattern.Trim('/');
            var lastDirIdx = normalizedPattern.LastIndexOf('/');
            if (lastDirIdx > 0)
            {
                var parentDir = Unescape(normalizedPattern.Substring(0, lastDirIdx));
                var overridedPattern = $"/{pattern.TrimStart('/').Substring(lastDirIdx + 1)}";
                supported.Add(new($"{parentDir}/.gitignore", $"{repo}/{parentDir}/.gitignore", overridedPattern, false));
            }

            // .git/info/exclude in git directory.
            var normalizedGitDir = gitDir.Replace('\\', '/');
            var testGitDir = $"{repo}/.git".Replace('\\', '/');
            if (normalizedGitDir.Equals(testGitDir, StringComparison.Ordinal))
                supported.Add(new(".git/info/exclude", $"{normalizedGitDir}/info/exclude", pattern, true));
            else
                supported.Add(new(".git/info/exclude", $"{gitDir}/info/exclude", pattern, true));

            return supported;
        }

        private static string Escape(string name)
        {
            var builder = new StringBuilder(name.Length + 8);
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];

                // A rule can't have line breaks, but `?` matches them.
                if (c is '\n' or '\r')
                    builder.Append('?');
                else if (c is '\\' or '*' or '?' or '[' || (c == ' ' && i == name.Length - 1))
                    builder.Append('\\').Append(c);
                else
                    builder.Append(c);
            }

            return builder.ToString();
        }

        private static string Unescape(string pattern)
        {
            var builder = new StringBuilder(pattern.Length);
            for (var i = 0; i < pattern.Length; i++)
            {
                if (pattern[i] == '\\' && i + 1 < pattern.Length)
                    i++;
                builder.Append(pattern[i]);
            }

            return builder.ToString();
        }
    }
}
