using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Reads what is sent to an AI agent. The whole text must fit in the limit, since a file that was read only in part could
    ///     hold a secret in the other part.
    /// </summary>
    public class ReadForAI : Command
    {
        public const int MaxChars = 10_000_000;

        // A text converter may decrypt what the repository keeps encrypted.
        private const string DIFF_OPTIONS = "--no-color --no-ext-diff --no-textconv --src-prefix=a/ --dst-prefix=b/";

        private ReadForAI(string repo, string args)
        {
            WorkingDirectory = repo;
            Context = repo;
            Args = $"--literal-pathspecs {args}";
        }

        public static ReadForAI Staged(string repo, string amendParent, List<string> files)
        {
            var parent = string.IsNullOrEmpty(amendParent) ? string.Empty : $"{amendParent} ";
            return new ReadForAI(repo, $"diff {DIFF_OPTIONS} --cached {parent}{ToPathspec(files)}");
        }

        public static ReadForAI Unstaged(string repo, List<string> files)
        {
            return new ReadForAI(repo, $"diff {DIFF_OPTIONS} {ToPathspec(files)}");
        }

        public static ReadForAI Untracked(string repo, string file)
        {
            return new ReadForAI(repo, $"diff {DIFF_OPTIONS} --no-index -- /dev/null {file.Quoted()}");
        }

        public static ReadForAI Commit(string repo, string sha, List<string> files)
        {
            return new ReadForAI(repo, $"show --format= -m --first-parent {DIFF_OPTIONS} {sha} {ToPathspec(files)}");
        }

        /// <summary>
        ///     What `target` has since it left `from`.
        /// </summary>
        public static ReadForAI Range(string repo, string from, string target)
        {
            return new ReadForAI(repo, $"diff {DIFF_OPTIONS} {from}...{target} --");
        }

        public static ReadForAI FileAtCommit(string repo, string commit, string path, bool optional)
        {
            var objectName = $"{commit}:{path}";
            return new ReadForAI(repo, $"cat-file blob {objectName.Quoted()}") { _ignoreFailure = optional };
        }

        public static ReadForAI Subjects(string repo, string from, string target)
        {
            return new ReadForAI(repo, $"log --format=%s -n 100 {from}..{target} --");
        }

        /// <summary>
        ///     The messages of what `target` has since `from`, without the changes.
        /// </summary>
        public static ReadForAI Log(string repo, string from, string target)
        {
            return new ReadForAI(repo, $"log --no-show-signature --no-merges --format=%h%x20%s%n%b -n 300 {from}..{target} --");
        }

        /// <summary>
        ///     The closest tag before a revision. It fails, with an empty result, when there is none.
        /// </summary>
        public static ReadForAI PreviousTag(string repo, string revision)
        {
            return new ReadForAI(repo, $"describe --tags --abbrev=0 {revision}^") { _ignoreFailure = true };
        }

        public static ReadForAI Message(string repo, string sha)
        {
            return new ReadForAI(repo, $"show --no-show-signature --format=%B -s {sha}");
        }

        public static ReadForAI RecentMessages(string repo)
        {
            // It fails when there are no commits yet.
            return new ReadForAI(repo, "log --format=%B%x00 --no-merges -n 8") { _ignoreFailure = true };
        }

        public async Task<string> ReadAsync(CancellationToken cancellation, int maxChars = MaxChars)
        {
            cancellation.ThrowIfCancellationRequested();

            // Always cancelable, so that it runs in its own group and can be ended with its children.
            using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            CancellationToken = source.Token;

            using var proc = new Process() { StartInfo = CreateGitStartInfo(true) };
            proc.Start();

            try
            {
                var error = proc.StandardError.ReadToEndAsync(CancellationToken);
                var builder = new StringBuilder();
                var buffer = new char[16 * 1024];

                while (true)
                {
                    var count = await proc.StandardOutput.ReadAsync(buffer, CancellationToken).ConfigureAwait(false);
                    if (count == 0)
                        break;
                    if (builder.Length + count > maxChars)
                        throw new InvalidOperationException(App.Text("AIAgent.TooLarge"));
                    builder.Append(buffer, 0, count);
                }

                await Task.WhenAll(error, proc.WaitForExitAsync(CancellationToken)).ConfigureAwait(false);

                // `diff --no-index` returns 1 when the files are different.
                if (proc.ExitCode > 1 && !_ignoreFailure)
                    throw new InvalidOperationException((await error.ConfigureAwait(false)).Trim());

                return builder.ToString();
            }
            catch
            {
                await Native.OS.StopProcessAsync(proc).ConfigureAwait(false);
                throw;
            }
        }

        private static string ToPathspec(List<string> files)
        {
            var builder = new StringBuilder("--");
            foreach (var file in files ?? [])
                builder.Append(' ').Append(file.Quoted());
            return builder.ToString();
        }

        private bool _ignoreFailure = false;
    }
}
