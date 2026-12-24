using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace SourceGit.Native
{
    [SupportedOSPlatform("linux")]
    internal class Linux : OS.IBackend
    {
        [DllImport("libc", SetLastError = true)]
        private static extern int kill(int pid, int sig);

        [DllImport("libc")]
        private static extern IntPtr dlopen(string filename, int flags);

        public void SetupApp(AppBuilder builder)
        {
            PreloadHarfBuzz();

            // With an input method such as ibus, Avalonia still lets X11 compose the dead keys. Both handle the same key and the
            // letters with accents are lost. Without it, X11 alone composes them. The default (null) only enables it for the
            // languages that can't be typed without one. `AVALONIA_IM_MODULE` (ibus, fcitx) enables it for the others.
            var module = Environment.GetEnvironmentVariable("AVALONIA_IM_MODULE");
            builder.With(new X11PlatformOptions() { EnableIme = string.IsNullOrEmpty(module) ? null : true, WmClass = Brand.Id });
        }

        public void SetupWindow(Window window)
        {
            window.BorderThickness = new Thickness(0);

            if (OS.UseSystemWindowFrame)
            {
                window.ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.Default;
                window.ExtendClientAreaToDecorationsHint = false;
            }
            else
            {
                window.ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
                window.ExtendClientAreaToDecorationsHint = true;
                window.Classes.Add("custom_window_frame");
            }
        }

        public OS.Directories GetOrCreateDirectories()
        {
            var dirs = new OS.Directories();
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // AppImage supports portable mode
            var appImage = Environment.GetEnvironmentVariable("APPIMAGE");
            if (!string.IsNullOrEmpty(appImage) && File.Exists(appImage))
            {
                var portableDir = Path.Combine(Path.GetDirectoryName(appImage)!, $"{Brand.Id}-data");
                if (Directory.Exists(portableDir))
                {
                    dirs.ConfigDir = portableDir;
                    dirs.CacheDir = portableDir;
                    return dirs;
                }
            }

            // XDG Base Directory Specification: https://specifications.freedesktop.org/basedir/latest/
            dirs.ConfigDir = GetXdgDirectory("XDG_CONFIG_HOME", Path.Combine(home, ".config"), Brand.Name);
            dirs.CacheDir = GetXdgDirectory("XDG_CACHE_HOME", Path.Combine(home, ".cache"), Brand.Name);

            // Create the config and cache directories if they don't exist
            if (!Directory.Exists(dirs.ConfigDir))
                Directory.CreateDirectory(dirs.ConfigDir);
            if (!Directory.Exists(dirs.CacheDir))
                Directory.CreateDirectory(dirs.CacheDir);

            return dirs;
        }

        public string FindGitExecutable()
        {
            return FindExecutable("git");
        }

        public string FindTerminal(Models.ShellOrTerminal shell)
        {
            if (shell.Type.Equals("custom", StringComparison.Ordinal))
                return string.Empty;

            return FindExecutable(shell.Exec);
        }

        public List<Models.ExternalTool> FindExternalTools()
        {
            var localAppDataDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var finder = new Models.ExternalToolsFinder();
            finder.VSCode(() => FindExecutable("code"));
            finder.VSCodeInsiders(() => FindExecutable("code-insiders"));
            finder.VSCodium(() => FindExecutable("codium"));
            finder.Cursor(() => FindExecutable("cursor"));
            finder.FindJetBrainsFromToolbox(() => Path.Combine(localAppDataDir, "JetBrains/Toolbox"));
            finder.SublimeText(() => FindExecutable("subl"));
            finder.Zed(() =>
            {
                var exec = FindExecutable("zeditor");
                return string.IsNullOrEmpty(exec) ? FindExecutable("zed") : exec;
            });
            return finder.Tools;
        }

        public void OpenBrowser(string url)
        {
            var browser = Environment.GetEnvironmentVariable("BROWSER");
            if (string.IsNullOrEmpty(browser))
                browser = "xdg-open";
            Process.Start(browser, url.Quoted());
        }

        public void OpenInFileManager(string path)
        {
            if (Directory.Exists(path))
            {
                Process.Start("xdg-open", path.Quoted());
            }
            else
            {
                var dir = Path.GetDirectoryName(path);
                if (Directory.Exists(dir))
                    Process.Start("xdg-open", dir.Quoted());
            }
        }

        public void OpenTerminal(string workdir, string args)
        {
            var startInfo = new ProcessStartInfo();
            startInfo.WorkingDirectory = workdir;
            startInfo.FileName = OS.ShellOrTerminal;
            startInfo.Arguments = args;

            try
            {
                Process.Start(startInfo);
            }
            catch (Exception e)
            {
                Models.Notification.Send(workdir, $"Failed to start '{OS.ShellOrTerminal}'. Reason: {e.Message}", true);
            }
        }

        public void OpenWithDefaultEditor(string file)
        {
            var proc = Process.Start("xdg-open", file.Quoted());
            if (proc != null)
            {
                proc.WaitForExit();

                if (proc.ExitCode != 0)
                    Models.Notification.Send("", $"Failed to open: {file}", true);

                proc.Close();
            }
        }

        public bool SupportSetSid()
        {
            return true;
        }

        public string GetSetSidExecutable()
        {
            return "setsid";
        }

        public void TerminateProcess(Process proc)
        {
            if (kill(-proc.Id, 15) != 0)
            {
                // If the process already exited, we can just ignore the error.
                if (Marshal.GetLastPInvokeError() == 3 /* ESRCH */)
                    return;

                // Actually, this will not be called since the process is
                // spawned by us (EPERM will not happen), and SIGTERM (15)
                // is a valid signal (EINVAL will not happen).
                // See https://www.man7.org/linux/man-pages/man2/kill.2.html
                try
                {
                    proc.Kill(true);
                }
                catch
                {
                    // Ignore any errors when trying to kill the process
                }
            }
        }

        public string FindSecretTool()
        {
            var toolPath = FindExecutable("secret-tool");
            return File.Exists(toolPath) ? toolPath : null;
        }

        /// <summary>
        ///     FreeType 2.14+ may load the system HarfBuzz into the global symbol scope (when fontconfig scans new fonts).
        ///     The bundled libHarfBuzzSharp.so would then mix both versions and abort with `free(): invalid pointer`.
        ///     Loading it here with RTLD_DEEPBIND makes it use its own symbols. The later load by .NET gets this same instance.
        /// </summary>
        private static void PreloadHarfBuzz()
        {
            const int RTLD_NOW = 0x2;
            const int RTLD_DEEPBIND = 0x8;
            const string LIB = "libHarfBuzzSharp.so";

            var file = Path.Combine(AppContext.BaseDirectory, LIB);
            if (!File.Exists(file))
                file = Path.Combine(AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", LIB);

            try
            {
                if (File.Exists(file))
                    _ = dlopen(file, RTLD_NOW | RTLD_DEEPBIND);
            }
            catch
            {
                // Ignore. HarfBuzz will be loaded on demand.
            }
        }

        private string FindExecutable(string filename)
        {
            var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            var paths = pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            foreach (var path in paths)
            {
                var test = Path.Combine(path, filename);
                if (File.Exists(test))
                    return test;
            }

            var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", filename);
            return File.Exists(local) ? local : string.Empty;
        }

        private string GetXdgDirectory(string envVar, string fallback, string subDirName)
        {
            var dir = Environment.GetEnvironmentVariable(envVar);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                return Path.Combine(dir, subDirName);

            return Path.Combine(fallback, subDirName);
        }
    }

    [SupportedOSPlatform("linux")]
    public class SecretTool : OS.IKeychain
    {
        public SecretTool(string toolPath)
        {
            _toolPath = toolPath;
        }

        public void Store(string host, string username, string password)
        {
            var label = $"{Brand.Id}:{host}:{username}";

            var psi = new ProcessStartInfo
            {
                FileName = _toolPath,
                Arguments = $"store --label={label.Quoted()} service {Brand.Id.Quoted()} host {host.Quoted()} account {username.Quoted()}",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (var proc = Process.Start(psi))
            {
                if (proc == null)
                    throw new Exception($"Failed to start credential helper: {_toolPath}");

                proc.StandardInput.WriteLine(password);
                proc.StandardInput.Close();

                var err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (proc.ExitCode != 0)
                    throw new Exception($"Credential helper exited with code {proc.ExitCode}: {err}");
            }
        }

        public string Read(string host, string username)
        {
            var psi = new ProcessStartInfo
            {
                FileName = _toolPath,
                Arguments = $"lookup service {Brand.Id.Quoted()} host {host.Quoted()} account {username.Quoted()}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (var proc = Process.Start(psi))
            {
                if (proc == null)
                    throw new Exception($"Failed to start credential helper: {_toolPath}");

                var output = proc.StandardOutput.ReadToEnd();
                var err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                // `secret-tool lookup` exits with 1 and no message when there is no such secret.
                if (proc.ExitCode == 1 && string.IsNullOrWhiteSpace(err))
                    return string.Empty;

                if (proc.ExitCode != 0)
                    throw new Exception($"Credential helper exited with code {proc.ExitCode}: {err}");

                return output.TrimEnd('\r', '\n');
            }
        }

        public void Erase(string host, string username)
        {
            var psi = new ProcessStartInfo
            {
                FileName = _toolPath,
                Arguments = $"clear service {Brand.Id.Quoted()} host {host.Quoted()} account {username.Quoted()}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (var proc = Process.Start(psi))
            {
                if (proc == null)
                    throw new Exception($"Failed to start credential helper: {_toolPath}");

                var err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (proc.ExitCode != 0)
                    throw new Exception($"Credential helper exited with code {proc.ExitCode}: {err}");
            }
        }

        private string _toolPath;
    }
}
