namespace Gokko.Core;

/// <summary>BGMリストの選曲。シャッフル＝全曲を一巡してから次の巡へ（巡の境目で同じ曲が続かない）。順番どおり＝リストの並びで、最後の次は先頭。</summary>
public sealed class CueShuffle
{
    private readonly string[] _files;
    private readonly Random _random;
    private readonly Queue<string> _queue = new();
    private string? _last;

    private readonly bool _sequential;

    public CueShuffle(IEnumerable<string> files, Random random, bool sequential = false)
    {
        _files = files.ToArray();
        _random = random;
        _sequential = sequential;
    }

    public int Count => _files.Length;

    /// <summary>次の曲。リストが空なら null。</summary>
    public string? Next()
    {
        if (_files.Length == 0) return null;
        if (_queue.Count == 0)
        {
            var order = (string[])_files.Clone();
            if (!_sequential)
            {
                for (var i = order.Length - 1; i > 0; i--)
                {
                    var j = _random.Next(i + 1);
                    (order[i], order[j]) = (order[j], order[i]);
                }
                if (order.Length > 1 && order[0] == _last) (order[0], order[^1]) = (order[^1], order[0]);
            }
            foreach (var f in order) _queue.Enqueue(f);
        }
        _last = _queue.Dequeue();
        return _last;
    }
}
