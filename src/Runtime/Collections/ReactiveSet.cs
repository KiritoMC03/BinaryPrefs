#nullable enable

using System.Collections;
using System.Collections.Generic;

// ReSharper disable once CheckNamespace
namespace Appegy.Storage
{
    internal class ReactiveSet<T> : ReactiveCollection, ISet<T>, IReadOnlyCollection<T>
    {
        private readonly HashSet<T> _set = new();

        protected override string ObjectName => nameof(ReactiveSet<T>);

        #region Mutable functionallity

        public void ExceptWith(IEnumerable<T> other)
        {
            ThrowIfDisposed();
            if (ReferenceEquals(other, this))
            {
                Clear();
                return;
            }

            var count = Count;
            _set.ExceptWith(other);
            if (Count != count)
                SetDirty();
        }

        public void IntersectWith(IEnumerable<T> other)
        {
            ThrowIfDisposed();
            var count = Count;
            _set.IntersectWith(other);
            if (Count != count)
                SetDirty();
        }

        public void SymmetricExceptWith(IEnumerable<T> other)
        {
            ThrowIfDisposed();
            if (ReferenceEquals(other, this))
            {
                Clear();
                return;
            }

            var changes = new HashSet<T>(other, _set.Comparer);
            if (changes.Count == 0)
                return;
            _set.SymmetricExceptWith(changes);
            SetDirty();
        }

        public void UnionWith(IEnumerable<T> other)
        {
            ThrowIfDisposed();
            var count = Count;
            _set.UnionWith(other);
            if (Count != count)
                SetDirty();
        }

        void ICollection<T>.Add(T item)
        {
            Add(item);
        }

        public bool Add(T item)
        {
            ThrowIfDisposed();
            var added = _set.Add(item);
            if (added)
                SetDirty();
            return added;
        }

        public override void Clear()
        {
            ThrowIfDisposed();
            var count = Count;
            _set.Clear();
            if (Count != count)
                SetDirty();
        }

        public bool Remove(T item)
        {
            ThrowIfDisposed();
            var removed = _set.Remove(item);
            if (removed)
                SetDirty();
            return removed;
        }

        #endregion

        #region Immutable functionallity

        public int Count => _set.Count;

        public bool IsReadOnly => IsDisposed || ((ISet<T>)_set).IsReadOnly;

        public IEnumerator<T> GetEnumerator()
        {
            return _set.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        public bool IsProperSubsetOf(IEnumerable<T> other)
        {
            return _set.IsProperSubsetOf(other);
        }

        public bool IsProperSupersetOf(IEnumerable<T> other)
        {
            return _set.IsProperSupersetOf(other);
        }

        public bool IsSubsetOf(IEnumerable<T> other)
        {
            return _set.IsSubsetOf(other);
        }

        public bool IsSupersetOf(IEnumerable<T> other)
        {
            return _set.IsSupersetOf(other);
        }

        public bool Overlaps(IEnumerable<T> other)
        {
            return _set.Overlaps(other);
        }

        public bool SetEquals(IEnumerable<T> other)
        {
            return _set.SetEquals(other);
        }

        public bool Contains(T item)
        {
            return _set.Contains(item);
        }

        public void CopyTo(T[] array, int arrayIndex)
        {
            _set.CopyTo(array, arrayIndex);
        }

        #endregion
    }
}