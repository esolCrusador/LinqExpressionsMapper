using System;
using System.Collections.Generic;
using System.Linq;

namespace LinqExpressionsMapper
{
    /// <summary>
    /// Fluent multi-way join builder over in-memory sequences. Entry point is
    /// <see cref="EnumerableJoinExtensions.JoinTo{TLeft, TRight}"/>:
    /// <c>source.JoinTo(right).LeftKey(l =&gt; ...).RightKey(r =&gt; ...)</c> followed by
    /// <c>Join</c>, <c>LeftJoin</c>, <c>RightJoin</c>, <c>LeftGroupJoin</c>,
    /// <c>FullOuterJoin</c> or <c>Merge()</c>.
    /// Ported from the maintained copy in Wisk.Common (Extensions/JoinBuilder.cs).
    /// </summary>
    public struct JoinBuilder<TLeft, TRight>
    {
        private readonly IEnumerable<TLeft> _left;
        private readonly IEnumerable<TRight> _right;

        internal JoinBuilder(IEnumerable<TLeft> left, IEnumerable<TRight> right)
        {
            _left = left;
            _right = right;
        }

        /// <summary>Sets the key selector for the left sequence.</summary>
        public JoinBuilderWithLeftKey<TLeft, TRight, TKey> LeftKey<TKey>(Func<TLeft, TKey> keySelector)
        {
            return new JoinBuilderWithLeftKey<TLeft, TRight, TKey>(_left, _right, keySelector);
        }
    }

    /// <summary>Join builder with the left key selector already bound.</summary>
    public struct JoinBuilderWithLeftKey<TLeft, TRight, TKey>
    {
        private readonly IEnumerable<TLeft> _left;
        private readonly IEnumerable<TRight> _right;
        private readonly Func<TLeft, TKey> _keySelector;

        internal JoinBuilderWithLeftKey(IEnumerable<TLeft> left, IEnumerable<TRight> right, Func<TLeft, TKey> keySelector)
        {
            _left = left;
            _right = right;
            _keySelector = keySelector;
        }

        /// <summary>Sets the key selector for the right sequence, completing the join definition.</summary>
        public JoinBuilder<TLeft, TRight, TKey> RightKey(Func<TRight, TKey> rightKeySelector)
        {
            return new JoinBuilder<TLeft, TRight, TKey>(_left, _right, _keySelector, rightKeySelector);
        }
    }

    /// <summary>Fully keyed join builder: pick a join flavor or <see cref="Merge"/>.</summary>
    public struct JoinBuilder<TLeft, TRight, TKey>
    {
        private readonly IEnumerable<TLeft> _left;
        private readonly IEnumerable<TRight> _right;
        private readonly Func<TLeft, TKey> _leftKeySelector;
        private readonly Func<TRight, TKey> _rightKeySelector;

        internal JoinBuilder(IEnumerable<TLeft> left, IEnumerable<TRight> right, Func<TLeft, TKey> keySelector, Func<TRight, TKey> rightKeySelector)
        {
            _left = left;
            _right = right;
            _leftKeySelector = keySelector;
            _rightKeySelector = rightKeySelector;
        }

        /// <summary>Inner join (same semantics as the BCL <c>Enumerable.Join</c>).</summary>
        public IEnumerable<TResult> Join<TResult>(Func<TLeft, TRight, TResult> getResult)
        {
            return Enumerable.Join(_left, _right, _leftKeySelector, _rightKeySelector, getResult);
        }

        /// <summary>
        /// Left join: every left element produces at least one result; unmatched
        /// left elements are paired with <paramref name="defaultRight"/>.
        /// </summary>
        public IEnumerable<TResult> LeftJoin<TResult>(TRight? defaultRight, Func<TLeft, TRight?, TResult> getResult)
        {
            return Enumerable.GroupJoin(_left, _right, _leftKeySelector, _rightKeySelector,
                    (left, rightEnumerable) => rightEnumerable.DefaultIfEmpty(defaultRight).Select(right => getResult(left, right)))
                .SelectMany(rs => rs);
        }

