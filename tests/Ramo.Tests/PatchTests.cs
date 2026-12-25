using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using SourceGit.Commands;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    /// <summary>
    ///     Quem salva um patch pode descartar o trabalho em seguida: ele precisa ter tudo, ou não ser salvo.
    /// </summary>
    public class PatchTests
    {
        [Fact]
        public async Task OPatchTemTodosOsArquivosEPodeSerAplicado()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);

            // Nada disso pode mudar o patch.
            box.Run(repo, "config diff.noprefix true");
            box.Run(repo, "config diff.maiusculas.textconv \"tr a-z A-Z <\"");
            File.WriteAllText(Path.Combine(repo, ".git", "info", "attributes"), "*.txt diff=maiusculas\n");

            Dictionary<string, byte[]> files = new()
            {
                ["novo com espaço.txt"] = "novo\n"u8.ToArray(),
                ["a.txt"] = "alterado\n"u8.ToArray(),
                ["fim.txt"] = "um\r\ndois\r\n"u8.ToArray(),
                ["vazio"] = [],
                ["novo.bin"] = [0, 1, 2, 255],
                ["velho.bin"] = [0, 9, 9, 255, 0],
            };
            var changes = new List<Change>();
            foreach (var (name, content) in files)
            {
                var isNew = !File.Exists(Path.Combine(repo, name));
                File.WriteAllBytes(Path.Combine(repo, name), content);
                changes.Add(new Change() { Path = name, WorkTree = isNew ? ChangeState.Untracked : ChangeState.Modified });
            }

            var patch = Path.Combine(box.Root, "saida.patch");
            Assert.True(await SaveChangesAsPatch.ProcessLocalChangesAsync(repo, changes, true, patch), string.Join('\n', box.Errors));

            box.Run(box.Root, "clone -q a b");
            var other = Path.Combine(box.Root, "b");
            box.Run(other, $"apply \"{patch}\"");
            foreach (var (name, content) in files)
                Assert.Equal(content, File.ReadAllBytes(Path.Combine(other, name)));
        }

        [Theory]
        [InlineData("sumiu.txt", ChangeState.Untracked)]
        [InlineData("a.txt", ChangeState.Conflicted)]
        public async Task SemUmDosArquivosOPatchAnteriorFicaComoEstava(string name, ChangeState state)
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            File.WriteAllText(Path.Combine(repo, "fim.txt"), "alterado\n");
            var patch = Path.Combine(box.Root, "saida.patch");
            File.WriteAllText(patch, "anterior");

            List<Change> changes = [new Change() { Path = "fim.txt", WorkTree = ChangeState.Modified }, new Change() { Path = name, WorkTree = state }];
            Assert.False(await SaveChangesAsPatch.ProcessLocalChangesAsync(repo, changes, true, patch));
            Assert.Equal("anterior", File.ReadAllText(patch));
            Assert.Contains("SaveAsPatch.Failed", Assert.Single(box.Errors));
        }

        [Fact]
        public async Task SemPoderGravarHaAviso()
        {
            using var box = new GitSandbox();
            var repo = Prepare(box);
            File.WriteAllText(Path.Combine(repo, "a.txt"), "alterado\n");
            List<Change> changes = [new Change() { Path = "a.txt", WorkTree = ChangeState.Modified }];
            Assert.False(await SaveChangesAsPatch.ProcessLocalChangesAsync(repo, changes, true, Path.Combine(box.Root, "nao-existe", "x.patch")));
            Assert.Single(box.Errors);
        }

        private static string Prepare(GitSandbox box)
        {
            var repo = box.Init("a");
            box.Commit(repo, "a.txt", "um\n", "Primeiro");
            box.Commit(repo, "fim.txt", "um\ndois\n", "Segundo");
            File.WriteAllBytes(Path.Combine(repo, "velho.bin"), [0, 1, 255]);
            box.Run(repo, "add velho.bin");
            box.Run(repo, "commit -m Terceiro");
            return repo;
        }
    }
}
