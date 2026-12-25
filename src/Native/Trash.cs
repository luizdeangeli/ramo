using System;
using System.IO;
using System.Text;

namespace SourceGit.Native
{
    /// <summary>
    ///     Trash of the desktop, as in the FreeDesktop.org specification. Files can be restored with the file manager.
    /// </summary>
    public static class Trash
    {
        /// <summary>
        ///     Moves a file or a symbolic link (never its target) to the trash. Throws when it is not possible, and the file stays in place.
        /// </summary>
        public static void MoveFile(string path)
        {
            var info = new FileInfo(Path.GetFullPath(path));

            if (!OperatingSystem.IsLinux())
            {
                info.Delete();
                return;
            }

            var root = Path.Combine(GetDataDir(), "Trash");
            var files = Path.Combine(root, "files");
            var infos = Path.Combine(root, "info");
            CreatePrivateDir(root);
            CreatePrivateDir(files);
            CreatePrivateDir(infos);

            var (name, infoFile) = Reserve(files, infos, info);
            var target = Path.Combine(files, name);
            try
            {
                if (info.LinkTarget is { } link)
                {
                    // Moving a link to another file system would copy the content of its target.
                    File.CreateSymbolicLink(target, link);
                    info.Delete();
                }
                else
                {
                    // Copies the file when the trash is in another file system.
                    File.Move(info.FullName, target);
                }
            }
            catch
            {
                // Keeps whatever is left in the trash if the original is gone.
                if (info.LinkTarget != null || File.Exists(info.FullName))
                {
                    File.Delete(target);
                    File.Delete(infoFile);
                }

                throw;
            }
        }

        private static (string, string) Reserve(string files, string infos, FileInfo source)
        {
            var baseName = Path.GetFileNameWithoutExtension(source.Name);
            var ext = source.Extension;
            var content = $"[Trash Info]\nPath={Uri.EscapeDataString(source.FullName).Replace("%2F", "/", StringComparison.Ordinal)}\nDeletionDate={DateTime.Now:yyyy-MM-ddTHH:mm:ss}\n";

            for (var i = 1; ; i++)
            {
                var name = i == 1 ? source.Name : $"{baseName}.{i}{ext}";
                var infoFile = Path.Combine(infos, $"{name}.trashinfo");
                var target = new FileInfo(Path.Combine(files, name));
                if (File.Exists(infoFile) || target.Exists || target.LinkTarget != null || Directory.Exists(target.FullName))
                    continue;

                try
                {
                    // `CreateNew` reserves the name, even if another program is using the trash now.
                    using var stream = new FileStream(infoFile, FileMode.CreateNew, FileAccess.Write);
                    stream.Write(Encoding.UTF8.GetBytes(content));
                    return (name, infoFile);
                }
                catch (IOException) when (File.Exists(infoFile))
                {
                    // Another program took this name.
                }
            }
        }

        private static string GetDataDir()
        {
            var dir = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (!string.IsNullOrEmpty(dir) && Path.IsPathRooted(dir))
                return dir;

            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        private static void CreatePrivateDir(string dir)
        {
            if (!OperatingSystem.IsWindows())
                Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
