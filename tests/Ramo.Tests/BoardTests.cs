using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using SourceGit.Models;

using Xunit;

namespace Ramo.Tests
{
    public class BoardTests
    {
        private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        private static BoardRef Ref(string name, string email, int days, int ahead, string upstream = "", bool head = false, bool symbolic = false)
        {
            return new BoardRef(name, "abc", email.Split('@')[0], email, (ulong)Now.AddDays(-days).ToUnixTimeSeconds(), "assunto", upstream, ahead, 0, head, symbolic);
        }

        [Fact]
        public void PutsEachBranchInTheColumnOfItsState()
        {
            var refs = new List<BoardRef>
            {
                Ref("refs/heads/main", "ana@example.com", 0, 0, "refs/remotes/origin/main"),
                Ref("refs/remotes/origin/main", "ana@example.com", 0, 0),
                Ref("refs/remotes/origin/HEAD", "ana@example.com", 0, 0, symbolic: true),
                Ref("refs/heads/nova", "ana@example.com", 1, 2, head: true),
                Ref("refs/heads/enviada", "ana@example.com", 3, 1, "refs/remotes/origin/enviada"),
                Ref("refs/remotes/origin/enviada", "ana@example.com", 3, 1),
                Ref("refs/remotes/origin/antiga", "bruno@example.com", 15, 4),
                Ref("refs/remotes/origin/limite", "bruno@example.com", 14, 4),
                Ref("refs/remotes/origin/pronta", "bruno@example.com", 2, 0),
                Ref("refs/remotes/origin/esquecida", "bruno@example.com", 31, 0),
                Ref("refs/remotes/origin/recente", "carla@example.com", 0, 1),
                Ref("refs/tags/v1", "carla@example.com", 0, 1),
            };

            var lanes = Board.Build(refs, "refs/remotes/origin/main", "ANA@example.com", Now);

            // Quem usa este computador vem primeiro; os outros, por atividade mais recente.
            Assert.Equal(["ana", "carla", "bruno"], lanes.ConvertAll(x => x.Person.Name));
            Assert.Equal([true, false, false], lanes.ConvertAll(x => x.IsMe));

            // A branch remota que uma local segue não vira um segundo cartão, e a base não aparece.
            Assert.Equal(["nova", "enviada"], lanes[0].Active.ConvertAll(x => x.Name));
            Assert.True(lanes[0].Active[0].IsCurrent);
            Assert.True(lanes[0].Active[0].IsLocalOnly);
            Assert.False(lanes[0].Active[1].IsLocalOnly);
            Assert.Equal("↑2 ↓0", lanes[0].Active[0].Distance);

            Assert.Equal(["origin/limite"], lanes[2].Active.ConvertAll(x => x.Name));
            Assert.Equal(["origin/antiga"], lanes[2].Stale.ConvertAll(x => x.Name));
            Assert.Equal(["origin/pronta"], lanes[2].Merged.ConvertAll(x => x.Name));
            Assert.False(lanes[2].Merged[0].HasDistance);
            Assert.False(lanes[2].Active[0].IsLocal);
        }

        [Fact]
        public void PicksTheBaseBranch()
        {
            Assert.Equal("refs/remotes/origin/dev", Board.PickBase([("refs/heads/main", ""), ("refs/remotes/outro/HEAD", "refs/remotes/outro/main"), ("refs/remotes/origin/HEAD", "refs/remotes/origin/dev")], "refs/heads/x"));
            Assert.Equal("refs/remotes/outro/main", Board.PickBase([("refs/heads/main", ""), ("refs/remotes/outro/HEAD", "refs/remotes/outro/main")], "refs/heads/x"));
            Assert.Equal("refs/heads/master", Board.PickBase([("refs/heads/x", ""), ("refs/heads/master", "")], "refs/heads/x"));
            Assert.Equal("refs/heads/x", Board.PickBase([("refs/heads/x", "")], "refs/heads/x"));
            Assert.Null(Board.PickBase([], null));
        }

        [Fact]
        public async Task ReadsTheBoardFromARepository()
        {
            using var box = new GitSandbox();
            var remote = box.Init("remoto.git", bare: true);
            var repo = box.Init("repo");
            box.Run(repo, "config user.email teste@example.com");
            box.Commit(repo, "base", "1\n", "base");
            box.Run(repo, $"remote add origin \"{remote}\"");
            box.Run(repo, "push -u origin main");

            box.Run(repo, "switch -c enviada");
            box.Commit(repo, "a", "a\n", "assunto com %(refname) e acentuação");
            box.Run(repo, "push -u origin enviada");

            box.Run(repo, "switch -c de-outra main");
            System.IO.File.WriteAllText(System.IO.Path.Combine(repo, "b"), "b\n");
            box.Run(repo, "add b");
            box.Run(repo, "commit -m outra --author=\"Outra Pessoa <outra@example.com>\"");
            box.Run(repo, "branch integrada main");
            box.Run(repo, "switch main");
            box.Commit(repo, "base", "2\n", "avanço");
            var before = box.Run(repo, "for-each-ref");

            var result = await new SourceGit.Commands.QueryBoard(repo).GetResultAsync();
            Assert.NotNull(result);
            Assert.Equal("refs/heads/main", result.Base);
            Assert.Equal("teste@example.com", result.MyEmail);
            Assert.False(result.IsTruncated);

            var lanes = Board.Build(result.Refs, result.Base, result.MyEmail, DateTimeOffset.Now);
            Assert.Equal(["Teste", "Outra Pessoa"], lanes.ConvertAll(x => x.Person.Name));
            var mine = lanes[0];
            Assert.True(mine.IsMe);
            var sent = Assert.Single(mine.Active);
            Assert.Equal("enviada", sent.Name);
            Assert.Equal("assunto com %(refname) e acentuação", sent.Subject);
            Assert.Equal((1, 1), (sent.Ahead, sent.Behind));
            Assert.False(sent.IsLocalOnly);
            Assert.Equal("integrada", Assert.Single(mine.Merged).Name);

            var other = Assert.Single(lanes[1].Active);
            Assert.Equal("de-outra", other.Name);
            Assert.True(other.IsLocalOnly);
            Assert.Equal("outra@example.com", lanes[1].Person.Email);

            // Só leitura.
            Assert.Equal(before, box.Run(repo, "for-each-ref"));
            Assert.Empty(box.Errors);
        }

        [Fact]
        public async Task AnEmptyRepositoryHasNoBoard()
        {
            using var box = new GitSandbox();
            var repo = box.Init("vazio");
            Assert.Null(await new SourceGit.Commands.QueryBoard(repo).GetResultAsync());
        }
    }
}
