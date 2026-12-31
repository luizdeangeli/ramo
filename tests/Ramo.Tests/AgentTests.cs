using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

using SourceGit.AI;
using SourceGit.Commands;
using SourceGit.Native;
using Xunit;

namespace Ramo.Tests
{
    /// <summary>
    ///     Usa um agente de mentira. Os testes nunca chamam o Claude nem o Codex de verdade.
    /// </summary>
    [SupportedOSPlatform("linux")]
    public class AgentTests
    {
        private static CliAgent Fake(GitSandbox box, string script, CliAgentType type = CliAgentType.Claude)
        {
            var file = Path.Combine(box.Root, "agente");
            GitSandbox.WriteScript(file, $"#!/bin/bash\n{script}\n");
            return new CliAgent(type, file);
        }

        private static Task<string> Ask(CliAgent agent, string prompt, int seconds = 30, CancellationToken token = default)
        {
            return agent.AskAsync(prompt, TimeSpan.FromSeconds(seconds), token);
        }

        [Fact]
        public async Task DiagnosticUsesOnlyVersionAndHelp()
        {
            using var box = new GitSandbox();
            var agent = Fake(box, """
                case "$1" in
                    --version) echo "fixture 1.0";;
                    --help) echo "--safe-mode --tools";;
                    *) exit 51;;
                esac
                """);
            var (version, missing) = await agent.DiagnoseAsync(default);
            Assert.Equal("fixture 1.0", version);
            Assert.Equal("--strict-mcp-config", Assert.Single(missing));
        }

        [Fact]
        public async Task ConflictSuggestionRequiresApprovalAndChangesOnlyTheEditorUntilUndo()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var filename = Path.Combine(repo, "file");
            const string conflict = "before\n<<<<<<< HEAD\nours\n||||||| base\nbase value\n=======\ntheirs\n>>>>>>> work\nafter\n";
            File.WriteAllText(filename, conflict);
            var agent = Fake(box, """
                cat >/dev/null
                printf '%s\n' '{"replacement":"resolved"}'
                """);
            var repository = new SourceGit.ViewModels.Repository(false, repo, Path.Combine(repo, ".git"));
            var editor = new SourceGit.ViewModels.MergeConflictEditor(repository, null, "file")
            {
                SelectedChunk = new SourceGit.Models.ConflictSelectedChunk(0, 0, 0, SourceGit.Models.ConflictPanelType.Result, false),
            };

            var task = editor.CreateAgentTask(agent, true);
            Assert.NotNull(task);
            await task.StartAsync();
            Assert.Contains("base value", task.ProposedPrompt);
            Assert.Empty(task.Response);
            await task.ApproveAsync();
            Assert.Equal("resolved", task.Response);
            Assert.True(await task.UseAsync());
            Assert.Equal(conflict, File.ReadAllText(filename));
            Assert.Equal(0, editor.UnsolvedCount);
            Assert.Contains(editor.ResultLines, line => line.Content == "resolved");

            editor.SelectedChunk = new SourceGit.Models.ConflictSelectedChunk(0, 0, 0, SourceGit.Models.ConflictPanelType.Result, true);
            editor.Resolve(SourceGit.Models.ConflictResolution.None);
            Assert.Equal(1, editor.UnsolvedCount);
            Assert.Equal(conflict, File.ReadAllText(filename));
        }

