using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using SourceGit;
using SourceGit.Commands;
using SourceGit.Models;
using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    /// <summary>
    ///     Só o arquivo escolhido pode mudar, mesmo que o nome dele seja um padrão que combine com outros.
    /// </summary>
    public class LiteralPathTests
    {
        private static readonly string[] _all =
            ["dados[1].csv", "dados1.csv", "dados2.csv", "a*", "ab", "a?", ":(top)ab", "com espaço", "aspas\"", "barra\\", "aspas\\\"x", "linha\nab", "#x"];

        public static TheoryData<string> Names => [.. _all];

        [Theory]
        [MemberData(nameof(Names))]
        public async Task Prepara(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var vm = new WorkingCopy(new SourceGit.ViewModels.Repository(false, repo, repo + "/.git"));

            Assert.True(await vm.StageChangesAsync([new Change() { Path = name, WorkTree = ChangeState.Modified }], null), string.Join('\n', box.Errors));
            Assert.Equal([name], Staged(box, repo));
        }

        [Theory]
        [MemberData(nameof(Names))]
        public async Task RetiraDoStage(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            box.Run(repo, "add -A");
            var vm = new WorkingCopy(new SourceGit.ViewModels.Repository(false, repo, repo + "/.git"));

            await vm.UnstageChangesAsync([new Change() { Path = name, Index = ChangeState.Modified }], null);
            Assert.Equal(Others(name), Staged(box, repo));
        }

        [Theory]
        [MemberData(nameof(Names))]
        public async Task RetiraDoStageComAmend(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var blob = box.Run(repo, "rev-parse HEAD:ab");
            box.Run(repo, "add -A");

            var change = new Change() { Path = name, Index = ChangeState.Modified, DataForAmend = new() { FileMode = "100644", ObjectHash = blob } };
            Assert.True(await new UpdateIndexInfo(repo, [change]).ExecAsync(), string.Join('\n', box.Errors));
            Assert.Equal(Others(name), Staged(box, repo));
        }

        [Theory]
        [MemberData(nameof(Names))]
        public async Task Descarta(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);

            List<Change> changes = [new Change() { Path = name, WorkTree = ChangeState.Modified }];
            var rs = await SourceGit.Commands.Discard.ChangesAsync(repo, changes, await DiscardPreview.CaptureAsync(repo, changes), null);
            Assert.True(rs.IsSuccess, string.Join('\n', box.Errors));
            AssertOnly(repo, name, "original");
        }

        [Theory]
        [MemberData(nameof(Names))]
        public async Task Remove(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);

            Assert.True(await new Remove(repo, [name]).ExecAsync(), string.Join('\n', box.Errors));
            AssertOnly(repo, name, null);
        }

        [Theory]
        [MemberData(nameof(Names))]
        public async Task GuardaNoStash(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);

            Assert.True(await PathspecFile.UseAsync([name], file => new SourceGit.Commands.Stash(repo).PushAsync("parcial", file, false)), string.Join('\n', box.Errors));
            AssertOnly(repo, name, "original");

            box.Run(repo, "stash pop");
            Assert.True(await new SourceGit.Commands.Stash(repo).PushAsync("parcial", [new Change() { Path = name }], false), string.Join('\n', box.Errors));
            AssertOnly(repo, name, "original");
        }

        [Theory]
        [MemberData(nameof(Names))]
        public async Task VoltaParaARevisao(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);

            Assert.True(await new SourceGit.Commands.Checkout(repo).FileWithRevisionAsync(name, "HEAD"), string.Join('\n', box.Errors));
            AssertOnly(repo, name, "original");
        }

        [Theory]
        [MemberData(nameof(Names))]
        public async Task SalvaNoPatch(string name)
        {
            using var box = new GitSandbox();
            var repo = Setup(box);
            var patch = Path.Combine(box.Root, "saida.patch");

            Assert.True(await SaveChangesAsPatch.ProcessLocalChangesAsync(repo, [new Change() { Path = name, WorkTree = ChangeState.Modified }], true, patch));
            Assert.Single(File.ReadAllLines(patch), x => x.StartsWith("diff --git "));
        }

        [Fact]
        public async Task ListaVaziaNaoExecutaOComando()
        {
            Assert.True(await PathspecFile.UseAsync([], _ => throw new System.InvalidOperationException()));
        }

        [Theory]
        [InlineData("a b", "\"a b\"")]
        [InlineData("a\\b", "\"a\\b\"")]
        [InlineData("a\\", "\"a\\\\\"")]
        [InlineData("a\"b", "\"a\\\"b\"")]
        [InlineData("a\\\"b", "\"a\\\\\\\"b\"")]
        public void ArgumentoEntreAspas(string value, string expected)
        {
            Assert.Equal(expected, value.Quoted());
        }

        private static string Setup(GitSandbox box)
        {
            var repo = box.Init("repo");
            foreach (var name in _all)
                File.WriteAllText(Path.Combine(repo, name), "original");
            box.Run(repo, "add -A");
            box.Run(repo, "commit -m inicial");
            foreach (var name in _all)
                File.WriteAllText(Path.Combine(repo, name), "alterado");
            return repo;
        }

        private static IEnumerable<string> Others(string name) => _all.Where(x => x != name).Order(System.StringComparer.Ordinal);

        private static IEnumerable<string> Staged(GitSandbox box, string repo) =>
            box.Run(repo, "diff --cached --name-only -z").Split('\0', System.StringSplitOptions.RemoveEmptyEntries).Order(System.StringComparer.Ordinal);

        private static void AssertOnly(string repo, string name, string expected)
        {
            foreach (var other in Others(name))
                Assert.Equal("alterado", File.ReadAllText(Path.Combine(repo, other)));

            var file = Path.Combine(repo, name);
            Assert.Equal(expected, File.Exists(file) ? File.ReadAllText(file) : null);
        }
    }
}
