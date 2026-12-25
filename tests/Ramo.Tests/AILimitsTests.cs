using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

using SourceGit.AI;
using SourceGit.Commands;
using SourceGit.Models;
using SourceGit.ViewModels;
using Xunit;

using Change = SourceGit.Models.Change;

namespace Ramo.Tests
{
    /// <summary>
    ///     Para onde o código vai, com que autorização, até que tamanho e como o envio é interrompido.
    /// </summary>
    [SupportedOSPlatform("linux")]
    public class AILimitsTests
    {
        private const string TOKEN = "ghp_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

        [Theory]
        [InlineData("https://api.exemplo.com/v1", true)]
        [InlineData("http://localhost:11434/v1", true)]
        [InlineData("http://127.0.0.1:1234", true)]
        [InlineData("http://[::1]:1234", true)]
        [InlineData("http://api.exemplo.com/v1", false)]
        [InlineData("http://192.168.0.10:11434/v1", false)]
        [InlineData("http://localhost.exemplo.com/v1", false)]
        [InlineData("ftp://localhost", false)]
        [InlineData("api.exemplo.com", false)]
        [InlineData("", false)]
        public void SoAceitaHTTPNesteComputador(string server, bool expected)
        {
            Assert.Equal(expected, Service.IsSafeServer(server));
            Assert.Equal(!expected && server.Length > 0, new Service() { Server = server }.HasUnsafeServer);
        }

        [Fact]
        public async Task OHTTPExternoEBloqueadoAntesDaConexao()
        {
            // O endereço 0.0.0.0 não conta como este computador, mas chega aqui: se houvesse conexão, ela apareceria.
            var listener = new TcpListener(IPAddress.Any, 0);
            listener.Start();
            var service = Fake($"http://0.0.0.0:{((IPEndPoint)listener.LocalEndpoint).Port}");

            await Assert.ThrowsAsync<InvalidOperationException>(() => Generate(service, Package(("a.txt", "x"))));
            Assert.False(listener.Pending());
            listener.Stop();
        }

        [Fact]
        public async Task NaoSegueRedirecionamento()
        {
            using var other = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, Answer("x")));
            using var server = new FakeHostingServer((_, response) =>
            {
                response.StatusCode = 307;
                response.RedirectLocation = $"{other.URL}/chat/completions";
            });

