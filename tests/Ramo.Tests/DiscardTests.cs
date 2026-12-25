using System;
using System.Collections.Generic;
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

            var rs = await Discard.ChangesAsync(repo, await Changes(repo), null);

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
                Assert.True((await Discard.ChangesAsync(repo, await Changes(repo), null)).IsSuccess);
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

            var rs = await Discard.ChangesAsync(repo, await Changes(repo), null);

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
            var rs = await Discard.ChangesAsync(repo, changes, null);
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

            var rs = await Discard.AllAsync(repo, true, true, false, null);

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

            Assert.True((await Discard.AllAsync(repo, false, false, true, null)).IsSuccess);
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

            Assert.True((await Discard.AllAsync(repo, true, false, false, null)).IsSuccess);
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

            var rs = await Discard.ChangesAsync(repo, preview, null);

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
                Assert.Equal(DiscardStatus.TrashFailed, (await Discard.ChangesAsync(repo, changes, null)).Status);
                Assert.Equal(DiscardStatus.TrashFailed, (await Discard.AllAsync(repo, true, true, false, null)).Status);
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
            Assert.Equal(DiscardStatus.StateUnknown, (await Discard.AllAsync(repo, true, true, true, null)).Status);
            Assert.Equal("alterado", File.ReadAllText(Path.Combine(repo, "a.txt")));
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
