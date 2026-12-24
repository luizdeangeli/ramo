using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class HostingApiTests
    {
        private const string TOKEN = "segredo-do-teste-123";

        [Theory]
        [InlineData("github.com", "https://github.com")]
        [InlineData(" https://www.github.com/ ", "https://github.com")]
        [InlineData("https://GIT.Empresa.com:8443/gitlab/", "https://git.empresa.com:8443/gitlab")]
        [InlineData("http://127.0.0.1:8080", "http://127.0.0.1:8080")]
        [InlineData("http://git.empresa.com", null)]
        [InlineData("ftp://git.empresa.com", null)]
        [InlineData("https://ana:senha@git.empresa.com", null)]
        [InlineData("https://git.empresa.com/?a=1", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void SoAceitaEnderecoSeguro(string input, string expected)
        {
            Assert.Equal(expected != null, HostingAccount.TryNormalizeHost(input, out var host));
            Assert.Equal(expected, host);
        }

        [Theory]
        [InlineData(HostingService.GitHub, "https://github.com", "https://api.github.com")]
        [InlineData(HostingService.GitHub, "https://empresa.ghe.com", "https://api.empresa.ghe.com")]
        [InlineData(HostingService.GitHub, "https://git.empresa.com", "https://git.empresa.com/api/v3")]
        [InlineData(HostingService.GitLab, "https://gitlab.com", "https://gitlab.com/api/v4")]
        [InlineData(HostingService.GitLab, "https://empresa.com/gitlab", "https://empresa.com/gitlab/api/v4")]
        [InlineData(HostingService.Bitbucket, "https://bitbucket.org", "https://api.bitbucket.org/2.0")]
        public void MontaOEnderecoDaAPI(HostingService service, string host, string expected)
        {
            Assert.Equal(expected, HostingApi.GetBaseURL(service, host));
        }

        [Fact]
        public async Task GitHubListaTodasAsPaginas()
        {
            using var server = new FakeHostingServer((req, res) =>
            {
                if (req.Query.EndsWith("&page=1"))
                {
                    // O endereço da próxima página não é usado, só a informação de que ela existe.
                    res.AddHeader("Link", "<https://outro.example.com/user/repos?page=2>; rel=\"next\", <https://outro.example.com/user/repos?page=2>; rel=\"last\"");
                    FakeHostingServer.Reply(res, "[" + GitHubRepo("site", "Organization") + "," + GitHubRepo("api", "User", "true", "true") + "]");
                }
                else
                {
                    FakeHostingServer.Reply(res, "[" + GitHubRepo("base", "User") + "]");
                }
            });

            var list = await new HostingApi(HostingService.GitHub, server.URL, TOKEN).GetRepositoriesAsync(CancellationToken.None);

            Assert.False(list.IsTruncated);
            Assert.Equal(["api", "base", "site"], list.Repositories.Select(x => x.Name));
            Assert.True(list.Repositories[0] is { IsPrivate: true, IsFork: true, IsFromOrganization: false });
            Assert.True(list.Repositories[2] is { IsPrivate: false, IsFork: false, IsFromOrganization: true });
            Assert.Equal("https://github.com/ana/api.git", list.Repositories[0].GetCloneURL(false));
            Assert.Equal("git@github.com:ana/api.git", list.Repositories[0].GetCloneURL(true));
            Assert.Equal(2, server.Requests.Count);
            Assert.All(server.Requests, x =>
            {
                Assert.Equal("/api/v3/user/repos", x.Path);
                Assert.Equal($"Bearer {TOKEN}", x.Authorization);
                Assert.Equal("git-client", x.UserAgent);
                Assert.DoesNotContain(TOKEN, x.Query);
            });
        }

        [Fact]
        public async Task GitLabListaTodasAsPaginas()
        {
            using var server = new FakeHostingServer((req, res) =>
            {
                var isFirst = req.Query.EndsWith("&page=1");
                res.AddHeader("X-Next-Page", isFirst ? "2" : "");
                FakeHostingServer.Reply(res, isFirst ?
                    """[{"name":"Loja","path_with_namespace":"empresa/loja","visibility":"private","namespace":{"kind":"group"},"http_url_to_repo":"https://gitlab.com/empresa/loja.git","ssh_url_to_repo":"git@gitlab.com:empresa/loja.git"}]""" :
                    """[{"name":"Blog","path_with_namespace":"ana/blog","visibility":"public","namespace":{"kind":"user"},"forked_from_project":{"id":1},"http_url_to_repo":"https://gitlab.com/ana/blog.git","ssh_url_to_repo":"git@gitlab.com:ana/blog.git"}]""");
            });

            var list = await new HostingApi(HostingService.GitLab, server.URL, TOKEN).GetRepositoriesAsync(CancellationToken.None);

            Assert.Equal(["Blog", "Loja"], list.Repositories.Select(x => x.Name));
            Assert.True(list.Repositories[0] is { IsPrivate: false, IsFork: true, IsFromOrganization: false });
            Assert.True(list.Repositories[1] is { IsPrivate: true, IsFork: false, IsFromOrganization: true });
            Assert.All(server.Requests, x =>
            {
                Assert.Equal("/api/v4/projects", x.Path);
                Assert.Contains("membership=true", x.Query);
                Assert.Equal(TOKEN, x.PrivateToken);
            });
        }

        [Fact]
        public async Task BitbucketListaOsWorkspaces()
        {
            FakeHostingServer server = null;
            using var fake = server = new FakeHostingServer((req, res) => FakeHostingServer.Reply(res, (req.Path, req.Query.Contains("page=2")) switch
            {
                ("/2.0/user/workspaces", _) => """{"values":[{"workspace":{"slug":"ana"}},{"workspace":{"slug":"empresa"}}]}""",
                ("/2.0/repositories/ana", false) => $$"""{"values":[{{BitbucketRepo("ana", "um", "user")}}],"next":"{{server.URL}}/2.0/repositories/ana?page=2"}""",
                ("/2.0/repositories/ana", true) => $$"""{"values":[{{BitbucketRepo("ana", "dois", "user")}}]}""",
                _ => $$"""{"values":[{{BitbucketRepo("empresa", "tres", "team")}}]}""",
            }));

            var list = await new HostingApi(HostingService.Bitbucket, server.URL, TOKEN).GetRepositoriesAsync(CancellationToken.None);

            Assert.False(list.IsTruncated);
            Assert.Equal(["dois", "tres", "um"], list.Repositories.Select(x => x.Name));
            Assert.Equal([false, true, false], list.Repositories.Select(x => x.IsFromOrganization));
            Assert.Equal("git@bitbucket.org:ana/um.git", list.Repositories[2].SshURL);
            Assert.Equal(4, server.Requests.Count);
        }

        [Fact]
        public async Task BitbucketNaoSegueProximaPaginaDeOutroServidor()
        {
            using var other = new FakeHostingServer((_, res) => FakeHostingServer.Reply(res, """{"values":[]}"""));
            using var server = new FakeHostingServer((_, res) => FakeHostingServer.Reply(res, $$"""{"values":[],"next":"{{other.URL}}/2.0/user/workspaces?page=2"}"""));

            await AssertFails(HostingApiError.Redirected, HostingService.Bitbucket, server);
            Assert.Empty(other.Requests);
        }

        [Fact]
        public async Task ParaNoLimiteDePaginas()
        {
            using var server = new FakeHostingServer((_, res) =>
            {
                res.AddHeader("Link", "<https://api.github.com/user/repos?page=2>; rel=\"next\"");
                FakeHostingServer.Reply(res, "[" + GitHubRepo("x", "User") + "]");
            });

            var list = await new HostingApi(HostingService.GitHub, server.URL, TOKEN).GetRepositoriesAsync(CancellationToken.None);

            Assert.True(list.IsTruncated);
            Assert.Equal(HostingApi.MAX_PAGES, server.Requests.Count);
        }

        [Theory]
        [InlineData(HostingService.GitHub)]
        [InlineData(HostingService.GitLab)]
        [InlineData(HostingService.Bitbucket)]
        public async Task NaoLevaOTokenAOutroServidor(HostingService service)
        {
            using var other = new FakeHostingServer((_, res) => FakeHostingServer.Reply(res, "[]"));
            using var server = new FakeHostingServer((_, res) =>
            {
                res.StatusCode = 302;
                res.AddHeader("Location", $"{other.URL}/roubo");
            });

            await AssertFails(HostingApiError.Redirected, service, server);
            Assert.Empty(other.Requests);
        }

        [Fact]
        public async Task SegueRedirecionamentoNoMesmoServidor()
        {
            using var server = new FakeHostingServer((req, res) =>
            {
                if (req.Path == "/api/v3/user")
                {
                    res.StatusCode = 307;
                    res.AddHeader("Location", "/api/v3/usuario");
                }
                else
                {
                    FakeHostingServer.Reply(res, """{"login":"ana"}""");
                }
            });

            Assert.Equal("ana", await new HostingApi(HostingService.GitHub, server.URL, TOKEN).GetUsernameAsync(CancellationToken.None));
        }

        [Fact]
        public async Task NaoSegueRedirecionamentoSemFim()
        {
            using var server = new FakeHostingServer((_, res) =>
            {
                res.StatusCode = 302;
                res.AddHeader("Location", "/de-novo");
            });

            await AssertFails(HostingApiError.UnexpectedResponse, HostingService.GitHub, server);
            Assert.True(server.Requests.Count < 6);
        }

        [Theory]
        [InlineData(401, null, null, HostingApiError.Unauthorized)]
        [InlineData(403, null, null, HostingApiError.Forbidden)]
        [InlineData(403, "X-RateLimit-Remaining", "0", HostingApiError.RateLimited)]
        [InlineData(403, "Retry-After", "60", HostingApiError.RateLimited)]
        [InlineData(429, null, null, HostingApiError.RateLimited)]
        [InlineData(404, null, null, HostingApiError.NotFound)]
        [InlineData(503, null, null, HostingApiError.ServerError)]
        [InlineData(422, null, null, HostingApiError.UnexpectedResponse)]
        public async Task DistingueOsErros(int status, string header, string value, HostingApiError expected)
        {
            using var server = new FakeHostingServer((_, res) =>
            {
                if (header != null)
                    res.AddHeader(header, value);
                FakeHostingServer.Reply(res, $$"""{"message":"{{TOKEN}}"}""", status);
            });

            await AssertFails(expected, HostingService.GitHub, server);
        }

        [Theory]
        [InlineData("<html>Entrar</html>")]
        [InlineData("")]
        [InlineData("{}")]
        [InlineData("null")]
        [InlineData("\"texto\"")]
        [InlineData("[{\"name\":")]
        public async Task RecusaRespostaInesperada(string body)
        {
            using var server = new FakeHostingServer((_, res) => FakeHostingServer.Reply(res, body));

            await AssertFails(HostingApiError.UnexpectedResponse, HostingService.GitHub, server);
            await AssertFails(HostingApiError.UnexpectedResponse, HostingService.GitLab, server);
            await AssertFails(HostingApiError.UnexpectedResponse, HostingService.Bitbucket, server);
        }

        [Fact]
        public async Task IgnoraRepositorioComDadosInvalidos()
        {
            using var server = new FakeHostingServer((_, res) => FakeHostingServer.Reply(res, "[1, null, {}, {\"name\":5}, {\"name\":\"sem-url\"}," +
                "{\"name\":\"perigoso\",\"clone_url\":\"ext::sh -c id\",\"ssh_url\":\"--upload-pack=id\",\"owner\":[]}," +
                "{\"name\":\"sem-tls\",\"clone_url\":\"http://github.com/ana/x.git\"}," +
                GitHubRepo("bom", "User") + "]"));

            var list = await new HostingApi(HostingService.GitHub, server.URL, TOKEN).GetRepositoriesAsync(CancellationToken.None);
            Assert.Equal("bom", Assert.Single(list.Repositories).Name);
        }

        [Theory]
        [InlineData("https://ana@bitbucket.org/ana/um.git", "https://ana@bitbucket.org/ana/um.git")]
        [InlineData("https://ana:senha@bitbucket.org/ana/um.git", "https://ana@bitbucket.org/ana/um.git")]
        [InlineData("file:///etc/passwd", null)]
        [InlineData(null, null)]
        public void LimpaAURLDeClone(string url, string expected)
        {
            Assert.Equal(expected, HostedRepository.CheckHttpsURL(url));
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("abc\r\nX-Outro: 1")]
        [InlineData("com espaço")]
        public void RecusaTokenInvalido(string token)
        {
            var e = Assert.Throws<HostingApiException>(() => new HostingApi(HostingService.GitHub, "https://github.com", token));
            Assert.Equal(HostingApiError.InvalidToken, e.Error);
            Assert.True(string.IsNullOrEmpty(token) || !e.ToString().Contains(token));
        }

        [Fact]
        public async Task AvisaQuandoNaoConecta()
        {
            string url;
            using (var server = new FakeHostingServer((_, _) => { }))
                url = server.URL;

            var api = new HostingApi(HostingService.GitHub, url, TOKEN);
            var e = await Assert.ThrowsAsync<HostingApiException>(() => api.GetUsernameAsync(CancellationToken.None));
            Assert.Equal(HostingApiError.NoConnection, e.Error);
            Assert.DoesNotContain(TOKEN, e.ToString());
        }

        [Fact]
        public async Task CancelaOPedido()
        {
            using var release = new ManualResetEventSlim();
            using var server = new FakeHostingServer((_, _) => release.Wait(5000));
            using var cancellation = new CancellationTokenSource(200);

            var api = new HostingApi(HostingService.GitHub, server.URL, TOKEN);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.GetUsernameAsync(cancellation.Token));
            release.Set();
        }

        [Fact]
        public void ContaNaoTemOToken()
        {
            var names = typeof(HostingAccount).GetProperties().Select(x => x.Name).Order();
            Assert.Equal(["CanKeepTokens", "Description", "Host", "PreferSSH", "Service", "Username"], names);
        }

        private static async Task AssertFails(HostingApiError expected, HostingService service, FakeHostingServer server)
        {
            var api = new HostingApi(service, server.URL, TOKEN);
            var e = await Assert.ThrowsAsync<HostingApiException>(() => api.GetRepositoriesAsync(CancellationToken.None));
            Assert.Equal(expected, e.Error);
            Assert.DoesNotContain(TOKEN, e.ToString());
        }

        private static string GitHubRepo(string name, string owner, string isPrivate = "false", string isFork = "false")
        {
            return $$"""{"name":"{{name}}","full_name":"ana/{{name}}","owner":{"login":"ana","type":"{{owner}}"},"private":{{isPrivate}},"fork":{{isFork}},"clone_url":"https://github.com/ana/{{name}}.git","ssh_url":"git@github.com:ana/{{name}}.git"}""";
        }

        private static string BitbucketRepo(string workspace, string name, string owner)
        {
            return $$"""{"links":{"clone":[{"name":"https","href":"https://ana@bitbucket.org/{{workspace}}/{{name}}.git"},{"name":"ssh","href":"git@bitbucket.org:{{workspace}}/{{name}}.git"}]},"name":"{{name}}","full_name":"{{workspace}}/{{name}}","owner":{"type":"{{owner}}"},"is_private":true}""";
        }
    }
}
