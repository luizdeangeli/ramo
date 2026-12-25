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
        /// </summary>
        public static bool Preserve(string file)
        {
            try
            {
                var name = $"{file}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
                var copy = name;
                for (var i = 2; File.Exists(copy); i++)
                    copy = $"{name}-{i}";

                File.Copy(file, copy);
                Notify(App.Text("SettingsFile.Preserved", file, copy));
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
        public static void Write(string file, string content)
        {
            var tmp = $"{file}.tmp";
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write))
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
