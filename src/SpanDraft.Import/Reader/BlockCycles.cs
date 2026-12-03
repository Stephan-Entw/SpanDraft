namespace SpanDraft.Import.Reader;

internal sealed partial class CadExtraction
{
    private void MarkCycles()
    {
        int slots = blocks.Count + 2;
        var forward = new List<(int Target, int Entity)>?[slots];
        var reverse = new List<int>?[slots];

        for (int i = 0; i < entities.Count; i++)
            if (entities[i] is { Geometry: RawInsert { Reference: { Status: RawReferenceStatus.Resolved, Target: { } target } } } entity)
            {
                (forward[entity.Block.Value] ??= []).Add((target.Value, i));
                (reverse[target.Value] ??= []).Add(entity.Block.Value);
            }

        var visited = new bool[slots];
        var finished = new List<int>();
        var stack = new Stack<(int Node, int Edge)>();
        for (int root = 1; root < slots; root++)
        {
            if (visited[root] || forward[root] is null)
                continue;
            visited[root] = true;
            stack.Push((root, 0));
            while (stack.TryPop(out var frame))
            {
                token.ThrowIfCancellationRequested();
                if (forward[frame.Node] is not { } edges || frame.Edge == edges.Count)
                {
                    finished.Add(frame.Node);
                    continue;
                }

                stack.Push((frame.Node, frame.Edge + 1));
                int target = edges[frame.Edge].Target;
                if (!visited[target])
                {
                    visited[target] = true;
                    stack.Push((target, 0));
                }
            }
        }

        var component = new int[slots];
        var pending = new Stack<int>();
        for (int i = finished.Count - 1; i >= 0; i--)
        {
            int root = finished[i];
            if (component[root] != 0)
                continue;
            component[root] = root;
            pending.Push(root);
            while (pending.TryPop(out int node))
            {
                token.ThrowIfCancellationRequested();
                if (reverse[node] is not { } incoming)
                    continue;
                foreach (int previous in incoming)
                    if (component[previous] == 0)
                    {
                        component[previous] = root;
                        pending.Push(previous);
                    }
            }
        }

        for (int node = 1; node < slots; node++)
            if (forward[node] is { } edges)
                foreach (var edge in edges)
                {
                    if (component[node] != component[edge.Target])
                        continue;
                    var entity = entities[edge.Entity];
                    var insert = (RawInsert)entity.Geometry;
                    entities[edge.Entity] = entity with
                    {
                        Geometry = insert with { Reference = insert.Reference with { Status = RawReferenceStatus.Cyclic } },
                    };
                    Report(CadDiagnosticCode.CyclicReference, CadImpact.ReferenceUnresolved,
                        new(entity.Block, entity.Id), "The INSERT participates in a block reference cycle.", entity.Origin, entity.Location);
                }
    }
}
