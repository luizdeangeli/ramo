using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public class Reset : Popup
    {
        public Models.Branch Current
        {
            get;
        }

        public Models.Commit To
        {
            get;
        }

        public Models.ResetMode SelectedMode
        {
            get;
            set;
        }

        public Reset(Repository repo, Models.Branch current, Models.Commit to)
        {
            _repo = repo;
            Current = current;
            To = to;
            SelectedMode = Models.ResetMode.Supported[1];
        }

        public override async Task<bool> Sure()
        {
            var mode = SelectedMode.Arg;
            if (mode == "--hard" && !await App.AskConfirmAsync(App.Text("Journal.Hard")))
                return false;

            using var lockWatcher = _repo.LockWatcher();
            ProgressDescription = $"Reset current branch to {To.SHA} ...";

            var log = _repo.CreateLog($"Reset HEAD to '{To.SHA}'");
            Use(log);

            var operation = new Commands.Reset(_repo.FullPath, To.SHA, mode).Use(log);
            var succ = await _repo.Journal.RunAsync(Models.OperationKind.Reset, operation, operation.ExecAsync);

            await _repo.AutoUpdateSubmodulesAsync(log);

            log.Complete();
            return succ;
        }

        private readonly Repository _repo = null;
    }
}
