using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using LinqExpressionsMapper.Extensions.LinqExpression.Visitors;

namespace LinqExpressionsMapper
{
    public static class AggregateExpressionExtensions
    {
        public static IEnumerable<Expression<Func<TSource, TResult>>> Concat<TSource, TAltSource, TResult>(this IEnumerable<Expression<Func<TSource, TResult>>> expressions, IEnumerable<Expression<Func<TAltSource, TResult>>> altSource)
            where TSource : TAltSource
        {
            if (typeof(TAltSource) == typeof(TSource))
            {
                return Enumerable.Concat(expressions, altSource.Cast<Expression<Func<TSource, TResult>>>());
            }
            return Enumerable.Concat(expressions, altSource.Select(exp => exp.CastParameter<TAltSource, TSource, TResult>()));
        }

        public static Expression<Func<TSource, TResult>> Combine<TSource, TResult>(this IEnumerable<Expression<Func<TSource, TResult>>> expresions, Func<Expression, Expression, Expression> combineOperator)
        {
            ParameterExpression parameter = null;
            Expression resultBody = null;
            foreach (var expression in expresions)
            {
                if (resultBody == null)
                {
                    resultBody = expression.Body;
                    parameter = expression.Parameters[0];
                }
                else
                {
                    Expression expressionBody = expression.Body;

                    ParameterExpression expressionParameter = expression.Parameters[0];

                    var rebinder = new ParameterRebinder(expressionParameter, parameter);
                    expressionBody = rebinder.Visit(expressionBody);

                    resultBody = combineOperator(resultBody, expressionBody);
                }
            }

            if (resultBody == null)
            {
                throw new ArgumentException("Expressions Enumerable is empty", "expresions");
            }

            return Expression.Lambda<Func<TSource, TResult>>(resultBody, parameter);
        }

        public static Expression<Func<TSource, TResult>> Combine<TSource, TResult>(this IEnumerable<Expression<Func<TSource, TResult>>> expresions, Expression<Func<TResult, TResult, TResult>> combineExpression)
        {
            if (!(combineExpression.Body is BinaryExpression))
            {
                throw new ArgumentException("Combine Expression is not binary expression", "combineExpression");
            }

            var operatorType = combineExpression.Body.NodeType;

            Func<Expression, Expression, BinaryExpression> combineOperator =
                (left, right) =>
                    Expression.MakeBinary(operatorType, left, right);

            return Combine(expresions, combineOperator);
        }

        /// <summary>
        /// Folds a list of expressions into one by repeatedly applying
        /// <paramref name="resultSelector"/> (left-associative):
        /// <c>AggregateExpressions((a, b) =&gt; a || b)</c> OR-combines predicate
        /// expressions into a single predicate over the first expression's parameter.
        /// A list with fewer than two expressions returns its first element
        /// (an empty list therefore throws). Ported from the maintained
        /// Wisk.Common copy (Extensions/Linq/AggregationExpressionExtensions.cs).
        /// </summary>
        public static Expression<Func<TSource, TResult>> AggregateExpressions<TSource, TResult>(
            this IReadOnlyList<Expression<Func<TSource, TResult>>> expressions,
            Expression<Func<TResult, TResult, TResult>> resultSelector)
        {
            if (expressions.Count < 2)
                return expressions[0];

            return expressions.Aggregate((Expression<Func<TSource, TResult>>?)null,
                (accumulate, expression) =>
                {
                    if (accumulate == null)
                        return expression;

                    var rebinder = new DictionaryExpressionRebinder(new Dictionary<Expression, Expression>
                    {
                        [resultSelector.Parameters[0]] = accumulate.Body,
                        [resultSelector.Parameters[1]] = expression.Body,
                        [expression.Parameters[0]] = accumulate.Parameters[0]
                    });

                    var expressionBody = rebinder.Visit(resultSelector.Body);
                    return Expression.Lambda<Func<TSource, TResult>>(
                        rebinder.Visit(expressionBody)!,
                        accumulate.Parameters[0]
                    );
                }
            )!;
        }

        /// <summary>
        /// Folds expressions passed as <paramref name="expressions"/> into one by
        /// repeatedly applying <paramref name="resultSelector"/> (left-associative).
        /// See the <see cref="AggregateExpressions{TSource, TResult}(IReadOnlyList{Expression{Func{TSource, TResult}}}, Expression{Func{TResult, TResult, TResult}})"/>
        /// overload.
        /// </summary>
        public static Expression<Func<TSource, TResult>> AggregateExpressions<TSource, TResult>(
            Expression<Func<TResult, TResult, TResult>> resultSelector,
            params Expression<Func<TSource, TResult>>[] expressions)
        {
            return AggregateExpressions(expressions, resultSelector);
        }

        public static Expression<Func<TSource, TResult>> Join<TSource, TResult>(this IEnumerable<Expression<Func<TSource, TResult>>> expresions, Expression<Func<TResult, TResult, TResult>> combineExpression)
        {
            if (!(combineExpression.Body is MethodCallExpression))
            {
                throw new ArgumentException("Combine Expression is not binary expression", "combineExpression");
            }

            var methodCall = (MethodCallExpression) combineExpression.Body;

            Func<Expression, Expression, MethodCallExpression> combineOperator =
                (left, right) => Expression.Call(methodCall.Method, left, right);

            return Combine(expresions, combineOperator);
        }
    }
}
