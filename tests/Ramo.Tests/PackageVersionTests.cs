using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class PackageVersionTests
    {
        [Theory]
        [InlineData("ramo-2026.26-4", 2026, 26, 4)]
        [InlineData("ramo-2027.1-12", 2027, 1, 12)]
        public void LeATagDaVersao(string tag, int major, int minor, int revision)
        {
            Assert.True(PackageVersion.TryParse(tag, "ramo", out var version));
            Assert.Equal(new PackageVersion(major, minor, revision), version);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("v2026.26")]
        [InlineData("ramo-2026.26")]
        [InlineData("ramo-2026.26-4-beta")]
        [InlineData("outro-2026.26-4")]
        [InlineData("ramo-99999999999.1-1")]
        public void IgnoraOutrasTags(string tag)
        {
            Assert.False(PackageVersion.TryParse(tag, "ramo", out _));
        }

        [Theory]
        [InlineData("ramo-2026.26-4", "ramo-2026.26-3")]
        [InlineData("ramo-2026.26-10", "ramo-2026.26-9")]
        [InlineData("ramo-2026.27-1", "ramo-2026.26-4")]
        [InlineData("ramo-2027.1-1", "ramo-2026.26-4")]
        public void ComparaNumericamente(string newer, string older)
        {
            Assert.True(PackageVersion.TryParse(newer, "ramo", out var a));
            Assert.True(PackageVersion.TryParse(older, "ramo", out var b));
            Assert.True(a.CompareTo(b) > 0);
            Assert.True(b.CompareTo(a) < 0);
            Assert.Equal(0, a.CompareTo(a));
        }

        [Fact]
        public void CompilacaoDeDesenvolvimentoSoAvisaVersaoSeguinte()
        {
            var dev = new PackageVersion(2026, 26, PackageVersion.DevelopmentRevision);
            Assert.True(dev.CompareTo(new PackageVersion(2026, 26, 999)) > 0);
            Assert.True(dev.CompareTo(new PackageVersion(2026, 27, 1)) < 0);
        }

        [Theory]
        [InlineData("""{"tag_name":"ramo-9999.1-1"}""", true)]
        [InlineData("""{"tag_name":"ramo-9999.1-1","prerelease":false}""", true)]
        [InlineData("""{"tag_name":"ramo-9999.1-1","prerelease":true}""", false)]
        [InlineData("""{"tag_name":"ramo-1.1-1","prerelease":false}""", false)]
        public void SoAnunciaVersaoPromovida(string json, bool expected)
        {
            Assert.Equal(expected, System.Text.Json.JsonSerializer.Deserialize<Version>(json)!.IsNewVersion);
        }
    }
}
