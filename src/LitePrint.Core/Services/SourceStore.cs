using SkiaSharp;

namespace LitePrint.Core;

/// <summary>本次会话的源位图缓存（已按 EXIF 摆正、未裁剪）。只在内存中，不写入磁盘或设置。</summary>
public sealed class SourceStore : IDisposable
{
    private readonly Dictionary<string, SKBitmap> _map = new();
    private readonly object _lock = new();
    private int _seq;

    public string Add(SKBitmap bitmap)
    {
        lock (_lock)
        {
            string id = "src-" + (++_seq).ToString("x");
            _map[id] = bitmap;
            return id;
        }
    }

    public SKBitmap? Get(string id)
    {
        lock (_lock)
        {
            return _map.TryGetValue(id, out var b) ? b : null;
        }
    }

    public bool Contains(string id)
    {
        lock (_lock) return _map.ContainsKey(id);
    }

    /// <summary>释放不再被当前状态/历史引用的位图，控制内存。</summary>
    public void Prune(ISet<string> inUse)
    {
        var toDispose = new List<SKBitmap>();
        lock (_lock)
        {
            foreach (var key in _map.Keys.Where(k => !inUse.Contains(k)).ToList())
            {
                toDispose.Add(_map[key]);
                _map.Remove(key);
            }
        }
        foreach (var b in toDispose) b.Dispose();
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var b in _map.Values) b.Dispose();
            _map.Clear();
        }
    }
}
