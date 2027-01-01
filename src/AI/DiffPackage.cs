using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SourceGit.AI
{
    /// <summary>
    ///     The changes to be sent to an AI agent, one part for each file, so that the files that may hold secrets can be left out.
    /// </summary>
    public partial class DiffPackage
    {
        public const int MaxCharsPerFile = 60_000;
        public const int MaxChars = 200_000;
        public const int MaxOmittedNames = 100;

        public class FileDiff
        {
            public string Path { get; init; } = string.Empty;
            public string OldPath { get; init; } = string.Empty;
            public string Text { get; init; } = string.Empty;
            public bool IsSensitive { get; init; }
        }

        public List<FileDiff> Files { get; } = [];
        public List<string> SensitiveFiles => Files.FindAll(x => x.IsSensitive).ConvertAll(x => x.Path);

        public List<string> GetSensitiveDescriptions()
        {
            return Files.FindAll(file => file.IsSensitive).ConvertAll(file =>
                $"{file.Path} · {App.Text(IsSensitivePath(file.Path) || IsSensitivePath(file.OldPath) ?
                    "ReviewAI.SensitiveName" : "ReviewAI.SensitiveContent")}");
        }

        /// <summary>
        ///     Wraps a text that is not a diff (an error, a log, a list) as the only file of a package, so that it goes through
        ///     the same checks and limits of the changes.
        /// </summary>
        public static string FromText(string name, string text)
        {
            var builder = new StringBuilder($"diff --git a/{name} b/{name}\n--- a/{name}\n+++ b/{name}\n@@ -0,0 +1 @@\n");
            foreach (var line in (text ?? string.Empty).ReplaceLineEndings("\n").TrimEnd().Split('\n'))
                builder.Append('+').Append(line).Append('\n');
            return builder.ToString();
        }

        /// <summary>
        ///     Puts together the patches that a hosting service gives for each file of a pull request, which come without the
        ///     file header. With the real paths, the sensitive files are held back as in a local diff.
        /// </summary>
        /// <returns>The diff and the paths that came without a patch (binary or too large for the service).</returns>
        public static (string Diff, List<string> WithoutPatch) FromPatches(IEnumerable<(string Path, string Patch)> files)
        {
            var builder = new StringBuilder();
            var without = new List<string>();
            foreach (var (path, patch) in files)
            {
                // A path that could be taken for another line of the diff is left out.
                if (string.IsNullOrWhiteSpace(path) || path.AsSpan().IndexOfAny('\n', '\r', '\0') >= 0)
                    continue;

                if (string.IsNullOrWhiteSpace(patch))
                {
                    without.Add(path);
                    continue;
                }

                builder.Append($"diff --git a/{path} b/{path}\n--- a/{path}\n+++ b/{path}\n");
                foreach (var line in patch.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'))
                {
                    // Only what a patch has: a line that would start another file here becomes content.
                    var ok = line.Length > 0 && line[0] is ' ' or '+' or '-' or '@' or '\\';
                    builder.Append(ok ? line : " " + line).Append('\n');
                }
            }

            return (builder.ToString(), without);
        }

        public static DiffPackage Parse(string diff)
        {
            var package = new DiffPackage();
            var lines = (diff ?? string.Empty).Split('\n');
            var start = -1;

            // The lines of a file always start with a space, a sign or `@`, so they can't be taken for a header.
            for (var i = 0; i <= lines.Length; i++)
            {
                if (i < lines.Length && !lines[i].StartsWith("diff --", StringComparison.Ordinal))
                    continue;

                if (start >= 0)
                    package.Files.Add(ParseFile(lines.AsSpan(start, i - start)));
                start = i;
            }

            return package;
        }

        /// <summary>
        ///     Identifies the files that may hold secrets and what is in them. A decision of the user is only valid for the same value.
        /// </summary>
        public string GetSensitiveContentId()
        {
            var builder = new StringBuilder();
            foreach (var file in Files)
            {
                if (file.IsSensitive)
                    builder.Append(file.Path).Append('\0').Append(file.Text).Append('\0');
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
        }

        /// <summary>
        ///     Returns the text to send, the number of files in it and whether something was cut because of the limits.
        /// </summary>
        public (string Text, int Count, bool IsCut) Build(bool includeSensitive)
        {
            var builder = new StringBuilder();
            var omitted = new List<string>();
            var count = 0;
            var isCut = false;

            foreach (var file in Files)
            {
                if (file.IsSensitive && !includeSensitive)
                {
                    omitted.Add(file.Path);
                    continue;
                }

                var left = Math.Min(MaxCharsPerFile, MaxChars - builder.Length);
                if (left <= 0)
                {
                    omitted.Add(file.Path);
                    isCut = true;
                    continue;
                }

                count++;
                if (file.Text.Length > left)
                {
                    builder.Append(file.Text, 0, left).Append("\n[the rest of this file was cut]\n");
                    isCut = true;
                }
                else
                {
                    builder.Append(file.Text).Append('\n');
                }
            }

            if (omitted.Count > 0)
            {
                builder.Append("[changed files not included: ").AppendJoin(", ", omitted.GetRange(0, Math.Min(omitted.Count, MaxOmittedNames)));
                if (omitted.Count > MaxOmittedNames)
                    builder.Append($" and {omitted.Count - MaxOmittedNames} more");
                builder.Append("]\n");
            }

            return (builder.ToString(), count, isCut);
        }

        /// <summary>
        ///     Gets the changes of one file, or why they can't be sent. Used by the agents that ask for one file at a time, which
        ///     may ask for a file that was left out or for a whole folder.
        /// </summary>
        public bool TryRead(string path, bool includeSensitive, out string text)
        {
            var name = (path ?? string.Empty).Trim().Trim('"', '\'', '`');
            if (name.StartsWith("./", StringComparison.Ordinal))
                name = name.Substring(2);

            var found = Files.FindAll(x => x.Path.Equals(name, StringComparison.Ordinal));
            if (found.Count == 0)
                found = Files.FindAll(x => x.OldPath.Equals(name, StringComparison.Ordinal));

            if (found.Count == 0)
            {
                text = "[there are no changes in this file]";
                return false;
            }

            if (!includeSensitive && found.Exists(x => x.IsSensitive))
            {
                text = "[not included: this file may hold secrets]";
                return false;
            }

            text = string.Join('\n', found.ConvertAll(x => x.Text));
            return true;
        }

        public static bool IsSensitivePath(string path)
        {
            var name = Path.GetFileName(path ?? string.Empty);
            return !REG_SAMPLE_NAME().IsMatch(name) && (REG_SENSITIVE_NAME().IsMatch(name) || REG_SENSITIVE_PATH().IsMatch(path ?? string.Empty));
        }

        public static bool HasSecret(string text)
        {
            return REG_SECRET().IsMatch(text ?? string.Empty);
        }

        private static FileDiff ParseFile(ReadOnlySpan<string> lines)
        {
            var path = string.Empty;
            var old = string.Empty;

            foreach (var line in lines)
            {
                if (line.StartsWith("@@", StringComparison.Ordinal))
                    break;
                if (line.StartsWith("--- ", StringComparison.Ordinal))
                    old = CleanPath(line.Substring(4), "a/", old);
                else if (line.StartsWith("+++ ", StringComparison.Ordinal))
                    path = CleanPath(line.Substring(4), "b/", path);
                else if (line.StartsWith("rename from ", StringComparison.Ordinal))
                    old = CleanPath(line.Substring(12), null, old);
                else if (line.StartsWith("rename to ", StringComparison.Ordinal))
                    path = CleanPath(line.Substring(10), null, path);
            }

            // Binary, empty and combined diffs may only have the name in the header.
            var header = lines[0];
            if (path.Length == 0 && old.Length == 0)
            {
                var idx = header.LastIndexOf(" b/", StringComparison.Ordinal);
                if (idx < 0)
                    idx = header.LastIndexOf(" \"b/", StringComparison.Ordinal);
                path = idx > 0
                    ? CleanPath(header.Substring(idx + 1), "b/", header)
                    : header.Substring(header.IndexOf(' ', 6) + 1);
            }

            if (path.Length == 0)
                path = old;

            var text = string.Join('\n', lines.ToArray()).TrimEnd('\n');
            return new FileDiff()
            {
                Path = path,
                OldPath = old,
                Text = text,
                IsSensitive = IsSensitivePath(path) || IsSensitivePath(old) || HasSecret(text),
            };
        }

        private static string CleanPath(string text, string prefix, string fallback)
        {
            text = text.TrimEnd('\t', '\r').Trim('"');
            if (text.Equals("/dev/null", StringComparison.Ordinal))
                return fallback;
            return prefix != null && text.StartsWith(prefix, StringComparison.Ordinal) ? text.Substring(prefix.Length) : text;
        }

        [GeneratedRegex(@"\.(example|sample|template|dist|md)$", RegexOptions.IgnoreCase)]
        private static partial Regex REG_SAMPLE_NAME();

        [GeneratedRegex(@"^(\.env(\..+)?|.+\.env|\.envrc|.+\.(pem|key|p8|pfx|p12|jks|keystore|kdbx|ppk|ovpn|tfstate|tfvars)|id_(rsa|dsa|ecdsa|ed25519)|\.netrc|\.npmrc|\.pypirc|\.pgpass|\.htpasswd|\.git-credentials|\.vault_pass|kubeconfig|.+\.kubeconfig|credentials(\..+)?|secrets?\.(json|ya?ml|toml|ini|txt|php|properties)|service[-_]?account.*\.json)$", RegexOptions.IgnoreCase)]
        private static partial Regex REG_SENSITIVE_NAME();

        [GeneratedRegex(@"(^|/)(\.kube/config|\.docker/config\.json)$", RegexOptions.IgnoreCase)]
        private static partial Regex REG_SENSITIVE_PATH();

        // Private keys, tokens with a well-known format (AWS, GitHub, GitLab, Slack, Google, OpenAI, Anthropic, Stripe, npm, Hugging
        // Face, SendGrid and Azure Storage) and passwords in a URL, except when a variable or a mark is in the place of the password.
        [GeneratedRegex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----|\bAKIA[0-9A-Z]{16}\b|\bgh[pousr]_[A-Za-z0-9]{36,}|\bgithub_pat_[A-Za-z0-9_]{40,}|\bglpat-[\w-]{20,}|\bxox[abprs]-[\w-]{10,}|\bAIza[\w-]{35}|\bsk-[A-Za-z0-9_-]{32,}|\b[sr]k_live_[A-Za-z0-9]{16,}|\bnpm_[A-Za-z0-9]{36}|\bhf_[A-Za-z0-9]{30,}|\bSG\.[\w-]{16,}\.[\w-]{16,}|\bAccountKey=[A-Za-z0-9+/]{40,}|\b[A-Za-z][A-Za-z0-9+.-]*://[^\s/:@""'<>]*:(?!\$\{|\$\(|\$[A-Za-z_]+@|[<{%*])[^\s/@""'<>]+@")]
        private static partial Regex REG_SECRET();
    }
}
