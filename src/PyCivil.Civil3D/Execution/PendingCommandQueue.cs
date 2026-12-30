using System.Collections.Concurrent;

namespace PyCivil.Civil3D.Execution;

/// <summary>
/// Thread-safe FIFO queue bridging Application-Context ribbon clicks to Document-Context execution.
/// </summary>
internal sealed class PendingCommandQueue
{
    private readonly ConcurrentQueue<ScriptExecutionRequest> _queue = new();

    public int Count => _queue.Count;

    public void Enqueue(ScriptExecutionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _queue.Enqueue(request);
    }

    public bool TryDequeue(out ScriptExecutionRequest? request) => _queue.TryDequeue(out request);

    public void Clear()
    {
        while (_queue.TryDequeue(out _))
        {
        }
    }
}
