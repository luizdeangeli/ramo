using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Threading.Tasks;

using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    /// <summary>
    ///     Senhas e tokens escritos na URL de um remoto.
    /// </summary>
    public class URLCredentialTests
    {
        [Theory]
        [InlineData("https://ana:segredo@host/a/b.git", "https://ana@host/a/b.git", "ana", "segredo")]
        [InlineData("https://ana%40x.com:s%2Fe%40g@host:8443/b.git", "https://ana%40x.com@host:8443/b.git", "ana@x.com", "s/e@g")]
        [InlineData("https://ghp_abc@github.com/a/b.git", "https://github.com/a/b.git", "x-access-token", "ghp_abc")]
        [InlineData("https://ghp_abc:x-oauth-basic@github.com/a/b.git", "https://github.com/a/b.git", "x-access-token", "ghp_abc")]
        [InlineData("https://oauth2:glpat-abc@gitlab.com/a/b.git", "https://oauth2@gitlab.com/a/b.git", "oauth2", "glpat-abc")]
        [InlineData("https://ATCTTabc@bitbucket.org/a/b.git", "https://bitbucket.org/a/b.git", "x-token-auth", "ATCTTabc")]
        [InlineData("https://ana:se gr'e\"do@host/b.git", "https://ana@host/b.git", "ana", "se gr'e\"do")]
        [InlineData("https://:segredo@host/b.git", "https://host/b.git", "x-access-token", "segredo")]
        public void SeparaASenha(string url, string clean, string username, string password)
        {
            var credential = SourceGit.Models.Remote.ExtractPassword(url);
            Assert.Equal((clean, username, password), (credential.CleanURL, credential.Username, credential.Password));
            Assert.False(SourceGit.Models.Remote.HasPassword(clean));
            Assert.True(credential.IsSameServer(url));
            Assert.False(credential.IsSameServer("https://outro.com/a/b.git"));
        }

        [Theory]
        [InlineData("https://host/a.git")]
        [InlineData("https://ana@host/a.git")]
        [InlineData("https://host/a@v2:x.git")]
        [InlineData("git@host:a/b.git")]
        [InlineData("ssh://git@host:22/a/b.git")]
        [InlineData("../outro")]
        [InlineData("")]
        [InlineData(null)]
        public void AceitaURLSemSenha(string url)
        {
            Assert.False(SourceGit.Models.Remote.HasPassword(url));
            Assert.Null(SourceGit.Models.Remote.ExtractPassword(url));
        }

        [Fact]
        public void AsJanelasRecusamASenha()
        {
            using var box = new GitSandbox();
            var path = box.Init("repo");
            var repo = new Repository(false, path, path + "/.git");
            var remote = new SourceGit.Models.Remote() { Name = "origin", URL = "https://host/a.git" };
            const string bad = "https://ana:segredo@host/b.git";
            const string good = "https://ana@host/b.git";

            foreach (var (url, expected) in new[] { (bad, false), (good, true) })
            {
                Assert.Equal(expected, SourceGit.ViewModels.Clone.ValidateRemote(url, null) == ValidationResult.Success);
                Assert.Equal(expected, AddSubmodule.ValidateURL(url, null) == ValidationResult.Success);
                Assert.Equal(expected, ChangeSubmoduleUrl.ValidateUrl(url, null) == ValidationResult.Success);
                Assert.Equal(expected, AddRemote.ValidateRemoteURL(url, new ValidationContext(new AddRemote(repo))) == ValidationResult.Success);
                Assert.Equal(expected, EditRemote.ValidateRemoteURL(url, new ValidationContext(new EditRemote(repo, remote))) == ValidationResult.Success);
                Assert.Equal(expected, SetPushURL.ValidatePushURL(url, new ValidationContext(new SetPushURL(repo, remote))) == ValidationResult.Success);
            }
        }

        [Fact]
        public async Task MoveASenhaERetiraDaURL()
        {
            using var box = new GitSandbox();
            var (path, edit) = Edit(box, "https://ana:segredo@host/a.git");
            var saved = Path.Combine(box.Root, "senhas");
            box.Run(path, $"config credential.helper \"store --file={saved}\"");

            Assert.True(edit.HasPasswordInURL);
            Assert.Equal("https://ana@host/a.git", edit.Url);
            Assert.True(await edit.Sure(), string.Join('\n', box.Errors));

            Assert.Equal("https://ana@host/a.git", box.Run(path, "config remote.origin.url"));
            Assert.Equal("https://ana:segredo@host", File.ReadAllText(saved).Trim());
            Assert.DoesNotContain("segredo", File.ReadAllText(Path.Combine(path, ".git", "config")));
        }

        [Fact]
        public void SeparaASenhaComBarra()
        {
            var credential = SourceGit.Models.Remote.ExtractPassword("https://ana:s/e?g#o@host:8443/b.git");
            Assert.Equal(("https://ana@host:8443/b.git", "ana", "s/e?g#o"), (credential.CleanURL, credential.Username, credential.Password));
        }

        [Fact]
        public void SemSaberOndeASenhaTerminaNaoESeparada()
        {
            const string url = "https://ana:s/e@g@host/b.git";
            Assert.True(SourceGit.Models.Remote.HasPassword(url));
            Assert.Null(SourceGit.Models.Remote.ExtractPassword(url));
        }

        [Fact]
        public async Task SoOCacheTemporarioNaoBasta()
        {
            using var box = new GitSandbox();
            var (path, edit) = Edit(box, "https://ana:segredo@host/a.git");
            var called = Path.Combine(box.Root, "chamado");
            box.Run(path, $"config credential.helper \"!f() {{ touch '{called}'; cat; }}; : credential-cache; f\"");

            Assert.False(await edit.Sure());
            Assert.False(File.Exists(called));
            Assert.Equal("https://ana:segredo@host/a.git", box.Run(path, "config remote.origin.url"));

            // Outro ajudante junto do cache é suficiente, mesmo que valha só para este servidor.
            var saved = Path.Combine(box.Root, "senhas");
            box.Run(path, "config credential.https://outro.helper \"!false\"");
            box.Run(path, $"config credential.https://host.helper \"store --file={saved}\"");
            Assert.True(await edit.Sure(), string.Join('\n', box.Errors));
            Assert.Equal("https://ana:segredo@host", File.ReadAllText(saved).Trim());
        }

        [Fact]
        public async Task SemConfirmacaoORemotoNaoMuda()
        {
            using var box = new GitSandbox();
            var (path, edit) = Edit(box, "https://ana:segredo@host/a.git");
            edit.Name = "outro";

            Assert.False(await edit.Sure());
            Assert.Equal("https://ana:segredo@host/a.git", box.Run(path, "config remote.origin.url"));
            Assert.DoesNotContain("segredo", string.Join('\n', box.Errors));
        }

        [Fact]
        public async Task SemMoverAURLFicaComoEsta()
        {
            using var box = new GitSandbox();
            var (path, edit) = Edit(box, "https://ana:segredo@host/a.git");
            edit.Name = "outro";
            edit.MovePasswordToKeychain = false;

            Assert.True(await edit.Sure(), string.Join('\n', box.Errors));
            Assert.Equal("https://ana:segredo@host/a.git", box.Run(path, "config remote.outro.url"));
        }

        [Fact]
        public async Task RetiraAURLDePushSemUsarASenhaNoComando()
        {
            using var box = new GitSandbox();
            var path = box.Init("repo");
            box.Run(path, "remote add origin https://host/a.git");
            box.Run(path, "remote set-url --push origin https://ana:segredo@host/b.git");

            Assert.True(await new SourceGit.Commands.Remote(path).SetURLAsync("origin", ".*", true, true), string.Join('\n', box.Errors));
            Assert.Equal("https://host/a.git", box.Run(path, "remote get-url --push origin"));
        }

        private static (string, EditRemote) Edit(GitSandbox box, string url)
        {
            var path = box.Init("repo");
            box.Run(path, $"remote add origin {url}");
            var remote = new SourceGit.Models.Remote() { Name = "origin", URL = url };
            return (path, new EditRemote(new Repository(false, path, path + "/.git"), remote));
        }
    }
}
