namespace SourceGit.Commands
{
    /// <summary>
    ///     Deletes a reference only when it's still at the expected commit.
    /// </summary>
    public class DeleteRef : Command
    {
        public DeleteRef(string repo, string reference, string expected)
        {
            WorkingDirectory = repo;
            Context = repo;
            Args = $"update-ref -d {reference.Quoted()} {expected}";
        }
    }
}
