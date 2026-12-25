using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public static class SaveChangesAsPatch
    {
        public static async Task<bool> ProcessLocalChangesAsync(string repo, List<Models.Change> changes, bool isUnstaged, string saveTo)
        {
            // Git compares a file with conflicts in a format that can't be applied.
            var conflicted = changes.Find(x => x.IsConflicted);
            if (conflicted != null)
            {
                Fail(repo, conflicted.Path, App.Text("SaveAsPatch.Conflicted"));
                return false;
            }

            return await ProcessAsync(repo, changes.ConvertAll(x => new Models.DiffOption(x, isUnstaged)), saveTo).ConfigureAwait(false);
        }

        public static Task<bool> ProcessRevisionCompareChangesAsync(string repo, List<Models.Change> changes, string baseRevision, string targetRevision, string saveTo)
        {
            return ProcessAsync(repo, changes.ConvertAll(x => new Models.DiffOption(baseRevision, targetRevision, x)), saveTo);
        }

        public static Task<bool> ProcessStashChangesAsync(string repo, List<Models.DiffOption> opts, string saveTo)
        {
            return ProcessAsync(repo, opts, saveTo);
        }

        /// <summary>
        ///     The destination is only written when every change is in the patch.
        /// </summary>
        private static async Task<bool> ProcessAsync(string repo, List<Models.DiffOption> opts, string saveTo)
        {
            var temp = string.Empty;
            try
            {
                temp = Path.GetTempFileName();
                await using (var writer = File.Create(temp))
                {
                    foreach (var opt in opts)
                    {
                        var error = await ProcessSingleChangeAsync(repo, opt, writer).ConfigureAwait(false);
                        if (error != null)
                        {
                            Fail(repo, opt.Path, error);
                            return false;
                        }
                    }
                }

                File.Copy(temp, saveTo, true);
                return true;
            }
            catch (Exception e)
            {
                Fail(repo, saveTo, e.Message);
                return false;
            }
            finally
            {
                if (temp.Length > 0)
                    File.Delete(temp);
            }
        }

        /// <returns>Null when the change was written, or the reason</returns>
        private static async Task<string> ProcessSingleChangeAsync(string repo, Models.DiffOption opt, FileStream writer)
        {
            // The patch has to be applicable, whatever the configuration of the user is.
            var starter = new ProcessStartInfo();
            starter.WorkingDirectory = repo;
            starter.FileName = Native.OS.GitExecutable;
            starter.Arguments = $"--literal-pathspecs diff --no-color --no-ext-diff --no-textconv --binary --submodule=short --src-prefix=a/ --dst-prefix=b/ --unified=4 {opt}";
            starter.UseShellExecute = false;
            starter.CreateNoWindow = true;
            starter.WindowStyle = ProcessWindowStyle.Hidden;
            starter.RedirectStandardOutput = true;
            starter.RedirectStandardError = true;

            var start = writer.Position;
            using var proc = Process.Start(starter)!;
            var stderr = proc.StandardError.ReadToEndAsync();
            await proc.StandardOutput.BaseStream.CopyToAsync(writer).ConfigureAwait(false);
            await proc.WaitForExitAsync().ConfigureAwait(false);

            // To compare a file that is not in git, `--no-index` is used, and it answers 1 when there are differences. It also
            // answers 1 when the file could not be read, but then there is no output.
            if (proc.ExitCode == 0 || (proc.ExitCode == 1 && opt.IsNoIndex && writer.Position > start))
                return null;

            var error = (await stderr.ConfigureAwait(false)).Trim();
            return error.Length > 0 ? error : $"git diff: {proc.ExitCode}";
        }

        private static void Fail(string repo, string path, string reason)
        {
            Models.Notification.Send(repo, App.Text("SaveAsPatch.Failed", path, reason), true);
        }
    }
}