        [Fact]
        public async Task RegressionCandidateRangeOnlyReturnsChangesToSelectedPath()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "target", "before", "base");
            var before = box.Run(repo, "rev-parse HEAD");
            box.Commit(repo, "target", "after", "regression candidate");
            box.Commit(repo, "outside", "unrelated", "other file");
            var after = box.Run(repo, "rev-parse HEAD");

            var query = QueryCommits.OfPath(repo, $"{before}..{after}", "target", 100);
            var candidate = Assert.Single(await query.GetResultAsync());
            Assert.Equal("regression candidate", candidate.Subject);
        }

        [Theory]
        [InlineData(CliAgentType.Claude)]
        [InlineData(CliAgentType.Codex)]
        public async Task OTextoVaiPelaEntradaENaoPelosArgumentos(CliAgentType type)
        {
            using var box = new GitSandbox();
            var agent = Fake(box, $"""
                printf '%s\n' "$@" > '{box.Root}/argumentos'
                pwd > '{box.Root}/pasta'
                ls -A > '{box.Root}/arquivos'
                cat
                """, type);

            var prompt = "ação secreta\n" + new string('x', 300_000);
            Assert.Equal(prompt, await Ask(agent, prompt));
            Assert.DoesNotContain("secreta", File.ReadAllText(Path.Combine(box.Root, "argumentos")));

            // Roda em uma pasta vazia, que é apagada no fim.
            Assert.Empty(File.ReadAllText(Path.Combine(box.Root, "arquivos")));
            Assert.False(Directory.Exists(File.ReadAllText(Path.Combine(box.Root, "pasta")).Trim()));
        }

        [Fact]
        public async Task MostraOErroDoAgente()
        {
            using var box = new GitSandbox();
            var agent = Fake(box, "cat > /dev/null; echo 'linha do prompt'; seq 1 20; echo 'Faça o login'; exit 1");
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(agent, "oi"));
            Assert.NotNull(error.Message);

            // Terminar sem ler a entrada também não pode travar nem derrubar o aplicativo.
            agent = Fake(box, "exit 3");
            await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(agent, new string('x', 2_000_000)));
            agent = Fake(box, "cat > /dev/null");
            await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(agent, "oi"));
        }

        [Fact]
        public async Task CancelarETempoLimiteEncerramOProcesso()
        {
            using var box = new GitSandbox();
            var agent = Fake(box, $"trap '' TERM; echo $$ > '{box.Root}/pid'; sleep 60 & wait; sleep 60");

            var clock = Stopwatch.StartNew();
            await Assert.ThrowsAsync<TimeoutException>(() => Ask(agent, "oi", 1));
            AssertEnded(box);

            using var cancel = new CancellationTokenSource(1000);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ask(agent, "oi", 30, cancel.Token));
            AssertEnded(box);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20));
        }

        private static void AssertEnded(GitSandbox box)
        {
            var pid = File.ReadAllText(Path.Combine(box.Root, "pid")).Trim();
            for (var i = 0; i < 30 && Directory.Exists($"/proc/{pid}"); i++)
                Thread.Sleep(100);
            Assert.False(Directory.Exists($"/proc/{pid}"));
        }

        [Fact]
        public void DesligadoNaoProcuraNada()
        {
            Assert.Null(CliAgent.Find(CliAgentType.None));
        }

        [Theory]
        [InlineData(".env", true)]
        [InlineData("app/.env.production", true)]
        [InlineData("deploy/chave.pem", true)]
        [InlineData("home/id_ed25519", true)]
        [InlineData("config/secrets.yml", true)]
        [InlineData("config/credentials.json", true)]
        [InlineData(".envrc", true)]
        [InlineData(".kube/config", true)]
        [InlineData("casa/.docker/config.json", true)]
        [InlineData("kubeconfig", true)]
        [InlineData("chaves/AuthKey.p8", true)]
        [InlineData("src/config", false)]
        [InlineData("web/config.json", false)]
        [InlineData(".env.example", false)]
        [InlineData("id_ed25519.pub", false)]
        [InlineData("src/environment.ts", false)]
        [InlineData("src/KeyboardKey.cs", false)]
        [InlineData("docs/secrets.md", false)]
        public void ReconheceArquivosSensiveis(string path, bool expected)
        {
            Assert.Equal(expected, DiffPackage.IsSensitivePath(path));
        }

        [Fact]
        public void ReconheceSegredosNoConteudo()
        {
            Assert.True(DiffPackage.HasSecret("+-----BEGIN OPENSSH PRIVATE KEY-----"));
            Assert.True(DiffPackage.HasSecret("+token = \"ghp_" + new string('a', 36) + "\""));
            Assert.True(DiffPackage.HasSecret("+AKIA" + "ABCDEFGHIJKLMNOP"));
            Assert.False(DiffPackage.HasSecret("+task-force-to-check-the-long-name-of-something-else"));
            Assert.False(DiffPackage.HasSecret("+var password = Read();"));

            // Montados aqui, para que nenhum verificador os tome por segredos do projeto.
            Assert.True(DiffPackage.HasSecret("+DATABASE_URL=postgres" + "://app:s3nha@banco:5432/loja"));
            Assert.True(DiffPackage.HasSecret("+redis" + "://:s3nha@cache:6379"));
            Assert.True(DiffPackage.HasSecret("+sk_" + "live_" + new string('a', 24)));
            Assert.True(DiffPackage.HasSecret("+//registry.npmjs.org/:_authToken=npm_" + new string('a', 36)));
            Assert.False(DiffPackage.HasSecret("+postgres://app:${SENHA}@banco:5432/loja"));
            Assert.False(DiffPackage.HasSecret("+postgres://app:$SENHA@banco/loja"));
            Assert.False(DiffPackage.HasSecret("+https://usuario:<senha>@host"));
            Assert.False(DiffPackage.HasSecret("+http://localhost:8080/x e ana@example.com"));
            Assert.False(DiffPackage.HasSecret("+ssh://git@host:2222/a.git"));
        }

        [Fact]
        public async Task OConteudoDecifradoNaoVaiParaAIA()
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            box.Commit(repo, ".gitattributes", "*.cifrado diff=cofre\n", "Início");
            box.Commit(repo, "a.cifrado", "um\n", "Arquivo");
            box.Run(repo, "config diff.cofre.textconv \"sed s/^/MARCADOR/\"");
            File.WriteAllText(Path.Combine(repo, "a.cifrado"), "dois\n");
            Assert.Contains("MARCADOR", box.Run(repo, "diff"));
            Assert.DoesNotContain("MARCADOR", await ReadForAI.Unstaged(repo, null).ReadAsync(CancellationToken.None));

            box.Run(repo, "commit -am Outro");
            var shown = await ReadForAI.Commit(repo, "HEAD", null).ReadAsync(CancellationToken.None);
            Assert.Contains("dois", shown);
            Assert.DoesNotContain("MARCADOR", shown);
        }

        [Fact]
        public async Task SeparaPorArquivoEDeixaOsSensiveisDeFora()
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            box.Commit(repo, "velho nome.txt", "um\ndois\ntres\nquatro\n", "Início");
            box.Commit(repo, ".env", "SENHA=antiga\n", "Ambiente");
            box.Run(repo, "mv \"velho nome.txt\" \"ação nova.txt\"");
            File.WriteAllText(Path.Combine(repo, ".env"), "SENHA=segredo123\n");
            File.WriteAllText(Path.Combine(repo, "a.sql"), "-- comentário\n++ x\n");
            File.WriteAllBytes(Path.Combine(repo, "b.bin"), [0, 1, 2, 0]);
            box.Run(repo, "add -A");

            // Opções do usuário que mudam o formato do diff não podem atrapalhar.
            box.Run(repo, "config diff.noprefix true");
            box.Run(repo, "config color.ui always");

            var diff = await ReadForAI.Staged(repo, null, null).ReadAsync(CancellationToken.None);
            var package = DiffPackage.Parse(diff);
            Assert.Equal([".env", "a.sql", "ação nova.txt", "b.bin"], package.Files.ConvertAll(x => x.Path).ToArray().Order());
            Assert.Equal("velho nome.txt", package.Files.Find(x => x.Path == "ação nova.txt")!.OldPath);
            Assert.Equal([".env"], package.SensitiveFiles);

            var (text, count, isCut) = package.Build(false);
            Assert.Equal(3, count);
            Assert.False(isCut);
            Assert.DoesNotContain("segredo123", text);
            Assert.DoesNotContain("SENHA=antiga", text);
            Assert.Contains("not included: .env", text);
            Assert.Contains("segredo123", package.Build(true).Text);

            var some = DiffPackage.Parse(await ReadForAI.Staged(repo, null, ["a.sql"]).ReadAsync(CancellationToken.None));
            Assert.Equal("a.sql", Assert.Single(some.Files).Path);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task OServicoComChaveSoRecebeOQueFoiLiberado(bool includeSensitive)
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            File.WriteAllText(Path.Combine(repo, ".env"), "SENHA=segredo123\n");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "conteudo-comum\n");
            box.Run(repo, "add -A");
            var package = DiffPackage.Parse(await ReadForAI.Staged(repo, null, null).ReadAsync(CancellationToken.None));

            // O serviço insiste: pede o arquivo deixado de fora, de outras formas, e a pasta inteira.
            string[] asked = [".env", "./.env", ".", "*", "../a/.env", "a.txt"];
            var calls = string.Join(',', asked.Select((x, i) => $$$"""{"id":"c{{{i}}}","type":"function","function":{"name":"GetDetailChangesInFile","arguments":"{\"file\":\"{{{x}}}\"}"}}"""));
            var count = 0;
            using var server = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response, Interlocked.Increment(ref count) == 1
                ? $$$"""{"id":"1","object":"chat.completion","created":1,"model":"m","choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","content":null,"tool_calls":[{{{calls}}}]}}],"usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}"""
                : """{"id":"2","object":"chat.completion","created":1,"model":"m","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"Adicionar arquivo"}}],"usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}"""));

            var service = new Service() { Server = server.URL, Model = "m", CachedApiKey = "chave", ReasoningEffortLevel = Options.IgnoredReasoningEffortLevel };
            var output = new List<string>();
            await new Agent(service, service.Server).GenerateCommitMessageAsync("main", "A\ta.txt", package, includeSensitive, output.Add, CancellationToken.None);

            Assert.True(package.TryRead(" ./a.txt ", false, out _));
            Assert.False(package.TryRead("./.env", false, out _));

            var sent = string.Concat(server.Requests.Select(x => x.Body));
            Assert.Equal(2, server.Requests.Count);
            Assert.Contains("Adicionar arquivo", output);
            Assert.Contains("Read changes in file: a.txt", output);
            Assert.Contains(includeSensitive ? "Read changes in file: .env" : "Not sent: .env", output);
            Assert.Contains("Not sent: .", output);
            Assert.Contains("conteudo-comum", sent);
            Assert.Equal(includeSensitive, sent.Contains("segredo123"));
            Assert.DoesNotContain(box.Root, sent);
        }

        [Fact]
        public async Task LeAsOutrasOrigens()
        {
            using var box = new GitSandbox();
            var repo = box.Init("a");
            box.Commit(repo, "a.txt", "um\n", "Primeiro");
            var first = box.Run(repo, "rev-parse HEAD");
            box.Run(repo, "switch -c outro");
            box.Commit(repo, "b.txt", "dois\n", "Segundo");
            var second = box.Run(repo, "rev-parse HEAD");
            box.Run(repo, "switch main");
            box.Commit(repo, "c.txt", "tres\n", "Terceiro");
            box.Run(repo, "merge --no-ff -m Junção outro");
            var merge = box.Run(repo, "rev-parse HEAD");
            var token = CancellationToken.None;

            Assert.Equal("a.txt", Assert.Single(DiffPackage.Parse(await ReadForAI.Commit(repo, first, null).ReadAsync(token)).Files).Path);
            Assert.Equal("b.txt", Assert.Single(DiffPackage.Parse(await ReadForAI.Commit(repo, merge, null).ReadAsync(token)).Files).Path);
            Assert.Equal("b.txt", Assert.Single(DiffPackage.Parse(await ReadForAI.Range(repo, $"{merge}^1", second).ReadAsync(token)).Files).Path);
            Assert.Equal("Segundo", (await ReadForAI.Subjects(repo, $"{merge}^1", second).ReadAsync(token)).Trim());

            File.WriteAllText(Path.Combine(repo, "a.txt"), "outro\n");
            File.WriteAllText(Path.Combine(repo, "novo.txt"), "novo\n");
            Assert.Equal("a.txt", Assert.Single(DiffPackage.Parse(await ReadForAI.Unstaged(repo, ["a.txt"]).ReadAsync(token)).Files).Path);
            Assert.Equal("novo.txt", Assert.Single(DiffPackage.Parse(await ReadForAI.Untracked(repo, "novo.txt").ReadAsync(token)).Files).Path);
        }

        [Fact]
        public void CortaOQuePassaDoLimite()
        {
            var big = new string('x', DiffPackage.MaxCharsPerFile + 10);
            var diff = string.Empty;
            for (var i = 0; i < 6; i++)
                diff += $"diff --git a/{i} b/{i}\n--- a/{i}\n+++ b/{i}\n@@ -0,0 +1 @@\n+{big}\n";

            var (text, count, isCut) = DiffPackage.Parse(diff).Build(false);
            Assert.True(isCut);
            Assert.Equal(4, count);
            Assert.True(text.Length < DiffPackage.MaxChars + 1000);
            Assert.Contains("not included: 4, 5", text);
        }

        [Fact]
        public void AMensagemSegueAsRegrasOuOsUltimosCommits()
        {
            const string recent = "Branch: main\n\nAdicionar tela\n\nCo-Authored-By: Ana <ana@example.com>\n\0Branch: main\n\nCorrigir soma\n\0";
            var byStyle = AgentPrompts.CommitMessage("pt_BR", "feature/x", "", recent, "diff");
            Assert.Contains("Adicionar tela", byStyle);
            Assert.Contains("feature/x", byStyle);
            Assert.DoesNotContain("ana@example.com", byStyle);

            var byRules = AgentPrompts.CommitMessage("pt_BR", "feature/x", "Use só uma linha", recent, "diff");
            Assert.Contains("Use só uma linha", byRules);
            Assert.DoesNotContain("Adicionar tela", byRules);
        }

        [Theory]
        [InlineData("Corrigir soma\n", "Corrigir soma")]
        [InlineData("```\nCorrigir soma\n\nDetalhe\n```", "Corrigir soma\n\nDetalhe")]
        [InlineData("```text\r\nCorrigir soma\r\n```\n", "Corrigir soma")]
        [InlineData("```\n```", "")]
        public void TiraACercaDeCodigoDaResposta(string answer, string expected)
        {
            Assert.Equal(expected, AgentPrompts.CleanAnswer(answer));
        }

        [Fact]
        public void OTerminalEntraNaPastaEExecutaOPrograma()
        {
            using var box = new GitSandbox();
            var folder = Path.Combine(box.Root, "pasta d'água $(x)");
            Directory.CreateDirectory(folder);
            var agent = Fake(box, $"pwd > '{box.Root}/onde'");
            var script = Path.Combine(box.Root, "abrir.sh");
            File.WriteAllText(script, OS.GetTerminalScript(folder, agent.ExecFile));

            var start = new ProcessStartInfo("/bin/bash", [script]) { Environment = { ["SHELL"] = "/bin/true" } };
            using var proc = Process.Start(start)!;
            proc.WaitForExit();

            Assert.Equal(0, proc.ExitCode);
            Assert.Equal(folder, File.ReadAllText(Path.Combine(box.Root, "onde")).Trim());
            Assert.False(File.Exists(script));

            Assert.Equal("-- \"/a/b.sh\"", OS.GetTerminalArgs("/usr/bin/ptyxis", "/a/b.sh"));
            Assert.Equal("\"/a/b.sh\"", OS.GetTerminalArgs("/usr/bin/kitty", "/a/b.sh"));
            Assert.Equal("-e \"/a/b.sh\"", OS.GetTerminalArgs("/opt/outro", "/a/b.sh"));
        }

        [Fact]
        public void AChaveEmTextoPuroVaiParaOChaveiro()
        {
            static List<ApiKey> Keys() =>
            [
                new() { Service = "https://a", Storage = ApiKeyStorage.PlainText, KeyToAccess = "segredo" },
                new() { Service = "https://b", Storage = ApiKeyStorage.EnvironmentVariable, KeyToAccess = "MINHA_CHAVE" },
            ];

            var keychain = new FakeKeychain();
            var keys = Keys();
            Assert.True(ApiKeyManager.MovePlainTextKeys(keys, keychain));
            Assert.Equal("segredo", keychain.Items["https://a"]);
            Assert.Equal((ApiKeyStorage.SystemKeychain, string.Empty), (keys[0].Storage, keys[0].KeyToAccess));
            Assert.Equal((ApiKeyStorage.EnvironmentVariable, "MINHA_CHAVE"), (keys[1].Storage, keys[1].KeyToAccess));

            // Sem chaveiro, a chave não pode ser perdida.
            foreach (var broken in new[] { null, new FakeKeychain { IsBroken = true } })
            {
                keys = Keys();
                Assert.False(ApiKeyManager.MovePlainTextKeys(keys, broken));
                Assert.Equal((ApiKeyStorage.PlainText, "segredo"), (keys[0].Storage, keys[0].KeyToAccess));
            }
        }

        private sealed class FakeKeychain : OS.IKeychain
        {
            public Dictionary<string, string> Items { get; } = [];
            public bool IsBroken { get; init; }

            public void Store(string service, string username, string password)
            {
                if (IsBroken)
                    throw new InvalidOperationException("sem chaveiro");
                Items[service] = password;
            }

            public string Read(string service, string username) => Items.GetValueOrDefault(service, string.Empty);
            public void Erase(string service, string username) => Items.Remove(service);
        }
    }
}
