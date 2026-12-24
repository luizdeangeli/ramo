using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using SourceGit.Models;
using SourceGit.ViewModels;
using Xunit;

namespace Ramo.Tests
{
    public class MergeAndFetchOptionsTests
    {
        [Fact]
        public void MergePadraoAceitaFastForward()
        {
            var options = new MergeOptions();
            Assert.Equal("--ff", options.ToMergeArgs());
            Assert.Equal("--rebase=false --ff", options.ToPullArgs());
        }

        [Fact]
        public void SemCommitImediatoNuncaFazFastForward()
        {
            Assert.Equal("--no-ff --no-commit", new MergeOptions { CommitImmediately = false }.ToMergeArgs());
        }

        [Fact]
        public void OpcoesDoCommitDeMergeSaoCombinadas()
        {
            var options = new MergeOptions { NoFastForward = true, IncludeMessages = true, DetectRenames = true, RenameSimilarity = 70 };
            Assert.Equal("--no-ff --log --strategy-option=find-renames=70%", options.ToMergeArgs());
        }

        [Fact]
        public void SquashEFastForwardSaoExclusivos()
        {
            var options = new MergeOptions { Squash = true, IncludeMessages = true };
            Assert.Equal("--ff --squash", options.ToMergeArgs());
            Assert.False(options.CanCreateMergeCommit);

            options.FastForwardOnly = true;
            Assert.False(options.Squash);
            Assert.Equal("--ff-only", options.ToMergeArgs());
        }

        [Fact]
        public void RebaseNoPullIgnoraAsOpcoesDeMerge()
        {
            Assert.Equal("--rebase=true", new MergeOptions { Rebase = true, NoFastForward = true }.ToPullArgs());
        }

        [Theory]
        [InlineData("only", "--ff-only")]
        [InlineData("false", "--no-ff")]
        [InlineData("FALSE", "--no-ff")]
        [InlineData("true", "--ff")]
        [InlineData("", "--ff")]
        [InlineData(null, "--ff")]
        public void SegueAConfiguracaoDoGit(string value, string expected)
        {
            Assert.Equal(expected, new MergeOptions().WithFastForwardConfig(value).ToMergeArgs());
        }

        public static IEnumerable<object[]> Modes =>
        [
            [MergeMode.Default, "--ff"],
            [MergeMode.FastForward, "--ff-only"],
            [MergeMode.NoFastForward, "--no-ff"],
            [MergeMode.Squash, "--ff --squash"],
            [MergeMode.DontCommit, "--no-ff --no-commit"],
        ];

        [Theory]
        [MemberData(nameof(Modes))]
        public void RespeitaOModoPreferidoDoRepositorio(MergeMode mode, string expected)
        {
            Assert.Equal(expected, MergeOptions.From(mode).ToMergeArgs());
        }

        [Fact]
        public void ArgumentosDoFetch()
        {
            Assert.Equal("", new FetchOptions().ToArgs());
            Assert.Equal("--prune --tags --force", new FetchOptions { Prune = true, AllTags = true, Force = true }.ToArgs());
            Assert.Equal("--no-tags", new FetchOptions { AllTags = true, NoTags = true }.ToArgs());
        }

        [Theory]
        [InlineData("refs/remotes/origin/a, refs/heads/a", false, "a")]
        [InlineData("refs/remotes/origin/a, refs/heads/a", true, "refs/heads/a")]
        [InlineData("refs/remotes/origin/a", false, "origin/a")]
        [InlineData("refs/remotes/origin/a", true, "refs/remotes/origin/a")]
        [InlineData("tag: refs/tags/v1", false, "1234567890123456789012345678901234567890")]
        [InlineData("", false, "1234567890123456789012345678901234567890")]
        public void OrigemDoMergeEscolhidoNoLog(string decorators, bool ambiguous, string expected)
        {
            var commit = new SourceGit.Models.Commit { SHA = "1234567890123456789012345678901234567890" };
            commit.ParseDecorators(decorators);
            Assert.Equal(expected, MergeFromLog.GetSourceName(commit, _ => ambiguous));
        }

        [Fact]
        public async Task MensagemDoMergeUsaONomeDaBranch()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "1", "um");
            box.Run(repo, "switch -c assunto");
            box.Commit(repo, "b.txt", "1", "dois");
            box.Run(repo, "switch main");
            box.Commit(repo, "c.txt", "1", "tres");

            var options = new MergeOptions { IncludeMessages = true };
            Assert.True(await new SourceGit.Commands.Merge(repo, "assunto", options.ToMergeArgs(), false).ExecAsync());

            var message = box.Run(repo, "log -1 --format=%B");
            Assert.StartsWith("Merge branch 'assunto'", message);
            Assert.Contains("dois", message);
        }

        [Fact]
        public async Task SemCommitImediatoDeixaOMergeEmAndamento()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            box.Commit(repo, "a.txt", "1", "um");
            box.Run(repo, "switch -c assunto");
            box.Commit(repo, "b.txt", "1", "dois");
            box.Run(repo, "switch main");

            // Seria um fast-forward, mas o usuário pediu para não fazer o commit.
            var options = new MergeOptions { CommitImmediately = false };
            Assert.True(await new SourceGit.Commands.Merge(repo, "assunto", options.ToMergeArgs(), false).ExecAsync());
            Assert.Equal("um", box.Run(repo, "log -1 --format=%s"));
            Assert.True(File.Exists(Path.Combine(repo, ".git", "MERGE_HEAD")));
        }
    }
}
