using System;
using System.IO;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    public sealed class ApplyWorkProfile : Command
    {
        public ApplyWorkProfile(string repo, string name, string email, string remote, string keyPath)
        {
            WorkingDirectory = repo;
            LocalOnly = true;
            AllowPrompt = false;
            _name = name;
            _email = email;
            _remote = remote;
            _keyPath = keyPath;
        }

        public async Task<string> PreviewAsync()
        {
            if (!ValidIdentity(_name) || !ValidIdentity(_email) ||
                (UsesSSH && (!Models.RefName.IsValidBranchName(_remote) ||
                    !Path.IsPathFullyQualified(_keyPath) || !File.Exists(_keyPath))))
                return null;

            if (!Path.Exists(Path.Combine(WorkingDirectory, ".git")) &&
                await ReadAsync("rev-parse --is-bare-repository") != "true")
                return null;

            var directory = await ReadAsync("rev-parse --path-format=absolute --git-common-dir");
            if (directory == null || !Path.IsPathFullyQualified(directory))
                return null;

            var configFile = Path.Combine(directory, "config");
            if (!File.Exists(configFile) || File.GetAttributes(configFile).HasFlag(FileAttributes.ReparsePoint))
                return null;

            if (UsesSSH)
            {
                var remotes = await ReadAsync("remote");
                if (remotes == null || !Array.Exists(remotes.Split('\n'), x => x.TrimEnd('\r') == _remote))
                    return null;
            }

            var original = await File.ReadAllBytesAsync(configFile);
            var name = await ReadAsync("config --get user.name") ?? "—";
            var email = await ReadAsync("config --get user.email") ?? "—";
            var author = await ReadAsync("var GIT_AUTHOR_IDENT") ?? "—";
            var committer = await ReadAsync("var GIT_COMMITTER_IDENT") ?? "—";
            var message = App.Text("WorkProfile.Change", name, _name, email, _email, Identity(author), Identity(committer));
            if (UsesSSH)
            {
                var current = await ReadAsync($"config --get {KeySetting.Quoted()}") ?? "—";
                message += "\n\n" + App.Text("WorkProfile.KeyChange", _remote, current, _keyPath);
            }

            _configFile = configFile;
            _original = original;
            return message;
        }

        public async Task<bool> ApplyAsync()
        {
            if (_original == null)
                return false;

            var lockPath = _configFile + ".lock";
            var temporary = _configFile + ".ramo-" + Guid.NewGuid().ToString("N");
            var locked = false;
            try
            {
                using var configLock = File.Open(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                locked = true;

                var current = await File.ReadAllBytesAsync(_configFile);
                if (File.GetAttributes(_configFile).HasFlag(FileAttributes.ReparsePoint) ||
                    !_original.AsSpan().SequenceEqual(current))
                    return false;

                File.Copy(_configFile, temporary);
                async Task<bool> ReplaceAsync(string key, string value)
                {
                    Args = $"config --file {temporary.Quoted()} --replace-all {key.Quoted()} {value.Quoted()}";
                    return (await ReadToEndAsync()).IsSuccess;
                }

                if (!await ReplaceAsync("user.name", _name) || !await ReplaceAsync("user.email", _email) ||
                    (UsesSSH && !await ReplaceAsync(KeySetting, _keyPath)))
                    return false;

                File.Move(temporary, _configFile, true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
            finally
            {
                if (locked)
                {
                    File.Delete(temporary);
                    File.Delete(lockPath);
                }
            }
        }

        private static string Identity(string value)
        {
            var end = value.LastIndexOf('>');
            return end < 0 ? value : value[..(end + 1)];
        }

        private static bool ValidIdentity(string value) =>
            !string.IsNullOrWhiteSpace(value) && value.IndexOfAny(['\0', '\r', '\n', '<', '>']) < 0;

        private async Task<string> ReadAsync(string args)
        {
            Args = args;
            var result = await ReadToEndAsync();
            return result.IsSuccess ? result.StdOut.TrimEnd('\r', '\n') : null;
        }

        private bool UsesSSH => !string.IsNullOrWhiteSpace(_keyPath);
        private string KeySetting => $"remote.{_remote}.sshkey";
        private readonly string _name;
        private readonly string _email;
        private readonly string _remote;
        private readonly string _keyPath;
        private string _configFile;
        private byte[] _original;
    }
}
