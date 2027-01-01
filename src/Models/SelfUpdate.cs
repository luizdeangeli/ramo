using System;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SourceGit.Models
{
    /// <summary>
    ///     Identifies a package of this product. Released as `<id>-<VERSION>-<REVISION>` (e.g. `ramo-2026.26-4`).
    /// </summary>
    public readonly record struct PackageVersion(int Major, int Minor, int Revision) : IComparable<PackageVersion>
    {
        /// <summary>Builds not created by the packaging script have no revision and are newer than any package of the same version.</summary>
        public const int DevelopmentRevision = int.MaxValue;

        public static bool TryParse(string tag, string id, out PackageVersion version)
        {
            version = default;
            if (string.IsNullOrEmpty(tag))
                return false;

            var match = Regex.Match(tag, $@"^{Regex.Escape(id)}-(\d{{1,6}})\.(\d{{1,6}})-(\d{{1,6}})$");
            if (!match.Success)
                return false;

            version = new PackageVersion(
                int.Parse(match.Groups[1].Value),
                int.Parse(match.Groups[2].Value),
                int.Parse(match.Groups[3].Value));
            return true;
        }

        public static PackageVersion FromAssembly(Assembly assembly)
        {
            var ver = assembly.GetName().Version ?? new System.Version(0, 0);
            var revision = DevelopmentRevision;

            foreach (var attr in assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
            {
                if (attr.Key.Equals("PackageRevision", StringComparison.Ordinal) && int.TryParse(attr.Value, out var parsed) && parsed > 0)
                    revision = parsed;
            }

            return new PackageVersion(ver.Major, ver.Minor, revision);
        }

        public int CompareTo(PackageVersion other)
        {
            var major = Major.CompareTo(other.Major);
            if (major != 0)
                return major;

            var minor = Minor.CompareTo(other.Minor);
            return minor != 0 ? minor : Revision.CompareTo(other.Revision);
        }

        public override string ToString()
        {
            return Revision == DevelopmentRevision ? $"{Major}.{Minor:D2}" : $"{Major}.{Minor:D2}-{Revision}";
        }
    }

    public class Version
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("tag_name")]
        public string TagName { get; set; }

        [JsonPropertyName("prerelease")]
        public bool IsPrerelease { get; set; }

        [JsonPropertyName("published_at")]
        public DateTime PublishedAt { get; set; }

        [JsonPropertyName("body")]
        public string Body { get; set; }

        [JsonIgnore]
        public PackageVersion CurrentVersion { get; } = PackageVersion.FromAssembly(Assembly.GetExecutingAssembly());

        [JsonIgnore]
        public string CurrentVersionStr => CurrentVersion.ToString();

        [JsonIgnore]
        public string NewVersionStr => PackageVersion.TryParse(TagName, Brand.Id, out var ver) ? ver.ToString() : TagName;

        // Tags in other formats are not packages of this product, and a pre-release is still being checked.
        [JsonIgnore]
        public bool IsNewVersion => !IsPrerelease && PackageVersion.TryParse(TagName, Brand.Id, out var ver) && ver.CompareTo(CurrentVersion) > 0;

        [JsonIgnore]
        public string ReleaseDateStr => DateTimeFormat.Format(PublishedAt, true);
    }

    public class UpdateChecking;

    public class UpdateCheckFailed
    {
        public string Reason { get; }

        public UpdateCheckFailed(Exception error)
        {
            Reason = error.InnerException?.Message ?? error.Message;
        }
    }

    public class AlreadyUpToDate;

    public class SelfUpdateFailed
    {
        public string Reason
        {
            get;
            private set;
        }

        public SelfUpdateFailed(Exception e)
        {
            if (e.InnerException is { } inner)
                Reason = inner.Message;
            else
                Reason = e.Message;
        }
    }
}
