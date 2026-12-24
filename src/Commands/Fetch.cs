namespace SourceGit.Commands
{
    public class Fetch : Command
    {
        public Fetch(string repo, Models.Remote remote, Models.FetchOptions options)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;
            Args = $"fetch --progress --verbose {options.ToArgs()} {remote.Name}";
        }

        public Fetch(string repo, Models.Remote remote)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;
            RaiseError = false;
            Args = $"fetch --progress --verbose {remote.Name}";
        }

        public Fetch(string repo, Models.Remote remote, Models.Branch remoteBranch, Models.Branch local)
        {
            WorkingDirectory = repo;
            Context = repo;
            SSHKey = remote.PrivateSSHKey;
            Args = $"fetch --progress --verbose {remote.Name} {remoteBranch.Name}:{local.Name}";
        }
    }
}
