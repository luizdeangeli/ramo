using System.Text;

namespace SourceGit.Commands
{
    public class Rebase : Command
    {
        public Rebase(string repo, string basedOn, bool autoStash, bool noVerify, bool updateRefs = false)
        {
            WorkingDirectory = repo;
            Context = repo;

            var builder = new StringBuilder(512);
            builder.Append("-c core.commentChar=\"^\" -c core.commentString=\"±\" rebase ");
            if (autoStash)
                builder.Append("--autostash ");
            if (noVerify)
                builder.Append("--no-verify ");

            // The branches in the middle of the rebased commits follow them, or stay where they are when it's turned off in the config.
            builder.Append(updateRefs ? "--update-refs " : "--no-update-refs ");

            Args = builder.Append(basedOn).ToString();
        }
    }
}
