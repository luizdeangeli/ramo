using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using SourceGit.Commands;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class DiscardTests
    {
        private static string TrashFiles => Path.Combine(GitSandbox.DataHome, "Trash", "files");

        [Fact]
        public async Task ArquivoNovoVaiParaALixeira()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var name = $"novo {Guid.NewGuid():N}.txt";
            Directory.CreateDirectory(Path.Combine(repo, "pasta", "sub"));
            File.WriteAllText(Path.Combine(repo, "pasta", "sub", name), "conteúdo");

            var rs = await ChangesAsync(repo, await Changes(repo), null);

            Assert.True(rs.IsSuccess);
            Assert.Equal(1, rs.Trashed);
            Assert.False(Directory.Exists(Path.Combine(repo, "pasta")));
            Assert.Equal("conteúdo", File.ReadAllText(Path.Combine(TrashFiles, name)));

            var info = File.ReadAllLines(Path.Combine(GitSandbox.DataHome, "Trash", "info", $"{name}.trashinfo"));
            Assert.Equal("[Trash Info]", info[0]);
            Assert.Equal(Path.Combine(repo, "pasta", "sub", name), Uri.UnescapeDataString(info[1]["Path=".Length..]));
            Assert.DoesNotContain(' ', info[1]);
        }

        [Fact]
        public async Task NomesRepetidosNaoSeSobrepoemNaLixeira()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var id = Guid.NewGuid().ToString("N");
            foreach (var content in new[] { "um", "dois" })
            {
                File.WriteAllText(Path.Combine(repo, $"{id}.txt"), content);
                Assert.True((await ChangesAsync(repo, await Changes(repo), null)).IsSuccess);
            }

            Assert.Equal(["dois", "um"], Directory.GetFiles(TrashFiles, $"{id}*").Select(File.ReadAllText).Order());
        }

        [Fact]
        public async Task LinkEApagadoSemTocarNoDestino()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var outside = Directory.CreateDirectory(Path.Combine(box.Root, "fora")).FullName;
            File.WriteAllText(Path.Combine(outside, "a.txt"), "externo");
            File.CreateSymbolicLink(Path.Combine(repo, "link"), outside);
            File.CreateSymbolicLink(Path.Combine(repo, "quebrado"), "/nao/existe");

            var rs = await ChangesAsync(repo, await Changes(repo), null);

            Assert.True(rs.IsSuccess);
            Assert.Equal(2, rs.Trashed);
            Assert.Empty(await Changes(repo));
            Assert.Equal("externo", File.ReadAllText(Path.Combine(outside, "a.txt")));
        }

        [Fact]
        public async Task RepositorioInternoImpedeTudo()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "alterado");
            File.WriteAllText(Path.Combine(repo, "0-novo.txt"), "novo");
            var nested = box.Init("repo/interno");
            box.Commit(nested, "b.txt", "b", "interno");

            var changes = await Changes(repo);
            Assert.Equal(3, changes.Count);
            var rs = await ChangesAsync(repo, changes, null);
            Assert.Equal(DiscardStatus.NestedRepository, rs.Status);

            rs = await Discard.RemoveAsync(repo, changes, null);
            Assert.Equal(DiscardStatus.NestedRepository, rs.Status);

            Assert.Equal("alterado", File.ReadAllText(Path.Combine(repo, "a.txt")));
            Assert.True(File.Exists(Path.Combine(repo, "0-novo.txt")));
            Assert.True(File.Exists(Path.Combine(nested, "b.txt")));
        }

        [Fact]
        public async Task DescartarTudoMantemORepositorioInterno()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "alterado");
            File.WriteAllText(Path.Combine(repo, "novo.txt"), "novo");
            File.WriteAllText(Path.Combine(repo, "x.log"), "ignorado");
            var nested = box.Init("repo/interno");
            box.Commit(nested, "b.txt", "b", "interno");

            var rs = await AllAsync(repo, true, true, false, null);

            Assert.True(rs.IsSuccess);
            Assert.Equal(["interno/"], rs.Kept);
            Assert.Equal("original", File.ReadAllText(Path.Combine(repo, "a.txt")));
            Assert.False(File.Exists(Path.Combine(repo, "novo.txt")));
            Assert.True(File.Exists(Path.Combine(repo, "x.log")));
            Assert.True(File.Exists(Path.Combine(nested, "b.txt")));
        }

        [Fact]
        public async Task IgnoradosSoSaemQuandoPedido()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.WriteAllText(Path.Combine(repo, "novo.txt"), "novo");
            File.WriteAllText(Path.Combine(repo, "x.log"), "ignorado");

            Assert.True((await AllAsync(repo, false, false, true, null)).IsSuccess);
            Assert.False(File.Exists(Path.Combine(repo, "x.log")));
            Assert.True(File.Exists(Path.Combine(repo, "novo.txt")));
        }

        [Fact]
        public async Task ArquivoSoNoStageVaiParaALixeira()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var name = $"{Guid.NewGuid():N}.txt";
            File.WriteAllText(Path.Combine(repo, name), "nunca teve commit");
            box.Run(repo, "add -A");

            Assert.True((await AllAsync(repo, true, false, false, null)).IsSuccess);
            Assert.Empty(await Changes(repo));
            Assert.Equal("nunca teve commit", File.ReadAllText(Path.Combine(TrashFiles, name)));
        }

        [Fact]
        public async Task EstadoDiferenteDaPreviaImpedeTudo()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "alterado");
            File.WriteAllText(Path.Combine(repo, "z.txt"), "novo");
            var preview = await Changes(repo);
            box.Run(repo, "add z.txt");

            var rs = await ChangesAsync(repo, preview, null);

            Assert.Equal(DiscardStatus.Outdated, rs.Status);
            Assert.Equal("z.txt", rs.Path);
            Assert.Equal("alterado", File.ReadAllText(Path.Combine(repo, "a.txt")));
            Assert.Equal("novo", File.ReadAllText(Path.Combine(repo, "z.txt")));
        }

        [Fact]
        public async Task SemLixeiraNadaEApagado()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "alterado");
            File.WriteAllText(Path.Combine(repo, "novo.txt"), "novo");
            var changes = await Changes(repo);

            // Um arquivo no lugar da pasta. Só os testes desta classe usam a lixeira, e eles não rodam em paralelo.
            var file = Path.Combine(box.Root, "arquivo");
            File.WriteAllText(file, "");
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", file);
            try
            {
                Assert.Equal(DiscardStatus.TrashFailed, (await ChangesAsync(repo, changes, null)).Status);
                Assert.Equal(DiscardStatus.TrashFailed, (await AllAsync(repo, true, true, false, null)).Status);
                Assert.Equal(DiscardStatus.TrashFailed, (await Discard.RemoveAsync(repo, changes, null)).Status);
            }
            finally
            {
                Environment.SetEnvironmentVariable("XDG_DATA_HOME", GitSandbox.DataHome);
            }

            Assert.Equal("alterado", File.ReadAllText(Path.Combine(repo, "a.txt")));
            Assert.Equal("novo", File.ReadAllText(Path.Combine(repo, "novo.txt")));
        }

        [Fact]
        public async Task RemoverGuardaAVersaoAlteradaNaLixeira()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var name = $"{Guid.NewGuid():N}.txt";
            box.Commit(repo, name, "original", "inicial");
            File.WriteAllText(Path.Combine(repo, name), "alterado");

            Assert.True((await Discard.RemoveAsync(repo, await Changes(repo), null)).IsSuccess, string.Join('\n', box.Errors));
            Assert.Equal($"D  {name}", box.Run(repo, "status --porcelain"));
            Assert.Equal("alterado", File.ReadAllText(Path.Combine(TrashFiles, name)));
        }

        [Fact]
        public async Task FalhaNaLeituraNaoPareceRepositorioLimpo()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "alterado");
            File.WriteAllText(Path.Combine(repo, ".git", "index"), "corrompido");

            var query = new QueryLocalChanges(repo);
            Assert.Empty(await query.GetResultAsync());
            Assert.NotEmpty(query.Error);
            Assert.Equal(DiscardStatus.StateUnknown, (await AllAsync(repo, true, true, true, null)).Status);
            Assert.Equal("alterado", File.ReadAllText(Path.Combine(repo, "a.txt")));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ArquivoRetiradoDoGitVaiParaALixeira(bool isIgnored)
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var name = $"{Guid.NewGuid():N}.env";
            box.Commit(repo, name, "padrão", "inicial");
            box.Run(repo, $"rm --cached {name}");
            File.WriteAllText(Path.Combine(repo, name), "minha configuração");
            if (isIgnored)
                File.WriteAllText(Path.Combine(repo, ".gitignore"), "*.env\n");

            Assert.True((await AllAsync(repo, true, false, false, null)).IsSuccess);
            Assert.Equal("padrão", File.ReadAllText(Path.Combine(repo, name)));
            Assert.Equal("minha configuração", File.ReadAllText(Path.Combine(TrashFiles, name)));
        }

        [Fact]
        public async Task SubmoduloNaoEExcluidoComTrabalhoDentro()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var mod = AddSubmodule(box, repo);
            File.WriteAllText(Path.Combine(mod, "f.txt"), "sem commit");
            File.WriteAllText(Path.Combine(repo, "0-novo.txt"), "novo");

            var rs = await Discard.RemoveAsync(repo, [new Change { Path = "0-novo.txt", WorkTree = ChangeState.Untracked }, new Change { Path = "mod" }], null);

            Assert.Equal(DiscardStatus.NestedRepository, rs.Status);
            Assert.Equal("sem commit", File.ReadAllText(Path.Combine(mod, "f.txt")));
            Assert.True(File.Exists(Path.Combine(repo, "0-novo.txt")));
        }

        [Fact]
        public async Task DescartarOSubmoduloNaoApagaOQueAListaNaoMostra()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var mod = AddSubmodule(box, repo);
            box.Commit(mod, "f.txt", "2", "outro commit");
            File.WriteAllText(Path.Combine(mod, "f.txt"), "sem commit");
            var changes = await Changes(repo);
            Assert.Equal("mod", Assert.Single(changes).Path);

            Assert.Equal(DiscardStatus.DirtySubmodule, (await ChangesAsync(repo, changes, null)).Status);
            Assert.Equal("sem commit", File.ReadAllText(Path.Combine(mod, "f.txt")));

            box.Run(repo, "config submodule.recurse true");
            Assert.True((await AllAsync(repo, true, true, false, null)).IsSuccess);
            Assert.Equal("sem commit", File.ReadAllText(Path.Combine(mod, "f.txt")));

            // Sem nada pendente dentro dele, o submódulo volta ao commit registrado.
            box.Run(mod, "checkout -q -- f.txt");
            Assert.True((await ChangesAsync(repo, await Changes(repo), null)).IsSuccess);
            Assert.Equal("1", File.ReadAllText(Path.Combine(mod, "f.txt")));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ConteudoAlteradoDepoisDaPreviaPedeOutraConfirmacao(bool all)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var file = Path.Combine(repo, "a.txt");
            File.WriteAllText(file, "versão 1");
            File.WriteAllText(Path.Combine(repo, "novo.txt"), "novo");
            var changes = await Changes(repo);
            var preview = await DiscardPreview.CaptureAsync(repo, all ? null : changes);
            File.WriteAllText(file, "versão 2");

            Task<DiscardResult> Run() => all ? Discard.AllAsync(repo, preview, true, true, false, null) : Discard.ChangesAsync(repo, changes, preview, null);

            var rs = await Run();
            Assert.Equal(DiscardStatus.Outdated, rs.Status);
            Assert.Equal("a.txt", rs.Path);
            Assert.Equal("versão 2", File.ReadAllText(file));
            Assert.True(File.Exists(Path.Combine(repo, "novo.txt")));

            preview = await DiscardPreview.CaptureAsync(repo, all ? null : changes);
            Assert.True((await Run()).IsSuccess);
            Assert.Equal("original", File.ReadAllText(file));
        }

        [Fact]
        public async Task ArquivoAlteradoSoDepoisDaPreviaNaoEDescartado()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.WriteAllText(Path.Combine(repo, "novo.txt"), "novo");
            var preview = await DiscardPreview.CaptureAsync(repo);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "trabalho novo");

            Assert.Equal(DiscardStatus.Outdated, (await Discard.AllAsync(repo, preview, true, true, false, null)).Status);
            Assert.Equal("trabalho novo", File.ReadAllText(Path.Combine(repo, "a.txt")));
        }

        [Fact]
        public async Task RepositorioNoLugarDeUmArquivoImpedeTudo()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            File.Delete(Path.Combine(repo, "a.txt"));
            var nested = box.Init("repo/a.txt");
            box.Commit(nested, "b.txt", "b", "interno");
            File.WriteAllText(Path.Combine(nested, "b.txt"), "sem commit");

            Assert.Equal(DiscardStatus.Blocked, (await ChangesAsync(repo, [.. (await Changes(repo)).Where(x => x.WorkTree != ChangeState.Untracked)], null)).Status);
            Assert.Equal(DiscardStatus.Blocked, (await AllAsync(repo, true, true, false, null)).Status);
            Assert.Equal("sem commit", File.ReadAllText(Path.Combine(nested, "b.txt")));
            Assert.True(Directory.Exists(Path.Combine(nested, ".git")));
        }

        [Fact]
        public async Task PastaNoLugarDeUmArquivoSoSaiSeTudoForParaALixeira()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var id = Guid.NewGuid().ToString("N");
            File.Delete(Path.Combine(repo, "a.txt"));
            Directory.CreateDirectory(Path.Combine(repo, "a.txt", "sub"));
            File.WriteAllText(Path.Combine(repo, "a.txt", "sub", $"{id}.txt"), "novo");
            var log = Path.Combine(repo, "a.txt", "x.log");
            File.WriteAllText(log, "ignorado");

            Assert.Equal(DiscardStatus.Blocked, (await AllAsync(repo, true, true, false, null)).Status);
            Assert.Equal(DiscardStatus.Blocked, (await AllAsync(repo, true, false, false, null)).Status);
            Assert.Equal("ignorado", File.ReadAllText(log));

            File.Delete(log);
            Assert.True((await AllAsync(repo, true, true, false, null)).IsSuccess);
            Assert.Equal("original", File.ReadAllText(Path.Combine(repo, "a.txt")));
            Assert.Equal("novo", File.ReadAllText(Path.Combine(TrashFiles, $"{id}.txt")));
        }

        [Fact]
        public async Task ArquivoNoLugarDeUmaPastaVaiParaALixeira()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var dir = Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(Path.Combine(repo, dir));
            box.Commit(repo, $"{dir}/f.txt", "f", "pasta");
            Directory.Delete(Path.Combine(repo, dir), true);
            File.WriteAllText(Path.Combine(repo, dir), "novo");

            var changes = await Changes(repo);
            Assert.Equal(DiscardStatus.Blocked, (await ChangesAsync(repo, [.. changes.Where(x => x.WorkTree == ChangeState.Deleted)], null)).Status);
            Assert.Equal("novo", File.ReadAllText(Path.Combine(repo, dir)));

            Assert.True((await AllAsync(repo, true, false, false, null)).IsSuccess);
            Assert.Equal("f", File.ReadAllText(Path.Combine(repo, dir, "f.txt")));
            Assert.Equal("novo", File.ReadAllText(Path.Combine(TrashFiles, dir)));
        }

        [Fact]
        public async Task ArquivoAtrasDeUmLinkNaoETocado()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            Directory.CreateDirectory(Path.Combine(repo, "d"));
            File.WriteAllText(Path.Combine(repo, "d", "f"), "f");
            box.Run(repo, "add d/f");
            Directory.Delete(Path.Combine(repo, "d"), true);
            var outside = Directory.CreateDirectory(Path.Combine(box.Root, "fora")).FullName;
            File.WriteAllText(Path.Combine(outside, "f"), "externo");
            File.CreateSymbolicLink(Path.Combine(repo, "d"), outside);

            await AllAsync(repo, true, false, false, null);
            Assert.Equal("externo", File.ReadAllText(Path.Combine(outside, "f")));

            box.Run(repo, "add -f a.txt");
            await Discard.RemoveAsync(repo, [new Change { Path = "d/f", WorkTree = ChangeState.Untracked }], null);
            Assert.Equal("externo", File.ReadAllText(Path.Combine(outside, "f")));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ArquivoRenomeadoVaiParaALixeira(bool isOnlyIntent)
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var name = $"{Guid.NewGuid():N}.txt";
            var text = string.Concat(Enumerable.Range(0, 50).Select(i => $"linha {i}\n"));
            box.Commit(repo, "velho.txt", text, "inicial");
            File.Move(Path.Combine(repo, "velho.txt"), Path.Combine(repo, name));
            File.AppendAllText(Path.Combine(repo, name), "trabalho\n");
            box.Run(repo, isOnlyIntent ? $"add -N {name}" : "add -A");
            var changes = await Changes(repo);
            var change = Assert.Single(changes);
            Assert.Equal(ChangeState.Renamed, isOnlyIntent ? change.WorkTree : change.Index);

            Assert.True((isOnlyIntent ? await ChangesAsync(repo, changes, null) : await AllAsync(repo, true, false, false, null)).IsSuccess);
            Assert.Equal(text, File.ReadAllText(Path.Combine(repo, "velho.txt")));
            Assert.False(File.Exists(Path.Combine(repo, name)));
            Assert.Equal($"{text}trabalho\n", File.ReadAllText(Path.Combine(TrashFiles, name)));
        }

        [Fact]
        public async Task ArquivoNovoNoLugarDoRenomeadoVaiParaALixeira()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            var name = $"{Guid.NewGuid():N}.txt";
            box.Commit(repo, name, "antigo", "inicial");
            box.Run(repo, $"mv {name} novo.txt");
            File.WriteAllText(Path.Combine(repo, name), "outro arquivo");

            Assert.True((await AllAsync(repo, true, false, false, null)).IsSuccess);
            Assert.Equal("antigo", File.ReadAllText(Path.Combine(repo, name)));
            Assert.Equal("outro arquivo", File.ReadAllText(Path.Combine(TrashFiles, name)));
        }

        [Fact]
        public async Task NomeForaDeUTF8ERecusado()
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var script = Path.Combine(box.Root, "criar.sh");
            GitSandbox.WriteScript(script, "#!/bin/bash\nprintf conteudo > $'nome-\\xe9.txt'\n");
            using (var proc = Process.Start(new ProcessStartInfo(script) { WorkingDirectory = repo })!)
                proc.WaitForExit();

            async Task AssertRefused()
            {
                var changes = await Changes(repo);
                Assert.Equal(DiscardStatus.UnsupportedName, (await AllAsync(repo, true, true, false, null)).Status);
                Assert.Equal(DiscardStatus.UnsupportedName, (await ChangesAsync(repo, changes, null)).Status);
                Assert.Equal(DiscardStatus.UnsupportedName, (await Discard.RemoveAsync(repo, changes, null)).Status);
                Assert.Equal(3, Directory.GetFiles(repo).Length);
            }

            await AssertRefused();
            box.Run(repo, "add -A");
            await AssertRefused();

            // O .NET não consegue apagar esse nome no fim do teste.
            box.Run(repo, "rm -rf -- *.txt");
        }

        [Fact]
        public async Task OCheckoutQueDescartaNaoApagaArquivosNovos()
        {
            using var box = new GitSandbox();
            var path = Setup(box);
            var env = $"{Guid.NewGuid():N}.env";
            box.Commit(path, env, "padrão", "configuração");
            box.Run(path, "checkout -q -b outro");
            box.Commit(path, "n.txt", "do outro branch", "n");
            box.Run(path, "checkout -q main");
            box.Run(path, $"rm --cached {env}");
            File.WriteAllText(Path.Combine(path, env), "minha configuração");
            File.WriteAllText(Path.Combine(path, "n.txt"), "arquivo novo");

            var repo = await OutcomeTests.Open(path);
            var other = box.Run(path, "rev-parse outro");
            var checkout = new SourceGit.ViewModels.CheckoutDetached(repo, new SourceGit.Models.Commit() { SHA = other }) { DealWithLocalChanges = DealWithLocalChanges.Discard };

            // O arquivo novo está no lugar de um arquivo do outro branch, e o Git recusa a troca.
            Assert.False(await checkout.Sure());
            Assert.Equal("arquivo novo", File.ReadAllText(Path.Combine(path, "n.txt")));
            Assert.Equal("minha configuração", File.ReadAllText(Path.Combine(TrashFiles, env)));

            File.Delete(Path.Combine(path, "n.txt"));
            Assert.True(await checkout.Sure());
            Assert.Equal(other, box.Run(path, "rev-parse HEAD"));

            checkout = new(repo, new SourceGit.Models.Commit() { SHA = box.Run(path, "rev-parse main") }) { DealWithLocalChanges = DealWithLocalChanges.Discard };
            await PreviewOf(checkout);
            File.WriteAllText(Path.Combine(path, "a.txt"), "depois de abrir a janela");
            Assert.False(await checkout.Sure());
            Assert.Equal("depois de abrir a janela", File.ReadAllText(Path.Combine(path, "a.txt")));
            Assert.True(await checkout.Sure());
            Assert.Equal("original", File.ReadAllText(Path.Combine(path, "a.txt")));
        }

        /// <summary>
        ///     Descarta logo após a prévia, como quem abre a janela e confirma.
        /// </summary>
        private static async Task<DiscardResult> AllAsync(string repo, bool includeModified, bool includeUntracked, bool includeIgnored, ICommandLog log)
        {
            return await Discard.AllAsync(repo, await DiscardPreview.CaptureAsync(repo), includeModified, includeUntracked, includeIgnored, log);
        }

        private static async Task<DiscardResult> ChangesAsync(string repo, List<Change> changes, ICommandLog log)
        {
            return await Discard.ChangesAsync(repo, changes, await DiscardPreview.CaptureAsync(repo, changes), log);
        }

        private static Task PreviewOf(SourceGit.ViewModels.CheckoutDetached checkout)
        {
            return (Task)Get(Get(checkout, "_discard"), "_preview");

            static object Get(object owner, string field) =>
                owner.GetType().GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(owner)!;
        }

        private static string AddSubmodule(GitSandbox box, string repo)
        {
            var source = box.Init("origem");
            box.Commit(source, "f.txt", "1", "inicial");
            box.Run(repo, $"-c protocol.file.allow=always submodule --quiet add \"{source}\" mod");
            box.Run(repo, "commit -m submódulo");
            return Path.Combine(repo, "mod");
        }

        private static string Setup(GitSandbox box)
        {
            var repo = box.Init("repo");
            box.Commit(repo, ".gitignore", "*.log\n", "ignorados");
            box.Commit(repo, "a.txt", "original", "inicial");
            return repo;
        }

        private static async Task<List<Change>> Changes(string repo)
        {
            var query = new QueryLocalChanges(repo);
            var changes = await query.GetResultAsync();
            Assert.Empty(query.Error);
            return changes;
        }
    }
}
