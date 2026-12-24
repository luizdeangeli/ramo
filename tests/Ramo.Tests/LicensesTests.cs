using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

using Xunit;

namespace Ramo.Tests
{
    public class LicensesTests
    {
        /// <summary>O arquivo de licenças acompanha o pacote e deve citar as versões realmente usadas.</summary>
        [Fact]
        public void VersoesIguaisAsDoProjeto()
        {
            var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", ".."));
            var licenses = File.ReadAllText(Path.Combine(root, "THIRD-PARTY-LICENSES.md"));
            var versions = XDocument.Load(Path.Combine(root, "src", "SourceGit.csproj"))
                .Descendants("PackageReference")
                .Select(x => (string)x.Attribute("Version")!)
                .Distinct();

            foreach (var version in versions)
                Assert.Contains($"**Version**: {version}\n", licenses.ReplaceLineEndings("\n"));
        }

        private static string ThisFile([CallerFilePath] string path = "") => path;
    }
}
