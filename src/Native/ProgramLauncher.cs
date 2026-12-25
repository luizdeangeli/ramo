using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace SourceGit.Native
{
    /// <summary>
    ///     Opens a file, a folder or a page with a program of the system, without blocking the window. Some of them, such as
    ///     `xdg-open`, may only return after the opened program is closed.
    /// </summary>
    public static class ProgramLauncher
    {
        /// <param name="checkExitCode">False for programs that may return an error long after opening the target, such as browsers</param>
        public static async Task<bool> OpenAsync(string program, string target, bool checkExitCode = true)
        {
            try
            {
                var start = new ProcessStartInfo(program, [target]) { UseShellExecute = false, CreateNoWindow = true };
                using var proc = Process.Start(start)!;
                await proc.WaitForExitAsync().ConfigureAwait(false);

                if (!checkExitCode || proc.ExitCode == 0)
                    return true;

                NotifyFailure(program, target, $"({proc.ExitCode})");
            }
            catch (Exception e)
            {
                NotifyFailure(program, target, e.Message);
            }

            return false;
        }

        public static void NotifyFailure(string program, string target, string reason)
        {
            Models.Notification.Send(null, App.Text("OpenExternally.Failed", Models.Remote.HideSecrets(target), program, reason), true);
        }
    }
}
