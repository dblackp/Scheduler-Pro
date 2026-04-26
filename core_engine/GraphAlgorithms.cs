public static class GraphAlgorithms
{
    public static bool HasCycle(IEnumerable<int> taskIds, IReadOnlyList<Dependency> dependencies)
    {
        var adj = BuildAdjacency(taskIds, dependencies);
        var color = new Dictionary<int, int>();

        foreach (var node in adj.Keys)
        {
            if (!color.ContainsKey(node) && DfsHasCycle(node, adj, color))
            {
                return true;
            }
        }

        return false;
    }

    public static HashSet<int> KahnAvailable(IEnumerable<int> taskIds, IReadOnlyList<Dependency> dependencies)
    {
        var nodes = taskIds.Distinct().OrderBy(id => id).ToList();
        var inDegree = nodes.ToDictionary(id => id, _ => 0);

        foreach (var dep in dependencies)
        {
            if (inDegree.ContainsKey(dep.TaskId))
            {
                inDegree[dep.TaskId] += 1;
            }
        }

        var available = new HashSet<int>();
        foreach (var pair in inDegree)
        {
            if (pair.Value == 0)
            {
                available.Add(pair.Key);
            }
        }

        return available;
    }

    public static Dictionary<int, int> OutgoingCounts(IEnumerable<int> taskIds, IReadOnlyList<Dependency> dependencies)
    {
        var counts = taskIds.Distinct().ToDictionary(id => id, _ => 0);
        foreach (var dep in dependencies)
        {
            if (counts.ContainsKey(dep.DependsOnTaskId))
            {
                counts[dep.DependsOnTaskId] += 1;
            }
        }

        return counts;
    }

    private static Dictionary<int, List<int>> BuildAdjacency(IEnumerable<int> taskIds, IReadOnlyList<Dependency> dependencies)
    {
        var adj = taskIds.Distinct().ToDictionary(id => id, _ => new List<int>());

        foreach (var dep in dependencies)
        {
            if (!adj.ContainsKey(dep.DependsOnTaskId))
            {
                adj[dep.DependsOnTaskId] = new List<int>();
            }

            if (!adj.ContainsKey(dep.TaskId))
            {
                adj[dep.TaskId] = new List<int>();
            }

            adj[dep.DependsOnTaskId].Add(dep.TaskId);
        }

        return adj;
    }

    private static bool DfsHasCycle(int node, Dictionary<int, List<int>> adj, Dictionary<int, int> color)
    {
        color[node] = 1;

        foreach (var next in adj[node])
        {
            if (!color.TryGetValue(next, out var state))
            {
                if (DfsHasCycle(next, adj, color))
                {
                    return true;
                }
            }
            else if (state == 1)
            {
                return true;
            }
        }

        color[node] = 2;
        return false;
    }
}
