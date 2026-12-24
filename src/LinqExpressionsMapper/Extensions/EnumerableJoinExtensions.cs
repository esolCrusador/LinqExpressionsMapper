using System;
using System.Collections.Generic;
using System.Linq;

namespace LinqExpressionsMapper
{
    /// <summary>
    /// Join-family helpers backing <see cref="JoinBuilder{TLeft, TRight}"/> and
    /// <see cref="MergeExecutor{TLeft, TRight, TKey}"/>: the <c>JoinTo</c> entry
    /// point, positional <c>ZipMerge</c>, lookup-based <c>FullOuterGroupJoin</c>
    /// and the <c>TryFirst</c> helper. Ported from the maintained Wisk.Common
    /// copy (Extensions/EnumerableExtensions.cs, JoinBuilder.cs).
    /// </summary>
    public static class EnumerableJoinExtensions
    {
        /// <summary>
        /// Starts a fluent join/merge definition between this sequence (left)
        /// and <paramref name="right"/>: chain <c>.LeftKey(...).RightKey(...)</c>,
        /// then a join flavor or <c>.Merge()</c>.
        /// </summary>
        public static JoinBuilder<TLeft, TRight> JoinTo<TLeft, TRight>(this IEnumerable<TLeft> source, IEnumerable<TRight> right)
        {
            return new JoinBuilder<TLeft, TRight>(source, right);
        }

        /// <summary>
        /// Positional merge: pairs elements by index and returns a ready
        /// <see cref="MergeExecutor{TLeft, TRight, TKey}"/> keyed by that index —
        /// chain <c>.Create(...).Update(...).Delete(...)</c> and <c>Execute()</c>.
        /// </summary>
        public static MergeExecutor<KeyValuePair<int, TLeft>, KeyValuePair<int, TRight>, int> ZipMerge<TLeft, TRight>(this IEnumerable<TLeft> source, IEnumerable<TRight> right)
        {
            return source.Select((l, i) => new KeyValuePair<int, TLeft>(i, l))
                .JoinTo(right.Select((r, i) => new KeyValuePair<int, TRight>(i, r)))
                .LeftKey(kvp => kvp.Key)
                .RightKey(kvp => kvp.Key)
                .Merge();
        }

        /// <summary>
        /// Full outer group join: one result per key present on either side,
        /// with the (possibly empty) left and right groups for that key.
        /// </summary>
        public static IEnumerable<TResult> FullOuterGroupJoin<TLeft, TRight, TKey, TResult>(
            IEnumerable<TLeft> leftEnumerable,
            IEnumerable<TRight> rightEnumerable,
            Func<TLeft, TKey> leftKeySelector,
            Func<TRight, TKey> rightKeySelector,
            Func<IEnumerable<TLeft>, IEnumerable<TRight>, TResult> resultSelector,
            IEqualityComparer<TKey>? comparer = null)
        {
            if (comparer == null)
                comparer = EqualityComparer<TKey>.Default;

            ILookup<TKey, TLeft> leftLookup = leftEnumerable.ToLookup(leftKeySelector, comparer);
            ILookup<TKey, TRight> rightLookup = rightEnumerable.ToLookup(rightKeySelector, comparer);

            foreach (IGrouping<TKey, TLeft> left in leftLookup)
            {
                yield return resultSelector(left, rightLookup[left.Key]);
            }

            foreach (IGrouping<TKey, TRight> right in rightLookup.Where(right => !leftLookup.Contains(right.Key)))
            {
                yield return resultSelector(Enumerable.Empty<TLeft>(), right);
            }
        }

        /// <summary>Returns the first element when the sequence is non-empty; avoids the
        /// throwing <see cref="Enumerable.First{TSource}(IEnumerable{TSource})"/>.</summary>
        public static bool TryFirst<TElement>(this IEnumerable<TElement> source, out TElement? element)
        {
            using (IEnumerator<TElement> enumerator = source.GetEnumerator())
            {
                if (enumerator.MoveNext())
                {
                    element = enumerator.Current;
                    return true;
                }

                element = default;
                return false;
            }
        }
    }
}
