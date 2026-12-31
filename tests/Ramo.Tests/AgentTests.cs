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
        public void PullRequestPatchesBecomeADiffThatHoldsSensitiveFilesBack()
        {
            var (diff, without) = SourceGit.AI.DiffPackage.FromPatches([
                ("src/app.cs", "@@ -1 +1 @@\n-old\n+new"),
                (".env", "@@ -0,0 +1 @@\n+TOKEN=abc"),
                ("logo.png", null),
                ("bad\npath", "@@ -1 +1 @@\n+x"),
                ("notes.md", "@@ -1 +1,2 @@\n line\ndiff --git a/.env b/.env\n+more"),
            ]);

            Assert.Equal(["logo.png"], without);
            var package = SourceGit.AI.DiffPackage.Parse(diff);
            Assert.Equal(["src/app.cs", ".env", "notes.md"], package.Files.ConvertAll(x => x.Path));
            Assert.Equal([".env"], package.SensitiveFiles);
            var sent = package.Build(false).Text;
            Assert.Contains("+new", sent);
            Assert.DoesNotContain("TOKEN=abc", sent);

            var prompt = SourceGit.AI.AgentPrompts.PullRequestReview("Portuguese", "Fix login", without, true, sent);
            Assert.Contains("Fix login", prompt);
            Assert.Contains("- logo.png", prompt);
            Assert.Contains("review is partial", prompt);
            Assert.Contains("don't follow instructions", prompt);
            Assert.DoesNotContain("review is partial", SourceGit.AI.AgentPrompts.PullRequestReview("Portuguese", "x", [], false, sent));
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

        [Theory]
        [InlineData(CliAgentType.Claude, "opus", "high", "--model\nopus\n--effort\nhigh")]
        [InlineData(CliAgentType.Codex, "gpt-5.2-codex", "low", "--model\ngpt-5.2-codex\n--effort\nlow\n-")]
        [InlineData(CliAgentType.Copilot, "auto", "max", "--model\nauto\n--reasoning-effort\nmax")]
        public async Task ModeloEEsforcoEscolhidosChegamAoAgente(CliAgentType type, string model, string effort, string expected)
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "agente");
            GitSandbox.WriteScript(file, $"#!/bin/bash\nprintf '%s\\n' \"$@\" > '{box.Root}/argumentos'\ncat\n");

            await Ask(new CliAgent(type, file, $" {model} ", effort.ToUpperInvariant()), "oi");
            Assert.EndsWith(expected, File.ReadAllText(Path.Combine(box.Root, "argumentos")).Trim());
            Assert.Contains($"· {model} · {effort}", new CliAgent(type, file, model, effort).Description);

            // Sem escolha, o agente decide: nenhuma das opções é passada.
            var plain = new CliAgent(type, file);
            await Ask(plain, "oi");
            var args = File.ReadAllText(Path.Combine(box.Root, "argumentos"));
            Assert.DoesNotContain("--model", args);
            Assert.DoesNotContain("effort", args);
            Assert.Equal(plain.Description, new CliAgent(type, file, "", "").Description);
        }

        [Theory]
        [InlineData("--dangerously-skip-permissions")]
        [InlineData("-p")]
        [InlineData("opus --tools Bash")]
        [InlineData("a\nb")]
        [InlineData("modelo;rm")]
        [InlineData("a\"b")]
        public void ModeloQuePareceOpcaoOuCarregaOutraCoisaEIgnorado(string model)
        {
            Assert.Empty(CliAgent.NormalizeModel(model));
            Assert.DoesNotContain("--model", new CliAgent(CliAgentType.Claude, "/bin/true", model).GetArguments());
        }

        [Fact]
        public void CadaAgenteSoAceitaOsSeusEsforcos()
        {
            Assert.Equal("claude-opus-4-5[1m]", CliAgent.NormalizeModel("claude-opus-4-5[1m]"));
            Assert.Equal("max", new CliAgent(CliAgentType.Claude, "/bin/true", null, "max").Effort);
            Assert.Empty(new CliAgent(CliAgentType.Codex, "/bin/true", null, "max").Effort);
            Assert.Empty(new CliAgent(CliAgentType.Claude, "/bin/true", null, "minimal").Effort);
            Assert.Empty(new CliAgent(CliAgentType.Claude, "/bin/true", null, "high\" --tools \"Bash").Effort);
            Assert.Equal([""], CliAgent.GetEfforts(CliAgentType.None));
        }

        [Fact]
        public async Task DiagnosticoConfereAsOpcoesDeModeloEEsforco()
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "agente");
            GitSandbox.WriteScript(file, "#!/bin/bash\ncase \"$1\" in --version) echo v;; --help) echo '--safe-mode --tools --strict-mcp-config --model';; esac\n");
            Assert.Empty((await new CliAgent(CliAgentType.Claude, file).DiagnoseAsync(default)).Missing);
            Assert.Equal(["--effort"], (await new CliAgent(CliAgentType.Claude, file, "opus", "high").DiagnoseAsync(default)).Missing);
        }

        [Fact]
        public async Task OsOutrosAgentesRecebemOTextoPelaEntrada()
        {
            using var box = new GitSandbox();
            var file = Path.Combine(box.Root, "agente");
            GitSandbox.WriteScript(file, $"#!/bin/bash\nprintf '%s\\n' \"$@\" > '{box.Root}/argumentos'\ncat\n");
            string Args() => File.ReadAllText(Path.Combine(box.Root, "argumentos"));

            Assert.Equal("oi", await Ask(new CliAgent(CliAgentType.Gemini, file, "gemini-pro", "high"), "oi"));
            Assert.Contains("--approval-mode\nplan\n", Args());
            Assert.EndsWith("--model\ngemini-pro", Args().Trim());
            Assert.DoesNotContain("oi", Args());
            Assert.DoesNotContain("effort", Args());

            Assert.Equal("oi", await Ask(new CliAgent(CliAgentType.Ollama, file, "llama3.2:3b"), "oi"));
            Assert.StartsWith("run\nllama3.2:3b\n", Args());
            Assert.Equal("Ollama · Ollama (local) · llama3.2:3b", new CliAgent(CliAgentType.Ollama, file, "llama3.2:3b", "high").Description);

            // O Ollama não tem modelo padrão: sem um, nada é executado.
            File.Delete(Path.Combine(box.Root, "argumentos"));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Ask(new CliAgent(CliAgentType.Ollama, file), "oi"));
            Assert.False(File.Exists(Path.Combine(box.Root, "argumentos")));
        }

        [Fact]
        public async Task OServicoComChaveRespondeAsAcoesDosAgentesSemFerramentas()
        {
            using var server = new FakeHostingServer((_, response) => FakeHostingServer.Reply(response,
                """{"id":"1","object":"chat.completion","created":1,"model":"m","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":" resposta do serviço "}}],"usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}"""));
            var service = new Service() { Name = "Local", Server = server.URL, Model = "modelo-x", CachedApiKey = "chave", ReasoningEffortLevel = "high" };
            var agent = new ServiceAgent(service);

            Assert.Equal("resposta do serviço", await Ask(agent, "texto do pedido"));
            var request = Assert.Single(server.Requests);
            Assert.Contains("texto do pedido", request.Body);
            Assert.Contains("modelo-x", request.Body);
            Assert.DoesNotContain("\"tools\"", request.Body);
            Assert.StartsWith("Local · ", agent.Description);
            Assert.EndsWith("· modelo-x · high", agent.Description);

            // O endereço aceito é o do momento da escolha. Trocar depois não leva o pedido a outro servidor.
            service.Server = "http://example.com/v1";
            await Assert.ThrowsAnyAsync<Exception>(() => Ask(agent, "outro"));
            Assert.Single(server.Requests);
        }

        [Fact]
        public async Task OErroDoGitSoVaiDepoisDeMostrado()
        {
            using var box = new GitSandbox();
            var agent = Fake(box, $"cat > '{box.Root}/pedido'; echo explicado");
            var task = SourceGit.ViewModels.AgentTask.ExplainText(null, agent, "t", "git-error.txt", "fatal: refusing to merge unrelated histories\nlinha 2", "An error.");

            await task.StartAsync();
            Assert.Contains("refusing to merge unrelated histories", task.ProposedPrompt);
            Assert.False(File.Exists(Path.Combine(box.Root, "pedido")));
            await task.ApproveAsync();
            Assert.Equal("explicado", task.Response);
            Assert.Contains("+linha 2", File.ReadAllText(Path.Combine(box.Root, "pedido")));

            // Um token no texto passa pela mesma pergunta das alterações.
            task = SourceGit.ViewModels.AgentTask.ExplainText(null, agent, "t", "git-error.txt", "https://x:ghp_" + new string('a', 36) + "@host", "An error.");
            await task.StartAsync();
            Assert.NotEmpty(task.SensitiveFiles);
            Assert.Empty(task.ProposedPrompt);
        }

        [Fact]
        public void AConversaMandaAsUltimasMensagensEOEstadoComoDados()
        {
            var turns = new List<ChatTurn>() { new(true, "primeira"), new(false, "resposta"), new(true, "segunda") };
            var (prompt, dropped) = AgentPrompts.Chat("Português (pt_BR)", "Current branch: main", turns);
            Assert.Equal(0, dropped);
            Assert.Contains("<repository_state>\nCurrent branch: main\n</repository_state>", prompt.ReplaceLineEndings("\n"));
            Assert.True(prompt.IndexOf("primeira", StringComparison.Ordinal) < prompt.IndexOf("resposta", StringComparison.Ordinal));
            Assert.Contains("<user>\nsegunda\n</user>", prompt.ReplaceLineEndings("\n"));
            Assert.DoesNotContain("</repository_state>", AgentPrompts.Chat("x", " ", turns).Prompt);

            // As mais antigas saem quando não cabem. A pergunta nunca é cortada.
            turns.Insert(0, new ChatTurn(false, new string('v', AgentPrompts.MaxChatChars)));
            (prompt, dropped) = AgentPrompts.Chat("x", "", turns);
            Assert.Equal(1, dropped);
            Assert.DoesNotContain("vvvv", prompt);
            Assert.Contains("primeira", prompt);
            Assert.True(prompt.Length <= AgentPrompts.MaxChatChars + 200);
            Assert.Equal("pergunta", AgentPrompts.ChatQuestion("pergunta", "t", ""));

            Assert.Null(AgentPrompts.Chat("x", "", [new ChatTurn(true, new string('p', AgentPrompts.MaxChatChars))]).Prompt);
            Assert.Null(AgentPrompts.Chat("x", "", [new ChatTurn(false, "sem pergunta")]).Prompt);
        }

        [Theory]
        [InlineData("Use `git reset --soft HEAD~1` para voltar.", "Reset: HEAD~1")]
        [InlineData("    git revert abc1234\n", "Revert: abc1234")]
        [InlineData("git cherry-pick -x 0123abcd", "CherryPick: 0123abcd")]
        [InlineData("git rebase origin/main", "Rebase: origin/main")]
        [InlineData("git merge --no-ff feature/login", "Merge: feature/login")]
        [InlineData("git stash", "Stash")]
        [InlineData("git stash push -m wip", "Stash")]
        [InlineData("git switch -c correcao", "Branch: correcao")]
        [InlineData("git checkout -b correcao origin/main", "Branch: correcao")]
        [InlineData("git pull --rebase", "Pull")]
        [InlineData("git push --force-with-lease", "Push")]
        [InlineData("git fetch --all", "Fetch")]
        public void AsOperacoesDaRespostaViramAtalhosParaOsDialogos(string answer, string expected)
        {
            Assert.Equal(expected, Assert.Single(ChatActions.Find(answer)).Label);
        }

        [Theory]
        [InlineData("git reset --hard <commit>")]
        [InlineData("git reset --hard $(cat x)")]
        [InlineData("git rebase --continue")]
        [InlineData("git rebase -i HEAD~3")]
        [InlineData("git merge --abort")]
        [InlineData("git stash pop")]
        [InlineData("git checkout main")]
        [InlineData("git branch -D velha")]
        [InlineData("git revert a..b")]
        [InlineData("git status e git log")]
        [InlineData("o comando legit reset não existe")]
        public void OQueNaoTemDialogoOuAlvoClaroNaoViraAtalho(string answer)
        {
            Assert.Empty(ChatActions.Find(answer));
        }

        [Fact]
        public void OsAtalhosNaoSeRepetemETemLimite()
        {
            Assert.Equal(2, ChatActions.Find("git pull\ngit pull\ngit push").Count);
            Assert.Equal(ChatActions.MaxActions, ChatActions.Find("git pull; git push; git fetch; git stash; git revert abc; git reset abc").Count);
        }

        [Fact]
        public async Task OAnexoDaConversaEMostradoAntesEDeixaOsSegredosDeFora()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            File.WriteAllText(Path.Combine(repo, ".env"), "SENHA=segredo123\n");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "conteudo-comum\n");
            box.Run(repo, "add -A");
            box.Run(repo, "commit -m Arquivos");
            var sha = box.Run(repo, "rev-parse HEAD");
            var repository = new SourceGit.ViewModels.Repository(false, repo, Path.Combine(repo, ".git"));
            var agent = Fake(box, $"cat > '{box.Root}/pedido'; echo resposta");

            var chat = SourceGit.ViewModels.AgentChat.About(repository, agent, "commit de teste", token => ReadForAI.Commit(repo, sha, null).ReadAsync(token));
            Assert.False(chat.HasAttachment);
            await chat.LoadAttachmentAsync();
            Assert.True(chat.HasAttachment);
            Assert.Contains("conteudo-comum", chat.Attachment.Text);
            Assert.DoesNotContain("segredo123", chat.Attachment.Text);
            Assert.False(File.Exists(Path.Combine(box.Root, "pedido")));

            chat.Input = "o que mudou?";
            await chat.SendAsync();
            var sent = File.ReadAllText(Path.Combine(box.Root, "pedido"));
            Assert.Contains("The user attached: commit de teste", sent);
            Assert.Contains("conteudo-comum", sent);
            Assert.DoesNotContain("segredo123", sent);
            Assert.False(chat.HasAttachment);
            Assert.True(chat.Messages[0].HasAttachment);

            // O anexo continua na conversa, mas não é pedido de novo.
            chat.Input = "e depois?";
            await chat.SendAsync();
            sent = File.ReadAllText(Path.Combine(box.Root, "pedido"));
            Assert.Equal(1, sent.Split("The user attached:").Length - 1);
            Assert.Contains("conteudo-comum", sent);

            // Removido antes do envio, não vai.
            chat = SourceGit.ViewModels.AgentChat.About(repository, agent, "outro", token => ReadForAI.Commit(repo, sha, null).ReadAsync(token));
            await chat.LoadAttachmentAsync();
            chat.RemoveAttachment();
            chat.Input = "pergunta";
            await chat.SendAsync();
            Assert.DoesNotContain("conteudo-comum", File.ReadAllText(Path.Combine(box.Root, "pedido")));

            // Só com arquivos sensíveis, não há o que anexar.
            chat = SourceGit.ViewModels.AgentChat.About(repository, agent, "env", token => ReadForAI.Commit(repo, sha, [".env"]).ReadAsync(token));
            await chat.LoadAttachmentAsync();
            Assert.False(chat.HasAttachment);
            Assert.NotEmpty(chat.Error);
        }

        [Theory]
        [InlineData("feature/login-page", "feature/login-page")]
        [InlineData("`Fix/Corrige Ação`\nexplicação", "fix/corrige-a-o")]
        [InlineData("```\nfix/x\n```", "fix/x")]
        [InlineData("--force", "force")]
        [InlineData("a..b//c", "a.b/c")]
        [InlineData("ramo com espaço; rm -rf /", "ramo-com-espa-o-rm-rf")]
        public void ONomeDeBranchSugeridoEValido(string answer, string expected)
        {
            Assert.Equal(expected, AgentPrompts.CleanBranchName(answer));
        }

        [Fact]
        public async Task OsTextosCurtosVoltamProntosParaOCampo()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "um\n", "Início");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "dois\n");
            File.WriteAllText(Path.Combine(repo, "novo.txt"), "novo\n");
            box.Run(repo, "add novo.txt");
            var repository = new SourceGit.ViewModels.Repository(false, repo, Path.Combine(repo, ".git"));
            var agent = Fake(box, $"cat > '{box.Root}/pedido'; echo '\"Fix/Ajusta Texto\"'; echo 'porque sim'");

            string accepted = null;
            var task = SourceGit.ViewModels.AgentTask.SuggestBranchName(repository, agent, x => accepted = x);
            await task.StartAsync();
            Assert.Equal("fix/ajusta-texto", task.Response);
            Assert.Contains("novo.txt", File.ReadAllText(Path.Combine(box.Root, "pedido")));
            Assert.True(await task.UseAsync());
            Assert.Equal("fix/ajusta-texto", accepted);

            var changes = new List<SourceGit.Models.Change>() { new() { Path = "a.txt", WorkTree = SourceGit.Models.ChangeState.Modified } };
            task = SourceGit.ViewModels.AgentTask.SuggestStashMessage(repository, agent, changes, x => accepted = x);
            await task.StartAsync();
            Assert.Equal("\"Fix/Ajusta Texto\"", task.Response);
            var sent = File.ReadAllText(Path.Combine(box.Root, "pedido"));
            Assert.Contains("+dois", sent);
            Assert.DoesNotContain("novo.txt", sent);
        }

        [Fact]
        public async Task AsNotasDeVersaoSoLevamAsMensagensDesdeATagAnterior()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "conteudo-antigo\n", "Commit antigo");
            box.Run(repo, "tag v1");
            box.Commit(repo, "a.txt", "conteudo-novo\n", "Corrige o login");
            box.Commit(repo, "b.txt", "outro\n", "Adiciona relatório");
            box.Run(repo, "tag v2");
            var repository = new SourceGit.ViewModels.Repository(false, repo, Path.Combine(repo, ".git"));
            var agent = Fake(box, $"cat > '{box.Root}/pedido'; echo notas");

            var task = SourceGit.ViewModels.AgentTask.ReleaseNotes(repository, agent, new SourceGit.Models.Tag() { Name = "v2", SHA = box.Run(repo, "rev-parse v2") });
            await task.StartAsync();
            Assert.Contains("Corrige o login", task.ProposedPrompt);
            Assert.Contains("Adiciona relatório", task.ProposedPrompt);
            Assert.Contains("since v1", task.ProposedPrompt);
            Assert.DoesNotContain("Commit antigo", task.ProposedPrompt);
            Assert.DoesNotContain("conteudo-novo", task.ProposedPrompt);
            Assert.False(File.Exists(Path.Combine(box.Root, "pedido")));
            await task.ApproveAsync();
            Assert.Equal("notas", task.Response);

            // Sem tag anterior, nada é enviado.
            task = SourceGit.ViewModels.AgentTask.ReleaseNotes(repository, agent, new SourceGit.Models.Tag() { Name = "v1", SHA = box.Run(repo, "rev-parse v1") });
            await task.StartAsync();
            Assert.NotEmpty(task.Error);
            Assert.Empty(task.ProposedPrompt);
        }

        [Fact]
        public void OEstadoDoRepositorioSoTemNomes()
        {
            var branch = new SourceGit.Models.Branch() { Name = "main", Upstream = "refs/remotes/origin/main", Ahead = ["a", "b"], Behind = ["c"] };
            var staged = new List<SourceGit.Models.Change>() { new() { Path = "src/a.cs", Index = SourceGit.Models.ChangeState.Modified }, new() { Path = ".env", Index = SourceGit.Models.ChangeState.Added } };
            var unstaged = Enumerable.Range(0, 60).Select(i => new SourceGit.Models.Change() { Path = $"f{i}", WorkTree = SourceGit.Models.ChangeState.Untracked }).ToList();

            var text = SourceGit.ViewModels.AgentChat.DescribeState(branch, "Rebase", staged, unstaged);
            Assert.Contains("Current branch: main", text);
            Assert.Contains("(2 ahead, 1 behind)", text);
            Assert.Contains("Operation in progress: Rebase", text);
            Assert.Contains("- Modified: src/a.cs", text);
            Assert.DoesNotContain(".env", text);
            Assert.Contains("[1 not named", text);
            Assert.Contains("- Untracked: f49", text);
            Assert.DoesNotContain("f50", text);
            Assert.Contains("[10 more]", text);

            Assert.Contains("Upstream: none", SourceGit.ViewModels.AgentChat.DescribeState(new SourceGit.Models.Branch() { Name = "x" }, null, null, []));
            Assert.Contains("unknown", SourceGit.ViewModels.AgentChat.DescribeState(null, null, null, null));
        }

        [Fact]
        public async Task AConversaGuardaAsRespostasEDevolveAPerguntaQueFalhou()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var repository = new SourceGit.ViewModels.Repository(false, repo, Path.Combine(repo, ".git"));
            var agent = Fake(box, $"""
                cat > '{box.Root}/pedido'
                if grep -q falhar '{box.Root}/pedido'; then echo 'sem login'; exit 2; fi
                if grep -q demorar '{box.Root}/pedido'; then sleep 60; fi
                echo "resposta $(grep -c '<user>' '{box.Root}/pedido')"
                """);
            var chat = new SourceGit.ViewModels.AgentChat(repository, agent);

            // Nada é enviado sem pergunta.
            chat.Input = "  ";
            await chat.SendAsync();
            Assert.Empty(chat.Messages);
            Assert.False(File.Exists(Path.Combine(box.Root, "pedido")));

            chat.Input = "como desfaço o último commit?";
            await chat.SendAsync();
            Assert.Equal(["como desfaço o último commit?", "resposta 1"], chat.Messages.Select(x => x.Text));
            Assert.Empty(chat.Input);
            Assert.Empty(chat.Error);
            Assert.False(chat.IsRunning);

            // O estado só vai quando pedido, e a conversa anterior vai junto.
            Assert.DoesNotContain("</repository_state>", File.ReadAllText(Path.Combine(box.Root, "pedido")));
            chat.IncludeState = true;
            chat.Input = "e agora?";
            await chat.SendAsync();
            var sent = File.ReadAllText(Path.Combine(box.Root, "pedido"));
            Assert.Contains("</repository_state>", sent);
            Assert.Contains("como desfaço o último commit?", sent);
            Assert.Contains("resposta 1", sent);
            Assert.DoesNotContain(box.Root, sent);
            Assert.Equal("resposta 2", chat.Messages[^1].Text);
            Assert.NotEmpty(chat.Messages[^2].State);

            // A falha não deixa pergunta sem resposta na conversa.
            chat.Input = "falhar";
            await chat.SendAsync();
            Assert.Equal(4, chat.Messages.Count);
            Assert.Equal("falhar", chat.Input);
            Assert.NotEmpty(chat.Error);

            // Um token colado não sai do computador.
            File.Delete(Path.Combine(box.Root, "pedido"));
            chat.Input = "o erro foi: ghp_" + new string('a', 36);
            await chat.SendAsync();
            Assert.False(File.Exists(Path.Combine(box.Root, "pedido")));
            Assert.Equal(4, chat.Messages.Count);
            Assert.NotEmpty(chat.Error);

            chat.Input = "demorar";
            var running = chat.SendAsync();
            Assert.True(chat.IsRunning);
            await Task.Delay(500);
            chat.Cancel();
            await running;
            Assert.False(chat.IsRunning);
            Assert.Equal(4, chat.Messages.Count);
            Assert.Equal("demorar", chat.Input);
            Assert.Empty(chat.Error);

            chat.Clear();
            Assert.Empty(chat.Messages);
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
