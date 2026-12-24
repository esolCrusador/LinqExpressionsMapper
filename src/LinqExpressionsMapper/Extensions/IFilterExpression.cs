using System;
using System.Collections.Generic;
using System.Linq.Expressions;

namespace LinqExpressionsMapper
{
    public interface IFilterExpression<TEntity>
    {
        IEnumerable<Expression<Func<TEntity, bool>>> GetFilterExpressions();
    }

    public interface IAltFilterExpression<TEntity>
    {
        IEnumerable<Expression<Func<TEntity, bool>>> GetFilterExpressions();
    }
}