            await Assert.ThrowsAnyAsync<Exception>(() => Generate(Fake(server.URL), Package(("a.txt", "x"))));
            Assert.Single(server.Requests);
            Assert.Empty(other.Requests);
        }

        [Fact]
        public async Task ParaNoLimiteDeRodadas()
        {
            using var server = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, Ask("a.txt")));
            await Assert.ThrowsAnyAsync<Exception>(() => Generate(Fake(server.URL), Package(("a.txt", "marcador-unico"))));

            var bodies = server.Requests.Select(x => x.Body).ToList();
            Assert.Equal(Agent.MaxRounds, bodies.Count);
            Assert.DoesNotContain("tool_choice", bodies[^2]);
            Assert.Contains("\"tool_choice\":\"none\"", bodies[^1]);

            // O mesmo arquivo não vai de novo a cada pedido.
            Assert.Equal(2, bodies[^1].Split("marcador-unico").Length);
        }

        [Fact]
        public async Task ParaNoLimiteDeVolume()
        {
            var files = Enumerable.Range(0, 6).Select(i => ($"{i}.txt", new string((char)('a' + i), DiffPackage.MaxCharsPerFile + 10))).ToArray();
            var count = 0;
            using var server = new FakeHostingServer((_, response) =>
                FakeHostingServer.Reply(response, Interlocked.Increment(ref count) == 1 ? Ask([.. files.Select(x => x.Item1)]) : Answer("Pronto")));

            var output = await Generate(Fake(server.URL), Package(files));
            Assert.Contains("Pronto", output);
            Assert.Contains(SourceGit.App.Text("AIAgent.Cut"), output);
            Assert.Contains("Not sent: 5.txt", output);
            Assert.InRange(server.Requests.Last().Body.Length, DiffPackage.MaxChars - 1000, DiffPackage.MaxChars + 10_000);

            // Uma lista de arquivos maior que o limite nem chega a ser enviada.
            await Assert.ThrowsAnyAsync<Exception>(() => Generate(Fake(server.URL), Package(files), new string('x', DiffPackage.MaxChars)));
            Assert.Equal(2, server.Requests.Count);
        }

        [Fact]
        public async Task PerguntaDeNovoQuandoOConteudoMuda()
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            void Stage(string file, string text)
            {
                File.WriteAllText(Path.Combine(repo, file), text);
                box.Run(repo, "add -A");
            }

            Stage(".env", "SENHA=primeira\n");
            Stage("a.txt", "comum\n");
            using var server = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, Answer("Mensagem")));
            var vm = new AIAssistant(Open(repo), Fake(server.URL), [Added(".env"), Added("a.txt")]);

            await vm.GenAsync();
            Assert.Equal([".env"], vm.SensitiveFiles);
            Assert.Empty(server.Requests);

            // Mudou enquanto a pergunta estava na tela.
            Stage(".env", "SENHA=segunda\n");
            await vm.ContinueAsync(true);
            Assert.Equal([".env"], vm.SensitiveFiles);
            Assert.Empty(server.Requests);

            await vm.ContinueAsync(true);
            Assert.Equal("Mensagem", vm.Response);
            Assert.Single(server.Requests);

            // Outro arquivo não muda a decisão, mas o mesmo arquivo com outro conteúdo muda.
            Stage("a.txt", "outro comum\n");
            await vm.GenAsync();
            Assert.Equal(2, server.Requests.Count);
            Stage(".env", "SENHA=terceira\n");
            await vm.GenAsync();
            Assert.Equal([".env"], vm.SensitiveFiles);
            Assert.Equal(2, server.Requests.Count);
            Assert.False(vm.IsGenerating);
        }

        [Fact]
        public async Task CancelaAConsultaDeModelos()
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "x\n");
            box.Run(repo, "add -A");

            using var release = new ManualResetEventSlim();
            using var server = new FakeHostingServer((_, _) => release.Wait(20_000));
            var service = Fake(server.URL);
            service.AutoFetchAvailableModels = true;
            var vm = new AIAssistant(Open(repo), service, [Added("a.txt")]);

            var task = vm.GenAsync();
            await WaitFor(() => server.Requests.Count == 1);
            Assert.True(vm.IsGenerating);
            vm.Cancel();
            await task.WaitAsync(TimeSpan.FromSeconds(5));
            release.Set();

            await Task.Delay(300);
            Assert.Equal((false, string.Empty), (vm.IsGenerating, vm.Response));
            Assert.Equal("/models", Assert.Single(server.Requests).Path);
        }

        [Fact]
        public async Task ALeituraTemLimiteEPodeSerCancelada()
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            File.WriteAllText(Path.Combine(repo, "a.txt"), new string('x', 5000));
            box.Run(repo, "add -A");
            Assert.Contains("xxx", await ReadForAI.Staged(repo, null, null).ReadAsync(default, 10_000));
            await Assert.ThrowsAsync<InvalidOperationException>(() => ReadForAI.Staged(repo, null, null).ReadAsync(default, 4000));

            // Falha do git não pode parecer "sem alterações", exceto a do histórico que ainda não existe.
            await Assert.ThrowsAsync<InvalidOperationException>(() => ReadForAI.Commit(repo, "nada", null).ReadAsync(default));
            Assert.Empty(await ReadForAI.RecentMessages(repo).ReadAsync(default));

            // O git demora porque chama outro programa, que também precisa terminar.
            var tool = Path.Combine(box.Root, "lento");
            GitSandbox.WriteScript(tool, $"#!/bin/bash\ntrap '' TERM\necho $$ > '{box.Root}/pid'\nsleep 60\n");
            File.WriteAllText(Path.Combine(repo, ".gitattributes"), "a.txt filter=lento\n");
            box.Run(repo, $"config filter.lento.clean \"{tool}\"");

            using var cancel = new CancellationTokenSource();
            File.WriteAllText(Path.Combine(repo, "a.txt"), "y");
            var task = ReadForAI.Unstaged(repo, null).ReadAsync(cancel.Token);
            await AssertEndsAfter(box, () => cancel.Cancel());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }

        [Fact]
        public async Task CancelarOAgenteEncerraOsFilhos()
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "agente");
            GitSandbox.WriteScript(file, $"#!/bin/bash\n(trap '' TERM; echo $BASHPID > '{box.Root}/pid'; while true; do sleep 1; done) &\nwait\n");

            using var cancel = new CancellationTokenSource();
            var task = new CliAgent(CliAgentType.Claude, file).AskAsync("oi", TimeSpan.FromSeconds(30), cancel.Token);
            await AssertEndsAfter(box, () => cancel.Cancel());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }

        [Fact]
        public async Task OHistoricoSoVaiComAutorizacao()
        {
            Assert.False(new Preferences().AISendRecentMessages);

            using var box = new GitSandbox();
            var repo = box.Init("a");
            box.Commit(repo, "a.txt", "um\n", "marcador-do-historico");
            box.Commit(repo, "a.txt", "dois\n", $"Guardar {TOKEN}");
            var sha = box.Run(repo, "rev-parse HEAD");
            File.WriteAllText(Path.Combine(repo, "b.txt"), "x\n");
            box.Run(repo, "add -A");

            var file = Path.Combine(box.Root, "agente");
            GitSandbox.WriteScript(file, "#!/bin/bash\ncat\n");
            var agent = new CliAgent(CliAgentType.Claude, file);

            // O agente de mentira responde com o que recebeu.
            var pref = Preferences.Instance;
            foreach (var isAllowed in new[] { false, true })
            {
                pref.AISendRecentMessages = isAllowed;
                var task = AgentTask.WriteCommitMessage(Open(repo), agent, [Added("b.txt")]);
                await task.StartAsync();
                Assert.Empty(task.Error);
                Assert.Contains("b.txt", task.Response);
                Assert.Equal(isAllowed, task.Response.Contains("marcador-do-historico"));
                Assert.DoesNotContain(TOKEN, task.Response);
            }

            pref.AISendRecentMessages = false;

            // Ao explicar um commit, a mensagem dele vai junto. Se ela tiver um segredo, há a pergunta.
            var explain = AgentTask.ExplainCommit(Open(repo), agent, new SourceGit.Models.Commit() { SHA = sha });
            await explain.StartAsync();
            Assert.Single(explain.SensitiveFiles);
            Assert.Empty(explain.Response);
            await explain.ContinueAsync(false);
            Assert.Contains("+dois", explain.Response);
            Assert.DoesNotContain(TOKEN, explain.Response);
        }

        [Fact]
        public void ListaDeArquivosDeForaTemLimite()
        {
            var package = Package([.. Enumerable.Range(0, 500).Select(i => ($"{i}/.env", "x"))]);
            Assert.Contains("and 400 more", package.Build(false).Text);
        }

        [Fact]
        public async Task TrocarOServidorPedeOutraChaveEOutraDecisao()
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            File.WriteAllText(Path.Combine(repo, ".env"), "SENHA=x\n");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "comum\n");
            box.Run(repo, "add -A");
            using var first = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, Answer("Primeiro")));
            using var second = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, Answer("Segundo")));
            var service = Fake(first.URL);
            var vm = new AIAssistant(Open(repo), service, [Added(".env"), Added("a.txt")]);
            await vm.GenAsync();
            await vm.ContinueAsync(true);
            Assert.Equal("Primeiro", vm.Response);

            // O mesmo conteúdo, para outro servidor.
            service.Server = second.URL;
            Assert.Empty(service.CachedApiKey);
            await vm.GenAsync();
            Assert.Equal([".env"], vm.SensitiveFiles);

            // Mesmo com a permissão, falta a chave do novo servidor.
            await vm.ContinueAsync(true);
            Assert.Contains("[ERROR]", vm.Text);
            Assert.Empty(second.Requests);

            // Trocado depois da permissão, o pedido não leva a chave de um para o outro.
            service.CachedApiKey = "chave do segundo";
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetOpenAIClientAsync(first.URL, CancellationToken.None));
            await vm.ContinueAsync(true);
            Assert.Equal("Segundo", vm.Response);
            Assert.Equal("Bearer chave do segundo", Assert.Single(second.Requests).Authorization);
            Assert.Single(first.Requests);
        }

        [Fact]
        public void EnderecoDesteComputadorNaoPassaPorProxy()
        {
            var old = System.Net.Http.HttpClient.DefaultProxy;
            try
            {
                System.Net.Http.HttpClient.DefaultProxy = new WebProxy("http://proxy.exemplo.com:3128");
                foreach (var local in new[] { "http://localhost:11434/v1", "http://127.0.0.1:1", "http://[::1]:1" })
                {
                    Assert.True(LocalBypassProxy.Instance.IsBypassed(new Uri(local)));
                    Assert.Null(LocalBypassProxy.Instance.GetProxy(new Uri(local)));
                }

                // Os demais continuam a usar o proxy do sistema.
                Assert.Equal("proxy.exemplo.com", LocalBypassProxy.Instance.GetProxy(new Uri("https://api.exemplo.com"))!.Host);
                Assert.False(LocalBypassProxy.Instance.IsBypassed(new Uri("https://api.exemplo.com")));
            }
            finally
            {
                System.Net.Http.HttpClient.DefaultProxy = old;
            }
        }

        private static async Task AssertEndsAfter(GitSandbox box, Action cancel)
        {
            var file = Path.Combine(box.Root, "pid");
            await WaitFor(() => File.Exists(file) && File.ReadAllText(file).EndsWith('\n'));
            var folder = $"/proc/{File.ReadAllText(file).Trim()}";
            Assert.True(Directory.Exists(folder));
            cancel();
            await WaitFor(() => !Directory.Exists(folder));
        }

        private static async Task WaitFor(Func<bool> condition)
        {
            var clock = Stopwatch.StartNew();
            while (!condition())
            {
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "Tempo esgotado");
                await Task.Delay(20);
            }
        }

        private static Repository Open(string path) => new(false, path, path + "/.git");
        private static Change Added(string path) => new() { Path = path, Index = ChangeState.Added };
        private static Service Fake(string server) => new() { Server = server, Model = "m", CachedApiKey = "chave", AutoFetchAvailableModels = false };

        private static DiffPackage Package(params (string Path, string Text)[] files)
        {
            return DiffPackage.Parse(string.Concat(files.Select(x => $"diff --git a/{x.Path} b/{x.Path}\n--- a/{x.Path}\n+++ b/{x.Path}\n@@ -0,0 +1 @@\n+{x.Text}\n")));
        }

        private static async Task<List<string>> Generate(Service service, DiffPackage package, string changes = "A\ta.txt")
        {
            var output = new List<string>();
            await new Agent(service, service.Server).GenerateCommitMessageAsync("main", changes, package, false, output.Add, CancellationToken.None);
            return output;
        }

        private static string Answer(string text) => Completion("stop", $$"""{"role":"assistant","content":"{{text}}"}""");

        private static string Ask(params string[] files)
        {
            var calls = string.Join(',', files.Select((x, i) => $$$"""{"id":"c{{{i}}}","type":"function","function":{"name":"GetDetailChangesInFile","arguments":"{\"file\":\"{{{x}}}\"}"}}"""));
            return Completion("tool_calls", $$"""{"role":"assistant","content":null,"tool_calls":[{{calls}}]}""");
        }

        private static string Completion(string reason, string message)
        {
            return $$$"""{"id":"1","object":"chat.completion","created":1,"model":"m","choices":[{"index":0,"finish_reason":"{{{reason}}}","message":{{{message}}}}],"usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}""";
        }
    }
}
