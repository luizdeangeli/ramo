namespace SourceGit.Models
{
    public class RepositoryStatus
    {
        public string CurrentBranch { get; set; } = string.Empty;
        public string Operation { get; set; }
        public string Upstream { get; set; }
        public bool HasTrackingCounts { get; set; }
        public bool IsDetached { get; set; }
        public bool IsBare { get; set; }
        public int Conflicts { get; set; }
        public int Ahead { get; set; } = 0;
        public int Behind { get; set; } = 0;
        public int LocalChanges { get; set; } = 0;
        public bool HasLocalChanges => LocalChanges > 0;
        public bool IsAhead => Ahead > 0;
        public bool IsBehind => Behind > 0;

        public bool IsTrackingStatusVisible
        {
            get
            {
                return Ahead > 0 || Behind > 0;
            }
        }

        public string TrackingDescription
        {
            get
            {
                if (Ahead > 0)
                    return Behind > 0 ? $"{Ahead}↑ {Behind}↓" : $"{Ahead}↑";

                return Behind > 0 ? $"{Behind}↓" : string.Empty;
            }
        }
    }
}
