using System.Collections.Generic;
using System.Linq.Expressions;

namespace LinqExpressionsMapper.Extensions.LinqExpression.Visitors
{
    /// <summary>
    /// Replaces every expression present as a key in the rebind map with its
    /// mapped target during a visit. Generalization of <see cref="ExpressionRebinder"/>
    /// (single parameter) used by <c>AggregateExpressionExtensions.AggregateExpressions</c>.
    /// Ported from the maintained Wisk.Common copy (Rebinders/ExpressionRebinder.cs).
    /// </summary>
    internal class DictionaryExpressionRebinder : ExpressionVisitor
    {
        private readonly Dictionary<Expression, Expression> _rebindMap;

        public DictionaryExpressionRebinder(Dictionary<Expression, Expression> rebindMap)
        {
            _rebindMap = rebindMap;
        }

        public DictionaryExpressionRebinder(Expression from, Expression to)
            : this(new Dictionary<Expression, Expression> { [from] = to })
        {
        }

        public override Expression? Visit(Expression? node)
        {
            if (node == null)
                return null;

            if (_rebindMap.TryGetValue(node, out var target))
                return target;

            return base.Visit(node);
        }
    }
}
