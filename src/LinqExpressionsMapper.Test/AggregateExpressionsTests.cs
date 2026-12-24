using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Tests for <c>AggregateExpressions</c> (ported from the maintained
/// Wisk.Common copy): left-associative folding of expression trees via a
/// result selector, parameter unification, and the single/empty edge cases.
/// </summary>
public class AggregateExpressionsTests
{
    private sealed class Person
    {
        public string Name { get; init; } = "";
        public int Age { get; init; }
        public int Score { get; init; }
    }

    private static List<Person> People() => new()
    {
        new() { Name = "Ana", Age = 20, Score = 40 },
        new() { Name = "Bob", Age = 15, Score = 95 },
        new() { Name = "Cid", Age = 30, Score = 10 },
        new() { Name = "Dee", Age = 12, Score = 20 }
    };

    [Trait("Category", "Fast")]
    [Fact]
    public void OrCombination_CompilesToSinglePredicate_AndFiltersQueryable()
    {
        Expression<Func<Person, bool>> adult = p => p.Age >= 18;
        Expression<Func<Person, bool>> bob = p => p.Name == "Bob";
        Expression<Func<Person, bool>> highScore = p => p.Score > 90;

        var combined = new List<Expression<Func<Person, bool>>> { adult, bob, highScore }
            .AggregateExpressions((a, b) => a || b);

        combined.Parameters.Count.ShouldBe(1);

        var names = People().AsQueryable().Where(combined).Select(p => p.Name).ToList();
        names.ShouldBe(new[] { "Ana", "Bob", "Cid" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void AndCombination_WorksToo()
    {
        Expression<Func<Person, bool>> adult = p => p.Age >= 18;
        Expression<Func<Person, bool>> passing = p => p.Score >= 40;

        var combined = new[] { adult, passing }.AggregateExpressions((a, b) => a && b);

        var names = People().AsQueryable().Where(combined).Select(p => p.Name).ToList();
        names.ShouldBe(new[] { "Ana" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void Fold_IsLeftAssociative()
    {
        Expression<Func<Person, int>> age = p => p.Age;
        Expression<Func<Person, int>> score = p => p.Score;

        // ((Age - Score) - Age) — right fold would give Age - (Score - Age).
        var combined = new[] { age, score, age }.AggregateExpressions((a, b) => a - b);

        var ana = People()[0]; // Age 20, Score 40 → (20 - 40) - 20 = -40
        combined.Compile()(ana).ShouldBe(-40);
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void ParamsOverload_FoldsGivenExpressions()
    {
        Expression<Func<Person, bool>> adult = p => p.Age >= 18;
        Expression<Func<Person, bool>> bob = p => p.Name == "Bob";

        var combined = AggregateExpressionExtensions.AggregateExpressions((a, b) => a || b, adult, bob);

        var names = People().AsQueryable().Where(combined).Select(p => p.Name).ToList();
        names.ShouldBe(new[] { "Ana", "Bob", "Cid" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void DifferentlyWrittenParameters_AreUnified()
    {
        Expression<Func<Person, bool>> byAge = person => person.Age >= 18;
        Expression<Func<Person, bool>> byName = someoneElseEntirely => someoneElseEntirely.Name == "Bob";

        var combined = new[] { byAge, byName }.AggregateExpressions((a, b) => a || b);

        combined.Parameters.Count.ShouldBe(1);
        combined.Compile()(People()[3]).ShouldBeFalse(); // Dee: 12 and not Bob
        combined.Compile()(People()[1]).ShouldBeTrue();  // Bob
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void SingleExpression_ReturnsItUnchanged()
    {
        Expression<Func<Person, bool>> only = p => p.Age >= 18;

        var result = new List<Expression<Func<Person, bool>>> { only }
            .AggregateExpressions((a, b) => a || b);

        result.ShouldBeSameAs(only);
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void EmptyList_Throws()
    {
        var empty = new List<Expression<Func<Person, bool>>>();

        Should.Throw<ArgumentOutOfRangeException>(() => empty.AggregateExpressions((a, b) => a || b));
    }
}
