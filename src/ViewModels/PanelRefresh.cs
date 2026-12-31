using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.ViewModels
{
    public static class PanelRefresh
    {
        // Snapshot the tree before the first await. Nodes can move between folders during a refresh.
        public static List<RepositoryNode> Flatten(IEnumerable<RepositoryNode> roots)
        {
            var result = new List<RepositoryNode>();
            var paths = new HashSet<string>();
            void Visit(IEnumerable<RepositoryNode> nodes)
            {
                foreach (var node in nodes)
                {
                    if (!node.IsRepository)
                        Visit(node.SubNodes);
                    else if (paths.Add(node.Id))
                        result.Add(node);
                }
            }
            Visit(roots);
            return result;
        }

        public static async Task RunAsync(IEnumerable<RepositoryNode> roots, bool force, CancellationToken token,
            System.Func<RepositoryNode, bool> fetch = null)
        {
            var nodes = Flatten(roots);
            var index = 0;
            async Task WorkerAsync()
            {
                while (!token.IsCancellationRequested)
                {
                    var next = Interlocked.Increment(ref index) - 1;
                    if (next >= nodes.Count)
                        break;

                    var node = nodes[next];
                    if (fetch == null || fetch(node))
                        await node.RefreshAsync(force, token, fetch != null);
                }
            }
            await Task.WhenAll(WorkerAsync(), WorkerAsync(), WorkerAsync());
        }
    }
}
