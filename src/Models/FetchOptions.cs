using System.Collections.Generic;

namespace SourceGit.Models
{
    public class FetchOptions
    {
        public bool Prune { get; set; } = false;
        public bool AllTags { get; set; } = false;
        public bool NoTags { get; set; } = false;
        public bool Force { get; set; } = false;

        public string ToArgs()
        {
            var args = new List<string>();
            if (Prune)
                args.Add("--prune");
            if (NoTags)
                args.Add("--no-tags");
            else if (AllTags)
                args.Add("--tags");
            if (Force)
                args.Add("--force");

            return string.Join(' ', args);
        }
    }
}
