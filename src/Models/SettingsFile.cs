using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SourceGit.Models
{
    /// <summary>
    ///     Files with the settings of the user. One that can't be read is never lost by saving the default values over it.
    /// </summary>
    public static class SettingsFile
    {
        /// <summary>
        ///     Copies a file that could not be read. When it returns false, the original is the only copy and must not be changed.
        ///     The file is read again each time the app starts, so an equal copy is not repeated.
        /// </summary>
        public static bool Preserve(string file, bool hasSecrets = false)
        {
            var preserved = hasSecrets ? "SettingsFile.PreservedKeys" : "SettingsFile.Preserved";

            try
            {
                var content = File.ReadAllBytes(file);
                foreach (var old in Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(file))!, $"{Path.GetFileName(file)}.unreadable-*"))
                {
                    if (content.AsSpan().SequenceEqual(File.ReadAllBytes(old)))
                    {
                        Notify(App.Text(preserved, file, old));
                        return true;
                    }
                }

                var name = $"{file}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
                var copy = name;
                for (var i = 2; File.Exists(copy); i++)
                    copy = $"{name}-{i}";

                using (var stream = new FileStream(copy, NewFile(true)))
                {
                    stream.Write(content);
                    stream.Flush(true);
                }

                Notify(App.Text(preserved, file, copy));
                return true;
            }
            catch (Exception e)
            {
                Notify(App.Text("SettingsFile.NotPreserved", file, e.Message));
                return false;
            }
        }

        /// <summary>
        ///     Writes to another file first, and only replaces the original after the content is in the disk.
        /// </summary>
        public static void Write(string file, string content, bool isPrivate = false)
        {
            // The permissions are only set on a new file.
            var tmp = $"{file}.tmp";
            File.Delete(tmp);

            using (var stream = new FileStream(tmp, NewFile(isPrivate)))
            {
                stream.Write(new UTF8Encoding(false).GetBytes(content));
                stream.Flush(true);
            }

            File.Move(tmp, file, true);
        }

        /// <summary>
        ///     The settings are read before there is a window to show the notices.
        /// </summary>
        public static void StartNotifying()
        {
            lock (_pending)
            {
                _canNotify = true;
                foreach (var message in _pending)
                    Notification.Send(null, message, true);
                _pending.Clear();
            }
        }

        private static FileStreamOptions NewFile(bool isPrivate)
        {
            var options = new FileStreamOptions() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (isPrivate && !OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            return options;
        }

        private static void Notify(string message)
        {
            lock (_pending)
            {
                if (_canNotify)
                    Notification.Send(null, message, true);
                else
                    _pending.Add(message);
            }
        }

        private static readonly List<string> _pending = [];
        private static bool _canNotify = false;
    }
}
