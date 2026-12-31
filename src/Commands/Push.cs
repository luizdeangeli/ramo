using System.Collections.Generic;
using System.Text;

namespace SourceGit.Commands
{
    public class Push : Command
    {
        public Push(string repo, Models.Remote remote, List<Models.PushTarget> targets, bool withTags, bool checkSubmodules, bool track, bool noVerify)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;

            var builder = new StringBuilder(1024);
            builder.Append("push --progress --verbose ");
            if (withTags)
                builder.Append("--tags ");
            if (checkSubmodules)
                builder.Append("--recurse-submodules=check ");
            if (track)
                builder.Append("-u ");
            foreach (var target in targets)
            {
                if (target.Force)
                    builder.Append(target.ToLease().Quoted()).Append(' ');
            }
            if (noVerify)
                builder.Append("--no-verify ");

            builder.Append(targets.Exists(x => x.SourceCommit != null) ? remote.Name.Quoted() : remote.Name);
            foreach (var target in targets)
                builder.Append(' ').Append(target.ToRefSpec().Quoted());

            Args = builder.ToString();
        }

        /// <param name="expectedHead">
        ///     Overwrites the remote branch, but only while it's still at this commit. Null to not overwrite it.
        /// </param>
        public Push(string repo, Models.Commit revision, Models.Remote remote, Models.Branch remoteBranch, string expectedHead)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;

            var builder = new StringBuilder(1024);
            builder.Append("push --progress --verbose ");
            if (!string.IsNullOrEmpty(expectedHead))
                builder.Append($"--force-with-lease=refs/heads/{remoteBranch.Name}:{expectedHead}".Quoted()).Append(' ');

            builder.Append(remote.Name).Append(' ').Append($"{revision.SHA}:refs/heads/{remoteBranch.Name}".Quoted());
            Args = builder.ToString();
        }

        /// <summary>
        ///     Deletes a remote branch, but only while it's still at `expectedHead`.
        /// </summary>
        public Push(string repo, Models.Remote remote, Models.Branch remoteBranch, string expectedHead)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;

            var name = $"refs/heads/{remoteBranch.Name}";
            Args = $"push --delete {$"--force-with-lease={name}:{expectedHead}".Quoted()} {remote.Name} {name.Quoted()}";
        }

        public Push(string repo, Models.Remote remote, string refname, bool isDelete)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;

            var builder = new StringBuilder(512);
            builder.Append("push ");
            if (isDelete)
                builder.Append("--delete ");
            builder.Append(remote.Name).Append(' ').Append(refname);

            Args = builder.ToString();
        }
    }
}
