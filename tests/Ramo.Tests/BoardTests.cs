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

        private const string A = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string B = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        private const string C = "cccccccccccccccccccccccccccccccccccccccc";

        [Fact]
        public void TheProviderAddsTheColumnsOfReview()
        {
            BoardRef At(string name, string head, string email, int days, int ahead, string upstream = "") =>
                Ref(name, email, days, ahead, upstream) with { Head = head };

            var refs = new List<BoardRef>
            {
                At("refs/heads/em-revisao", A, "agente@example.com", 1, 2, "refs/remotes/origin/em-revisao"),
                At("refs/remotes/origin/em-revisao", A, "agente@example.com", 1, 2),
                At("refs/remotes/origin/pronta", B, "bruno@example.com", 1, 1),
                // Integrada por squash: os commits não estão na base, e o provedor diz que entrou.
                At("refs/remotes/origin/squash", C, "bruno@example.com", 2, 3),
                // O mesmo nome com trabalho novo depois da integração volta a estar em andamento.
                At("refs/remotes/origin/reusada", A, "bruno@example.com", 0, 1),
                At("refs/remotes/origin/antiga", A, "bruno@example.com", 20, 1),
                // Outro remoto não é o projeto das solicitações.
                At("refs/remotes/fork/pronta", B, "carla@example.com", 1, 1),
                At("refs/heads/local", A, "ana@example.com", 1, 1),
            };
            var requests = new List<BoardRequest>
            {
                new() { Number = 7, Source = "em-revisao", Head = A, Author = "Ana-Login", Checks = BoardChecks.Failed, Review = BoardReview.ChangesRequested },
                new() { Number = 6, Source = "em-revisao", Head = A, Author = "outra" },
                new() { Number = 8, Source = "pronta", Head = B, Author = "bruno-login", IsReady = true, Checks = BoardChecks.Passed, Review = BoardReview.Approved },
                new() { Number = 5, Source = "squash", Head = C, Author = "bruno-login", IsMerged = true },
                new() { Number = 4, Source = "reusada", Head = B, Author = "bruno-login", IsMerged = true },
                new() { Number = 3, Source = "local", Head = A, Author = "ana-login" },
            };

            var lanes = Board.Build(refs, "refs/remotes/origin/main", "ana@example.com", Now, new Board.Provider(requests, "origin", "ana-login"), "Ana Souza");
            Assert.All(lanes, x => Assert.True(x.HasProvider));
            Assert.All(lanes, x => Assert.Empty(x.Stale));

            // A solicitação aberta pela conta vai para a linha de quem usa o computador, mesmo com o commit de outra pessoa.
            var mine = lanes[0];
            Assert.True(mine.IsMe);
            Assert.Equal("Ana Souza", mine.Person.Name);
            var review = Assert.Single(mine.Review);
            Assert.Equal(("em-revisao", 7), (review.Name, review.Request.Number));
            Assert.True(review.ChecksFailed && review.ChangesRequested && review.IsOpenRequest);
            // Uma branch local que não segue o remoto do projeto não é a da solicitação.
            Assert.Equal("local", Assert.Single(mine.Active).Name);
            Assert.Null(mine.Active[0].Request);

            var bruno = lanes.Find(x => x.Person.Email == "bruno@example.com");
            Assert.Equal("origin/pronta", Assert.Single(bruno.Ready).Name);
            Assert.True(bruno.Ready[0].ChecksPassed && bruno.Ready[0].IsApproved);
            var squash = Assert.Single(bruno.Merged);
            Assert.Equal(("origin/squash", 5), (squash.Name, squash.Request.Number));
            Assert.False(squash.IsOpenRequest);
            Assert.Equal(["origin/reusada", "origin/antiga"], bruno.Active.ConvertAll(x => x.Name));
            Assert.Equal([false, true], bruno.Active.ConvertAll(x => x.IsStale));

            Assert.Equal("fork/pronta", Assert.Single(lanes.Find(x => x.Person.Email == "carla@example.com").Active).Name);
        }

        [Fact]
        public async Task GitHubTellsTheStateOfEachRequest()
        {
            var now = DateTimeOffset.Parse("2027-01-10T00:00:00Z");
            string Pull(int number, string branch, string sha, string repo = "owner/repo", string merged = null) =>
                $$"""{"number":{{number}},"title":"T{{number}}","draft":false,"user":{"login":"ana"},"html_url":"https://elsewhere.invalid/x","merged_at":{{(merged == null ? "null" : $"\"{merged}\"")}},"head":{"ref":"{{branch}}","sha":"{{sha}}","repo":{"full_name":"{{repo}}" } } }""";

            using var server = new FakeHostingServer((request, response) =>
            {
                var query = Uri.UnescapeDataString(request.Query);
                var body = request.Path switch
                {
                    "/api/v3/repos/owner/repo/pulls" when query.Contains("state=open") => $"[{Pull(1, "pronta", A)},{Pull(2, "falhou", B)},{Pull(3, "de-fork", C, "outra/repo")}]",
                    "/api/v3/repos/owner/repo/pulls" => $"[{Pull(9, "entrou", C, merged: "2027-01-05T00:00:00Z")},{Pull(10, "velha", C, merged: "2026-10-01T00:00:00Z")},{Pull(11, "fechada", C)}]",
                    "/api/v3/repos/owner/repo/pulls/1" => $$"""{"number":1,"draft":false,"mergeable_state":"clean","head":{"sha":"{{A}}" } }""",
                    "/api/v3/repos/owner/repo/pulls/2" => $$"""{"number":2,"draft":true,"mergeable_state":"dirty","head":{"sha":"{{B}}" } }""",
                    $"/api/v3/repos/owner/repo/commits/{A}/check-runs" => """{"check_runs":[{"status":"completed","conclusion":"success"},{"status":"completed","conclusion":"skipped"}]}""",
                    $"/api/v3/repos/owner/repo/commits/{B}/check-runs" => """{"check_runs":[{"status":"completed","conclusion":"success"},{"status":"in_progress","conclusion":null},{"status":"completed","conclusion":"failure"}]}""",
                    "/api/v3/repos/owner/repo/pulls/1/reviews" => """[{"user":{"login":"b"},"state":"CHANGES_REQUESTED"},{"user":{"login":"b"},"state":"APPROVED"},{"user":{"login":"b"},"state":"COMMENTED"}]""",
                    "/api/v3/repos/owner/repo/pulls/2/reviews" => """[{"user":{"login":"b"},"state":"APPROVED"},{"user":{"login":"c"},"state":"CHANGES_REQUESTED"},{"user":{"login":"d"},"state":"APPROVED"}]""",
                    _ => null,
                };
                FakeHostingServer.Reply(response, body ?? "{}", body == null ? 404 : 200);
            });

            var project = ReviewProject.Match($"{server.URL}/owner/repo.git", server.URL);
            var list = await new HostingApi(HostingService.GitHub, server.URL, "fixture-token").GetBoardRequestsAsync(project, now, default);
            Assert.False(list.IsTruncated);
            Assert.Equal([1, 2, 9], list.Items.ConvertAll(x => x.Number));

            var ready = list.Items[0];
            Assert.True(ready.IsReady);
            Assert.Equal((BoardChecks.Passed, BoardReview.Approved, false), (ready.Checks, ready.Review, ready.HasConflict));
            Assert.Equal("#1", ready.Label);
            // O endereço é montado pelo Ramo, não o que o provedor respondeu.
            Assert.Equal($"{server.URL}/owner/repo/pull/1", ready.URL);

            var failed = list.Items[1];
            Assert.False(failed.IsReady);
            Assert.True(failed.IsDraft && failed.HasConflict);
            Assert.Equal((BoardChecks.Failed, BoardReview.ChangesRequested), (failed.Checks, failed.Review));

            Assert.True(list.Items[2].IsMerged);
            Assert.Equal("entrou", list.Items[2].Source);
            Assert.All(server.Requests, r => Assert.Equal("Bearer fixture-token", r.Authorization));
            Assert.Equal(8, server.Requests.Count);
        }

        [Fact]
        public async Task GitLabTellsTheStateAndToleratesWhatItCannotRead()
        {
            var now = DateTimeOffset.Parse("2027-01-10T00:00:00Z");
            string Request(int number, string branch, string sha, int from = 5) =>
                $$"""{"iid":{{number}},"title":"T","draft":false,"author":{"username":"ana"},"source_branch":"{{branch}}","sha":"{{sha}}","source_project_id":{{from}},"target_project_id":5,"merged_at":"2027-01-09T00:00:00Z"}""";

            using var server = new FakeHostingServer((request, response) =>
            {
                var query = Uri.UnescapeDataString(request.Query);
                var body = request.Path switch
                {
                    "/api/v4/projects/grupo%2Fsub%2Frepo/merge_requests" when query.Contains("state=opened") => $"[{Request(1, "pronta", A)},{Request(2, "antiga", B)},{Request(3, "sem-detalhe", C)},{Request(4, "de-fork", C, 6)}]",
                    "/api/v4/projects/grupo%2Fsub%2Frepo/merge_requests" => $"[{Request(9, "entrou", C)}]",
                    "/api/v4/projects/grupo%2Fsub%2Frepo/merge_requests/1" => $$"""{"iid":1,"sha":"{{A}}","draft":false,"has_conflicts":false,"detailed_merge_status":"mergeable","head_pipeline":{"status":"success"} }""",
                    "/api/v4/projects/grupo%2Fsub%2Frepo/merge_requests/2" => $$"""{"iid":2,"sha":"{{B}}","draft":false,"has_conflicts":false,"merge_status":"can_be_merged","head_pipeline":{"status":"running"} }""",
                    "/api/v4/projects/grupo%2Fsub%2Frepo/merge_requests/1/approvals" => """{"approved_by":[{"user":{"username":"b"}}]}""",
                    "/api/v4/projects/grupo%2Fsub%2Frepo/merge_requests/2/approvals" => """{"approved_by":[]}""",
                    _ => null,
                };
                FakeHostingServer.Reply(response, body ?? "{}", body == null ? 404 : 200);
            });

            var project = ReviewProject.Match($"{server.URL}/grupo/sub/repo.git", server.URL, HostingService.GitLab);
            var list = await new HostingApi(HostingService.GitLab, server.URL, "fixture-token").GetBoardRequestsAsync(project, now, default);
            Assert.Equal([1, 2, 3, 9], list.Items.ConvertAll(x => x.Number));
            Assert.Equal("!1", list.Items[0].Label);
            Assert.True(list.Items[0].IsReady);
            Assert.Equal((BoardChecks.Passed, BoardReview.Approved), (list.Items[0].Checks, list.Items[0].Review));

            // Sem o estado detalhado, uma pipeline em andamento não deixa a solicitação pronta.
            Assert.False(list.Items[1].IsReady);
            Assert.Equal((BoardChecks.Running, BoardReview.None), (list.Items[1].Checks, list.Items[1].Review));

            // O que o provedor não informa fica desconhecido, e a solicitação continua no quadro.
            Assert.False(list.Items[2].IsReady);
            Assert.Equal(BoardChecks.None, list.Items[2].Checks);
            Assert.True(list.Items[3].IsMerged);
            Assert.All(server.Requests, r => Assert.Equal("fixture-token", r.PrivateToken));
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
