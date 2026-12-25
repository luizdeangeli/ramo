using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class RemoteTests
    {
        [Theory]
        [InlineData("https://ana:segredo@host/repo.git", "https://ana@host/repo.git")]
        [InlineData("https://ana@host/repo.git", "https://ana@host/repo.git")]
        [InlineData("https://host:8080/repo.git", "https://host:8080/repo.git")]
        [InlineData("git@host:grupo/repo.git", "git@host:grupo/repo.git")]
        [InlineData("ssh://git@host:2222/grupo/repo.git", "ssh://git@host:2222/grupo/repo.git")]
        [InlineData("https://host/repo@v2.git", "https://host/repo@v2.git")]
        [InlineData("https://host/repo.git?ref=a@b", "https://host/repo.git?ref=a@b")]
        // Token no lugar do usuário
        [InlineData("https://ghp_abc@github.com/a/b.git", "https://***@github.com/a/b.git")]
        [InlineData("https://glpat-abc@gitlab.com/a/b.git", "https://***@gitlab.com/a/b.git")]
        [InlineData("https://0123456789abcdef0123456789abcdef01234567@host/b.git", "https://***@host/b.git")]
        [InlineData("https://0123456789abcdef0123456789abcdef01234567:x-oauth-basic@host/b.git", "https://***@host/b.git")]
        [InlineData("https://0123456789abcdef0123456789abcdef01234567:@host/b.git", "https://***@host/b.git")]
        [InlineData("https://:segredo@host/b.git", "https://***@host/b.git")]
        // Nomes de usuário compridos não são tokens
        [InlineData("https://empresa-de-desenvolvimento@host/b.git", "https://empresa-de-desenvolvimento@host/b.git")]
        [InlineData("https://ana.beatriz.2020%40example.com@host/b.git", "https://ana.beatriz.2020%40example.com@host/b.git")]
        // A senha pode ter uma arroba
        [InlineData("https://ana:se@gredo@host/b.git", "https://ana@host/b.git")]
        // Caracteres que deveriam estar codificados
        [InlineData("https://ana:se'gr\"edo@host/b.git", "https://ana@host/b.git")]
        [InlineData("https://ana:se gredo@host/b.git", "https://ana@host/b.git")]
        [InlineData("https://ana:se/gredo@host/b.git", "https://ana@host/b.git")]
        [InlineData("https://ana:se?gredo@host/b.git", "https://ana@host/b.git")]
        [InlineData("https://ana:se#gredo@host/b.git", "https://ana@host/b.git")]
        [InlineData("https://ana:se/gr@edo@host/b.git", "https://ana@host/b.git")]
        [InlineData("https://host:8443/a@b/c.git", "https://host:8443/a@b/c.git")]
        [InlineData("http://[::1]:8080/a@b.git", "http://[::1]:8080/a@b.git")]
        [InlineData("", "")]
        [InlineData(null, null)]
        public void EscondeASenha(string url, string expected)
        {
            Assert.Equal(expected, Remote.HidePassword(url));
        }

        [Theory]
        [InlineData("clone --progress \"https://ana:segredo@host/a.git\" destino", "clone --progress \"https://ana@host/a.git\" destino")]
        [InlineData("remote add origin https://ghp_abc@github.com/a/b.git\nremote add outro ssh://git@host/a.git", "remote add origin https://***@github.com/a/b.git\nremote add outro ssh://git@host/a.git")]
        [InlineData("remote set-url origin \"https://ana:se gr'edo@host/a.git\"", "remote set-url origin \"https://ana@host/a.git\"")]
        [InlineData("erro em https://ana:se/gr#edo@host/a.git e https://host:80/x?y@z", "erro em https://ana@host/a.git e https://host:80/x?y@z")]
        [InlineData("commit --file=\"/tmp/a\" ana@example.com", "commit --file=\"/tmp/a\" ana@example.com")]
        public void EscondeASenhaDentroDeUmTexto(string text, string expected)
        {
            Assert.Equal(expected, Remote.HidePassword(text));
        }

        [Theory]
        [InlineData("clone -c http.extraHeader=\"Authorization: Bearer MARCADOR\" \"https://host/a.git\"", "clone -c http.extraHeader=\"Authorization:***\" \"https://host/a.git\"")]
        [InlineData("clone -c \"http.https://host/.extraheader=X-Qualquer: MARCADOR final\" \"https://host/a.git\"", "clone -c \"http.https://host/.extraheader=X-Qualquer:***\" \"https://host/a.git\"")]
        [InlineData("config http.extraHeader 'PRIVATE-TOKEN: MARCADOR'", "config http.extraHeader 'PRIVATE-TOKEN:***'")]
        [InlineData("> Authorization: Basic MARCADOR", "> Authorization: ***")]
        [InlineData("X-Api-Key: MARCADOR fim", "X-Api-Key: *** fim")]
        [InlineData("push https://ana:MARCADOR@host/a.git", "push https://ana@host/a.git")]
        [InlineData("Compressing objects: 100% (3/3)", "Compressing objects: 100% (3/3)")]
        [InlineData("error: src refspec main", "error: src refspec main")]
        [InlineData(null, null)]
        public void EscondeOsCabecalhosDeAutorizacao(string text, string expected)
        {
            Assert.Equal(expected, Remote.HideSecrets(text));
        }

        [Theory]
        [InlineData("https://host/grupo/repo.git", true)]
        [InlineData("git@host:grupo/repo.git", true)]
        [InlineData("git@host:/caminho/absoluto/repo.git", true)]
        [InlineData("ssh://git@host:2222/grupo/repo.git", true)]
        [InlineData("repo", false)]
        [InlineData("", false)]
        public void ReconheceURL(string url, bool expected)
        {
            Assert.Equal(expected, Remote.IsValidURL(url));
        }
    }
}
