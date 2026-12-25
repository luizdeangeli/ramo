using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    /// <summary>
    ///     List of paths for the commands that use `--pathspec-from-file` with `--pathspec-file-nul`. The entries end with NUL, because
    ///     the name of a file can have line breaks and quotes. Those commands also need `--literal-pathspecs`: without it, git reads
    ///     `[`, `*`, `?` and a leading `:` as patterns, and changes files that were not selected.
    /// </summary>
    public static class PathspecFile
    {
        public static async Task<bool> UseAsync(IEnumerable<string> paths, Func<string, Task<bool>> run)
        {
            var content = new StringBuilder();
            foreach (var path in paths)
                content.Append(path).Append('\0');

            // With an empty list, git would act on all the files.
            if (content.Length == 0)
                return true;

            var file = Path.GetTempFileName();
            try
            {
                await File.WriteAllTextAsync(file, content.ToString(), new UTF8Encoding(false)).ConfigureAwait(false);
                return await run(file).ConfigureAwait(false);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