        /// <summary>Left join with <c>default(TRight)</c> for unmatched left elements.</summary>
        public IEnumerable<TResult> LeftJoin<TResult>(Func<TLeft, TRight?, TResult> getResult)
        {
            return LeftJoin(default, getResult);
        }

        /// <summary>Left join reporting whether a right element matched (<paramref name="getResult"/>'s third argument).</summary>
        public IEnumerable<TResult> LeftJoin<TResult>(TRight? defaultRight, Func<TLeft, TRight?, bool, TResult> getResult)
        {
            return Enumerable.GroupJoin(_left, _right, _leftKeySelector, _rightKeySelector,
                    (left, rightEnumerable) => rightEnumerable.Select(right => getResult(left, right, true)).DefaultIfEmpty(getResult(left, defaultRight, false)))
                .SelectMany(rs => rs);
        }

        /// <summary>Left join with <c>default(TRight)</c> for unmatched left elements.</summary>
        public IEnumerable<TResult> LeftJoin<TResult>(Func<TLeft, TRight?, bool, TResult> getResult)
        {
            return LeftJoin(default, getResult);
        }

        /// <summary>
        /// Right join: every right element produces at least one result; unmatched
        /// right elements are paired with <paramref name="defaultLeft"/>.
        /// </summary>
        public IEnumerable<TResult> RightJoin<TResult>(TLeft? defaultLeft, Func<TLeft?, TRight, TResult> getResult)
        {
            return Enumerable.GroupJoin(_right, _left, _rightKeySelector, _leftKeySelector,
                    (right, leftEnumerable) => leftEnumerable.DefaultIfEmpty(defaultLeft).Select(left => getResult(left, right)))
                .SelectMany(rs => rs);
        }

        /// <summary>Right join with <c>default(TLeft)</c> for unmatched right elements.</summary>
        public IEnumerable<TResult> RightJoin<TResult>(Func<TLeft?, TRight, TResult> getResult)
        {
            return RightJoin(default, getResult);
        }

        /// <summary>Full outer join: matched, left-only and right-only keys all produce results.</summary>
        public IEnumerable<TResult> FullOuterJoin<TResult>(TLeft? defaultLeft, TRight? defaultRight, Func<TLeft?, TRight?, TResult> getResult)
        {
            return EnumerableJoinExtensions.FullOuterGroupJoin(_left, _right, _leftKeySelector, _rightKeySelector,
                    (ls, rs) => ls.DefaultIfEmpty(defaultLeft).SelectMany(l => rs.DefaultIfEmpty(defaultRight).Select(r => getResult(l, r))))
                .SelectMany(r => r);
        }

        /// <summary>Full outer join with <c>default</c> values for unmatched sides.</summary>
        public IEnumerable<TResult> FullOuterJoin<TResult>(Func<TLeft?, TRight?, TResult> getResult)
        {
            return FullOuterJoin(default, default, getResult);
        }

        /// <summary>Group join: one result per left element, with its group of matching right elements.</summary>
        public IEnumerable<TResult> LeftGroupJoin<TResult>(Func<TLeft, IEnumerable<TRight>, TResult> getResult)
        {
            return _left.GroupJoin(_right, _leftKeySelector, _rightKeySelector, getResult);
        }

        /// <summary>
        /// Starts a key-based collection sync (create/update/delete callbacks)
        /// between the left ("existing") and right ("desired") sequences.
        /// See <see cref="MergeExecutor{TLeft, TRight, TKey}"/>.
        /// </summary>
        public MergeExecutor<TLeft, TRight, TKey> Merge()
        {
            return new MergeExecutor<TLeft, TRight, TKey>(_left, _right, _leftKeySelector, _rightKeySelector);
        }
    }
}
