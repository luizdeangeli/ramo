using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     Reads what is sent to an AI agent.
    /// </summary>
    public class ReadForAI : Command
    {
        private const string DIFF_OPTIONS = "--no-color --no-ext-diff --src-prefix=a/ --dst-prefix=b/";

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

        public static ReadForAI Subjects(string repo, string from, string target)
        {
            return new ReadForAI(repo, $"log --format=%s -n 100 {from}..{target} --");
        }

        public static ReadForAI RecentMessages(string repo)
        {
            return new ReadForAI(repo, "log --format=%B%x00 --no-merges -n 8");
        }

        public async Task<string> ReadAsync(CancellationToken cancellation)
        {
            // `diff --no-index` returns 1 when the files are different, so the exit code is not checked.
            CancellationToken = cancellation;
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            return rs.StdOut ?? string.Empty;
        }

        private static string ToPathspec(List<string> files)
        {
            var builder = new StringBuilder("--");
            foreach (var file in files ?? [])
                builder.Append(' ').Append(file.Quoted());
            return builder.ToString();
        }
    }
}
