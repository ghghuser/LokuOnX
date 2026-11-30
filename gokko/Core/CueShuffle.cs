namespace Gokko.Core;

/// <summary>順不同の選曲。全曲を一巡してから次の巡へ。巡の境目で同じ曲が続かない。</summary>
public sealed class CueShuffle
{
    private readonly string[] _files;
    private readonly Random _random;
    private readonly Queue<string> _queue = new();
    private string? _last;

    public CueShuffle(IEnumerable<string> files, Random random)
    {
        _files = files.ToArray();
        _random = random;
    }

    public int Count => _files.Length;

    /// <summary>次の曲。リストが空なら null。</summary>
    public string? Next()
    {
        if (_files.Length == 0) return null;
        if (_queue.Count == 0)
        {
            var order = (string[])_files.Clone();
            for (var i = order.Length - 1; i > 0; i--)
            {
                var j = _random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            if (order.Length > 1 && order[0] == _last) (order[0], order[^1]) = (order[^1], order[0]);
            foreach (var f in order) _queue.Enqueue(f);
        }
        _last = _queue.Dequeue();
        return _last;
    }
}
