using System;
using System.Collections.Generic;
using System.Linq;

namespace LinqExpressionsMapper
{
    /// <summary>
    /// Key-based collection sync executor, obtained from
    /// <c>source.JoinTo(right).LeftKey(...).RightKey(...).Merge()</c> (or
    /// <see cref="EnumerableJoinExtensions.ZipMerge{TLeft, TRight}"/> for positional sync).
    ///
    /// Semantics of <see cref="Execute"/> (ported unchanged from the maintained
    /// Wisk.Common copy):
    /// - matched pair: if <see cref="IsChanged"/> is not set, or returns true,
    ///   <see cref="Update"/>, <see cref="CreateOrUpdate"/> and
    ///   <see cref="DeleteOrUpdate"/> are **all** invoked (in that order);
    /// - left-only (missing in right): the element is appended to the
    ///   <c>missingInRight</c> list (when reachable), then <see cref="Delete"/>
    ///   and <see cref="DeleteOrUpdate"/> (with a default right) fire;
    /// - right-only (missing in left): the element is appended to the
    ///   <c>missingInLeft</c> list (when reachable), then <see cref="Create"/>
    ///   and <see cref="CreateOrUpdate"/> (with a default left) fire;
    /// - finally <see cref="CreateMany"/> / <see cref="DeleteMany"/> receive the
    ///   collected missing lists. Those lists are auto-created only when the
    ///   corresponding many-handler is set; caller-supplied lists passed to
    ///   <see cref="Execute"/> are always populated.
    /// </summary>
    public class MergeExecutor<TLeft, TRight, TKey>
    {
        private readonly IEnumerable<TLeft> _left;
        private readonly IEnumerable<TRight> _right;
        private readonly Func<TLeft, TKey> _leftKey;
        private readonly Func<TRight, TKey> _rightKey;

        private Action<TRight>? _create;
        private Action<TLeft, TRight>? _update;
        private Action<TLeft?, TRight>? _createOrUpdate;
        private Action<TLeft>? _delete;
        private Action<TLeft, TRight?>? _deleteOrUpdate;

        private Func<TLeft, TRight, bool>? _isChanged;

        private Action<IReadOnlyList<TRight>>? _createMany;
        private Action<IReadOnlyList<TLeft>>? _deleteMany;

        internal MergeExecutor(IEnumerable<TLeft> left, IEnumerable<TRight> right, Func<TLeft, TKey> leftKey, Func<TRight, TKey> rightKey)
        {
            _left = left;
            _right = right;
            _leftKey = leftKey;
            _rightKey = rightKey;
        }

        /// <summary>Gates the update-family callbacks: they fire only when this returns true for a matched pair.</summary>
        public MergeExecutor<TLeft, TRight, TKey> IsChanged(Func<TLeft?, TRight?, bool> isChanged)
        {
            _isChanged = isChanged;

            return this;
        }

        /// <summary>Called for each matched pair (when not gated out by <see cref="IsChanged"/>).</summary>
        public MergeExecutor<TLeft, TRight, TKey> Update(Action<TLeft, TRight> update)
        {
            _update = update;

            return this;
        }

        /// <summary>Called for each right-only element.</summary>
        public MergeExecutor<TLeft, TRight, TKey> Create(Action<TRight> create)
        {
            _create = create;

            return this;
        }

        /// <summary>Called once at the end with all right-only elements, if any handler/list collection applies.</summary>
        public MergeExecutor<TLeft, TRight, TKey> CreateMany(Action<IReadOnlyList<TRight>> createMany)
        {
            _createMany = createMany;

            return this;
        }

        /// <summary>Called for each left-only element.</summary>
        public MergeExecutor<TLeft, TRight, TKey> Delete(Action<TLeft> delete)
        {
            _delete = delete;

            return this;
        }

        /// <summary>
        /// Called for matched pairs (with both values) and for right-only elements
        /// (with a default left) — the classic "add or replace" hook.
        /// </summary>
        public MergeExecutor<TLeft, TRight, TKey> CreateOrUpdate(Action<TLeft?, TRight> createOrUpdate)
        {
            _createOrUpdate = createOrUpdate;

            return this;
        }

        /// <summary>
        /// Called for matched pairs (with both values) and for left-only elements
        /// (with a default right) — the classic "update or remove" hook.
        /// </summary>
        public MergeExecutor<TLeft, TRight, TKey> DeleteOrUpdate(Action<TLeft, TRight?> deleteOrUpdate)
        {
            _deleteOrUpdate = deleteOrUpdate;

            return this;
        }

        /// <summary>Called once at the end with all left-only elements, if any handler/list collection applies.</summary>
        public MergeExecutor<TLeft, TRight, TKey> DeleteMany(Action<IReadOnlyList<TLeft>> deleteMany)
        {
            _deleteMany = deleteMany;

            return this;
        }

        /// <summary>
        /// Runs the sync. Optionally collects left-only elements into
        /// <paramref name="missingInRight"/> and right-only elements into
        /// <paramref name="missingInLeft"/> (lists are created on demand when a
        /// many-handler is registered and no list was supplied).
        /// </summary>
        public void Execute(List<TLeft>? missingInRight = null, List<TRight>? missingInLeft = null)
        {
            var joinResult = EnumerableJoinExtensions.FullOuterGroupJoin(_left, _right, _leftKey, _rightKey,
                (leftResults, rightResults) =>
                    new
                    {
                        Entities = leftResults,
                        Models = rightResults
                    });

            if (missingInRight == null && _deleteMany != null)
                missingInRight = new List<TLeft>();

            if (missingInLeft == null && _createMany != null)
                missingInLeft = new List<TRight>();

            foreach (var pair in joinResult)
            {
                bool hasEntity = pair.Entities.TryFirst(out TLeft? entity);
                if (hasEntity)
                {
                    TLeft entityValue = entity ?? throw new ArgumentException(nameof(entity));
                    bool hasModel = pair.Models.TryFirst(out TRight? model);

                    if (hasModel)
                    {
                        TRight modelValue = model ?? throw new ArgumentException(nameof(model));
                        if (_isChanged == null || _isChanged(entityValue, modelValue))
                        {
                            _update?.Invoke(entityValue, modelValue);
                            _createOrUpdate?.Invoke(entityValue, modelValue);
                            _deleteOrUpdate?.Invoke(entityValue, modelValue);
                        }
                    }
                    else
                    {
                        missingInRight?.Add(entityValue);
                        _delete?.Invoke(entityValue);
                        _deleteOrUpdate?.Invoke(entityValue, default);
                    }
                }
                else
                {
                    foreach (TRight pairModel in pair.Models)
                    {
                        missingInLeft?.Add(pairModel);

                        _create?.Invoke(pairModel);
                        _createOrUpdate?.Invoke(default, pairModel);
                    }
                }
            }

            if (missingInLeft != null)
                _createMany?.Invoke(missingInLeft);

            if (missingInRight != null)
                _deleteMany?.Invoke(missingInRight);
        }
    }
}
