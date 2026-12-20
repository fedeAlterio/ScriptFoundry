namespace ScriptFoundry;

internal sealed class CompilationImageCache
{
    private readonly int _capacity;
    private readonly Dictionary<ScriptId, byte[]> _images = new();
    private readonly Queue<ScriptId> _insertionOrder = new();
    private readonly object _lock = new();

    public CompilationImageCache(int capacity)
    {
        _capacity = capacity;
    }

    public int Count => GetCachedImageCount();

    public byte[]? Find(ScriptId scriptId)
    {
        lock (_lock)
        {
            _images.TryGetValue(scriptId, out var image);

            return image;
        }
    }

    public void Store(ScriptId scriptId, byte[] image)
    {
        lock (_lock)
        {
            var shouldSkip = _capacity == 0 || _images.ContainsKey(scriptId);
            if (shouldSkip)
            {
                return;
            }

            EvictOldestImages();
            _images.Add(scriptId, image);
            _insertionOrder.Enqueue(scriptId);
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _images.Clear();
            _insertionOrder.Clear();
        }
    }

    private void EvictOldestImages()
    {
        while (_images.Count >= _capacity)
        {
            _images.Remove(_insertionOrder.Dequeue());
        }
    }

    private int GetCachedImageCount()
    {
        lock (_lock)
        {
            return _images.Count;
        }
    }
}
