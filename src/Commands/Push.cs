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

            builder.Append(remote.Name);
            foreach (var target in targets)
                builder.Append(' ').Append(target.ToRefSpec().Quoted());

            Args = builder.ToString();
        }

        public Push(string repo, Models.Commit revision, Models.Remote remote, Models.Branch remoteBranch, bool force)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;

            var builder = new StringBuilder(1024);
            builder.Append("push --progress --verbose ");
            if (force)
                builder.Append("--force-with-lease ");

            builder.Append(remote.Name).Append(' ').Append(revision.SHA).Append(":refs/heads/").Append(remoteBranch.Name);
            Args = builder.ToString();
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
