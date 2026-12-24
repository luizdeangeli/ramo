using System.IO;

using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class ConflictsHintTests
    {
        [Fact]
        public void RemoveListaDeConflitos()
        {
            Assert.Equal("Merge branch 'b'", ConflictsHint.Remove("Merge branch 'b'\n\n# Conflicts:\n#\ta.txt\n#\tpasta/b.txt\n"));
        }

        [Fact]
        public void RemoveComOutroCaractereDeComentario()
        {
            Assert.Equal("Título", ConflictsHint.Remove("Título\n\n; Conflicts:\n;\ta.txt\n"));
        }

        [Fact]
        public void RemoveLinhaDeCorteDoScissors()
        {
            const string message = "Título\n\n# ------------------------ >8 ------------------------\n# Do not modify or remove the line above.\n# Everything below it will be ignored.\n#\n# Conflicts:\n#\ta.txt\n";
            Assert.Equal("Título", ConflictsHint.Remove(message));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Título")]
        [InlineData("Corrigir\n\n#123 fechado")]
        [InlineData("Título\n\n# Conflicts:\ntexto do usuário")]
        [InlineData("Título\n\n#\ta.txt")]
        [InlineData("# Conflicts:\n#\ta.txt\n\nTexto depois da lista")]
        public void NaoAlteraOutrasMensagens(string message)
        {
            Assert.Equal(message, ConflictsHint.Remove(message));
        }

        [Fact]
        public void RemoveOQueOGitEscreveDeVerdade()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "base\n", "base");
            box.Run(repo, "switch -c outra");
            box.Commit(repo, "a.txt", "outra\n", "outra");
            box.Run(repo, "switch main");
            box.Commit(repo, "a.txt", "main\n", "main");
            box.Run(repo, "merge outra", true);

            var message = File.ReadAllText(Path.Combine(repo, ".git", "MERGE_MSG"));
            Assert.Contains("Conflicts:", message);
            Assert.Equal("Merge branch 'outra'", ConflictsHint.Remove(message));
        }
    }
}
