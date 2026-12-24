using System;
using System.Collections.Generic;

namespace LinqExpressionsMapper
{
    /// <summary>
    /// Compares models by a derived key using the key's default comparer —
    /// e.g. <c>list.OrderBy(x =&gt; x, ByKeyComparer.For&lt;T&gt;().Key(x =&gt; x.Name))</c>.
    /// Comparing a null model on either side throws <see cref="ArgumentException"/>.
    /// Ported from the maintained Wisk.Common copy (Extensions/ByKeyComparer.cs).
    /// </summary>
    public class ByKeyComparer<TModel, TKey> : Comparer<TModel>
    {
        private readonly Func<TModel, TKey> _keySelector;
        private readonly Comparer<TKey> _keyComparer;

        public ByKeyComparer(Func<TModel, TKey> keySelector)
        {
            _keyComparer = Comparer<TKey>.Default;
            _keySelector = keySelector;
        }

        public override int Compare(TModel? x, TModel? y)
        {
            if (x == null || y == null)
                throw new ArgumentException("Can't compare nulls");

            var xKey = _keySelector(x);
            var yKey = _keySelector(y);

            return _keyComparer.Compare(xKey, yKey);
        }
    }

    /// <summary>Entry point for <see cref="ByKeyComparer{TModel, TKey}"/>: <c>ByKeyComparer.For&lt;T&gt;().Key(selector)</c>.</summary>
    public static class ByKeyComparer
    {
        public static ByKeyComparerBuilder<TModel> For<TModel>() => new ByKeyComparerBuilder<TModel>();

        public struct ByKeyComparerBuilder<TModel>
        {
            public ByKeyComparer<TModel, TKey> Key<TKey>(Func<TModel, TKey> keySelector) =>
                new ByKeyComparer<TModel, TKey>(keySelector);
        }
    }
}
