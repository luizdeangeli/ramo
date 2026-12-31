using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Commands
{
    // One instance per dialog. Only object IDs obtained from Git are used in revision expressions.
    public sealed class SyncPreview : Command
    {
        public string Local { get; }
        public string Destination { get; }
        public string LocalTip { get; private set; }
        public string RemoteTip { get; private set; }
        public string Endpoint { get; private set; }
        public DateTime CheckedAt { get; private set; }
        public int Ahead { get; private set; }
        public int Behind { get; private set; }
        public long Added { get; private set; }
        public long Removed { get; private set; }
        public int Binary { get; private set; }
        public int FileCount { get; private set; }
        public List<string> Files { get; } = [];
        public string LocalCommits { get; private set; }
        public string RemoteCommits { get; private set; }
        public bool? Conflicts { get; private set; }
        public bool IsPush => _options == null;
        public bool CanFastForward => Ahead == 0 && Behind > 0;
        public bool MultipleDestinations { get; private set; }

        public SyncPreview(string repo, Models.Remote remote, string local, string destination, Models.MergeOptions options, CancellationToken token = default)
        {
            Context = WorkingDirectory = repo;
            SSHKey = remote.PrivateSSHKey;
            _remote = remote;
            Local = local;
            Destination = destination;
            _options = options;
            CancellationToken = token;
        }

        public async Task<bool> LoadAsync()
        {
            try
            {
                if (!Models.RefName.IsValidBranchName(Local) || !Models.RefName.IsValidBranchName(Destination) ||
                    string.IsNullOrEmpty(_remote.Name) || _remote.Name.StartsWith('-') || Models.Remote.HasPassword(_remote.Name))
                    return false;

                LocalTip = await LocalTipAsync();
                if (LocalTip == null)
                    return false;

                Endpoint = await EndpointAsync();
                if (Endpoint == null)
                    return false;

                var branch = $"refs/heads/{Destination}";
                if (IsPush)
                {
                    var address = Endpoint == _remote.URL ? _remote.Name : Endpoint;
                    if (Models.Remote.HasPassword(address))
                        return false;

                    var heads = await ReadAsync($"ls-remote --heads -- {address.Quoted()} {branch.Quoted()}");
                    if (heads == null)
                        return false;

                    foreach (var line in heads.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var pair = line.TrimEnd('\r').Split('\t');
                        if (pair.Length != 2 || pair[1] != branch || !Models.OperationJournal.IsCommitId(pair[0]))
                            return false;
                        RemoteTip = pair[0];
                    }

                    // A separate push URL can have objects missing from the fetch remote.
                    if (RemoteTip != null && await ReadAsync($"cat-file -e {RemoteTip}^{{commit}}") == null &&
                        await ReadAsync($"fetch --no-write-fetch-head --no-tags --no-recurse-submodules --refmap= -- {address.Quoted()} {branch.Quoted()}") == null)
                        return false;
                }
                else
                {
                    // Update just the selected tracking ref, without writing FETCH_HEAD or merging.
                    var tracking = $"refs/remotes/{_remote.Name}/{Destination}";
                    if (await ReadAsync($"fetch --no-write-fetch-head --no-tags --no-recurse-submodules --refmap= -- {_remote.Name.Quoted()} {$"+{branch}:{tracking}".Quoted()}") == null)
                        return false;

                    RemoteTip = await ResolveAsync(tracking);
                    if (RemoteTip == null)
                        return false;
                }

                CheckedAt = DateTime.Now;
                var range = RemoteTip == null ? LocalTip : $"{LocalTip}...{RemoteTip}";
                var counts = await ReadAsync($"rev-list --left-right --count {range} --");
                if (counts == null)
                    return false;

                var parts = counts.Trim().Split('\t');
                if (parts.Length != 2 || !int.TryParse(parts[0], out var left) || !int.TryParse(parts[1], out var right))
                    return false;

                Ahead = RemoteTip == null ? left + right : left;
                Behind = RemoteTip == null ? 0 : right;
                LocalCommits = await CommitsAsync(LocalTip, RemoteTip, Ahead);
                RemoteCommits = await CommitsAsync(RemoteTip, LocalTip, Behind);
                if (LocalCommits == null || RemoteCommits == null)
                    return false;

                var from = IsPush ? RemoteTip : LocalTip;
                var to = IsPush ? LocalTip : RemoteTip;
                if (from == null)
                {
                    var empty = await ReadAsync("hash-object -t tree " + (OperatingSystem.IsWindows() ? "NUL" : "/dev/null"));
                    from = empty?.Trim();
                    if (!Models.OperationJournal.IsCommitId(from))
                        return false;
                }

                var diff = await ReadAsync($"diff --no-ext-diff --no-textconv --no-renames --numstat -z {from} {to} --");
                if (diff == null || !ParseDiff(diff))
                    return false;

                if (!IsPush && !_options.Rebase && Ahead > 0 && Behind > 0)
                {
                    Args = $"merge-tree --write-tree --name-only -z {LocalTip} {RemoteTip}";
                    var simulation = await ReadToEndAsync();
                    var fields = simulation.StdOut.Split('\0');
                    if (Models.OperationJournal.IsCommitId(fields[0]))
                    {
                        if (simulation.IsSuccess)
                            Conflicts = false;
                        else if (fields.Length > 1 && fields[1].Length > 0)
                            Conflicts = true;
                    }
                }
                return !CancellationToken.IsCancellationRequested;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public async Task<bool> IsCurrentAsync()
        {
            try
            {
                return LocalTip != null && Endpoint != null && Endpoint == await EndpointAsync() && LocalTip == await LocalTipAsync();
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public Models.PushTarget Target(bool force) => new(Local, Destination)
        {
            SourceCommit = LocalTip,
            ExpectedHead = RemoteTip,
            Force = force,
        };

        public Command Integration()
        {
            if (IsPush || RemoteTip == null)
                throw new InvalidOperationException();

            if (_options.Rebase)
                return new Rebase(WorkingDirectory, RemoteTip, false, false);
            return new Merge(WorkingDirectory, RemoteTip, _options.ToMergeArgs(), _options.EditMessage);
        }

        private async Task<string> EndpointAsync()
        {
            var flag = IsPush ? "--push --all " : string.Empty;
            var result = await ReadAsync($"remote get-url {flag}-- {_remote.Name.Quoted()}");
            if (result == null && string.IsNullOrEmpty(_remote.URL))
                return _remote.Name;

            var endpoint = result?.TrimEnd('\r', '\n');
            MultipleDestinations = endpoint?.Contains('\n') == true;
            return string.IsNullOrEmpty(endpoint) || MultipleDestinations ? null : endpoint;
        }

        private async Task<string> LocalTipAsync()
        {
            var reference = $"refs/heads/{Local}";
            if (!IsPush && (await ReadAsync("symbolic-ref --quiet HEAD"))?.TrimEnd() != reference)
                return null;
            return await ResolveAsync(reference);
        }

        private async Task<string> ResolveAsync(string reference)
        {
            var hash = (await ReadAsync($"rev-parse --verify --end-of-options {reference.Quoted()}"))?.Trim();
            return Models.OperationJournal.IsCommitId(hash) ? hash : null;
        }

        private async Task<string> CommitsAsync(string tip, string other, int count)
        {
            if (count == 0)
                return string.Empty;
            var range = other == null ? tip : $"{other}..{tip}";
            return await ReadAsync($"log --no-show-signature --no-color --format=%h%x20%s -n 20 {range} --");
        }

        private async Task<string> ReadAsync(string args)
        {
            Args = args;
            var result = await ReadToEndAsync();
            return result.IsSuccess ? result.StdOut : null;
        }

        private bool ParseDiff(string diff)
        {
            foreach (var line in diff.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('\t', 3);
                if (parts.Length != 3)
                    return false;
                if (parts[0] == "-" && parts[1] == "-")
                    Binary++;
                else if (long.TryParse(parts[0], out var added) && long.TryParse(parts[1], out var removed))
                {
                    Added += added;
                    Removed += removed;
                }
                else
                    return false;

                FileCount++;
                if (Files.Count < 40)
                    Files.Add($"{parts[0]} / {parts[1]}   {parts[2].Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t")}");
            }
            return true;
        }

        private readonly Models.Remote _remote;
        private readonly Models.MergeOptions _options;
    }
}
