using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using SourceGit.Models;
using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    public class CommitScopeTests
    {
        [Fact]
        public void ContaOsOcultosNosDoisGrupos()
        {
            var scope = new CommitScope(Files("src/a.cs", "doc/b.md"), Files("src/a.cs", "doc/c.md", "doc/d.md"), "SRC");

            Assert.Equal((2, 1), (scope.Staged, scope.HiddenStaged));
            Assert.Equal((3, 2), (scope.ToStage, scope.HiddenToStage));
            Assert.Equal(4, scope.Total); // O a.cs está nos dois grupos.
            Assert.True(scope.HasHidden);
        }

        [Fact]
        public void SemOcultosNaoPergunta()
        {
            Assert.False(new CommitScope(Files("src/a.cs"), Files("src/b.cs"), "src").HasHidden);
            Assert.False(new CommitScope(Files("src/a.cs"), Files("doc/b.md"), "").HasHidden);
            Assert.True(new CommitScope([], Files("doc/b.md"), "src").HasHidden);
        }

        [Fact]
        public async Task FalhaAoPrepararEInformada()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "a", "inicial");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "b");
            var vm = new WorkingCopy(new Repository(false, repo, repo + "/.git"));

            var locked = Path.Combine(repo, ".git", "index.lock");
            File.WriteAllText(locked, "");
            Assert.False(await vm.StageChangesAsync(Files("a.txt"), null));
            Assert.False(vm.IsStaging);
            Assert.NotEmpty(box.Errors);

            File.Delete(locked);
            Assert.True(await vm.StageChangesAsync(Files("a.txt"), null));
            Assert.True(await vm.StageChangesAsync([], null));
            Assert.Equal("a.txt", box.Run(repo, "diff --cached --name-only"));
        }

        private static List<Change> Files(params string[] paths)
        {
            return [.. System.Array.ConvertAll(paths, x => new Change() { Path = x, WorkTree = ChangeState.Modified })];
        }
    }
}
