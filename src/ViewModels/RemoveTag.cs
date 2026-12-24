using System.Collections.Generic;

namespace SourceGit.ViewModels
{
    /// <summary>
    ///     "Remove Tag" tab of the tag dialog.
    /// </summary>
    public class RemoveTag : DeleteTag
    {
        public override string SureLabel => App.Text("TagDialog.Remove.Sure");

        public List<Models.Tag> Tags
        {
            get;
        }

        public RemoveTag(Repository repo)
            : base(repo, repo.Tags.Count > 0 ? repo.Tags[0] : null)
        {
            Tags = repo.Tags;
        }

        public override bool Check()
        {
            return Target != null && base.Check();
        }
    }
}
