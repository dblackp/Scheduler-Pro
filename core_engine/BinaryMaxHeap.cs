public sealed class BinaryMaxHeap<T>
{
    private readonly List<T> _items = new();
    private readonly IComparer<T> _comparer;

    public BinaryMaxHeap(IComparer<T> comparer)
    {
        _comparer = comparer;
    }

    public int Count => _items.Count;

    public void Push(T item)
    {
        _items.Add(item);
        HeapifyUp(_items.Count - 1);
    }

    public T Pop()
    {
        if (_items.Count == 0)
        {
            throw new InvalidOperationException("Heap is empty.");
        }

        var root = _items[0];
        var lastIndex = _items.Count - 1;
        _items[0] = _items[lastIndex];
        _items.RemoveAt(lastIndex);

        if (_items.Count > 0)
        {
            HeapifyDown(0);
        }

        return root;
    }

    private void HeapifyUp(int index)
    {
        while (index > 0)
        {
            var parent = (index - 1) / 2;
            if (_comparer.Compare(_items[index], _items[parent]) <= 0)
            {
                break;
            }

            (_items[parent], _items[index]) = (_items[index], _items[parent]);
            index = parent;
        }
    }

    private void HeapifyDown(int index)
    {
        while (true)
        {
            var left = (2 * index) + 1;
            var right = (2 * index) + 2;
            var largest = index;

            if (left < _items.Count && _comparer.Compare(_items[left], _items[largest]) > 0)
            {
                largest = left;
            }

            if (right < _items.Count && _comparer.Compare(_items[right], _items[largest]) > 0)
            {
                largest = right;
            }

            if (largest == index)
            {
                break;
            }

            (_items[index], _items[largest]) = (_items[largest], _items[index]);
            index = largest;
        }
    }
}
