using System;
using System.IO;
using System.Threading;

using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    public class FolderSearchTests
    {
        [Fact]
        public void EncontraOsRepositoriosDentroDaPasta()
        {
            using var box = new GitSandbox();
            CreateRepository(box, "a");
            CreateRepository(box, "grupo/b");
            CreateRepository(box, "grupo/b/dentro-de-outro");
            CreateRepository(box, "node_modules/c");
            CreateRepository(box, ".oculta/d");
            CreateRepository(box, "1/2/3/4/no-limite");
            CreateRepository(box, "1/2/3/4/5/fundo-demais");

            var (found, isComplete) = OpenLocalRepository.FindNestedRepositories(box.Root, 1000, CancellationToken.None);

            Assert.True(isComplete);
            Assert.Equal([$"{box.Root}/a", $"{box.Root}/grupo/b", $"{box.Root}/1/2/3/4/no-limite"], found);
        }

        [Fact]
        public void ParaAoChegarNoTeto()
        {
            using var box = new GitSandbox();
            for (var i = 0; i < 30; i++)
                Directory.CreateDirectory(Path.Combine(box.Root, $"pasta{i}", "vazia"));
            CreateRepository(box, "pasta0/vazia/repo");

            var (found, isComplete) = OpenLocalRepository.FindNestedRepositories(box.Root, 40, CancellationToken.None);
            Assert.False(isComplete);
            Assert.Empty(found);

            (found, isComplete) = OpenLocalRepository.FindNestedRepositories(box.Root, 1000, CancellationToken.None);
            Assert.True(isComplete);
            Assert.Single(found);
        }

        [Fact]
        public void OsMaisProximosVemAntesDoTeto()
        {
            using var box = new GitSandbox();
            for (var i = 0; i < 30; i++)
                Directory.CreateDirectory(Path.Combine(box.Root, "a", $"pasta{i}"));
            CreateRepository(box, "z");

            var (found, _) = OpenLocalRepository.FindNestedRepositories(box.Root, 10, CancellationToken.None);
            Assert.Equal([$"{box.Root}/z"], found);
        }

        [Fact]
        public void PodeSerCancelada()
        {
            using var box = new GitSandbox();
            CreateRepository(box, "a");

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => OpenLocalRepository.FindNestedRepositories(box.Root, 1000, cancellation.Token));
        }

        private static void CreateRepository(GitSandbox box, string path)
        {
            Directory.CreateDirectory(Path.Combine(box.Root, path, ".git"));
        }
    }
}
