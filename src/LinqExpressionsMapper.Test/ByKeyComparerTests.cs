using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Tests for <c>ByKeyComparer</c> (ported from the maintained Wisk.Common
/// copy): ordering by a derived key, and the throw on null models.
/// </summary>
public class ByKeyComparerTests
{
    private sealed class Student
    {
        public string LastName { get; init; } = "";
        public int Score { get; init; }
    }

    private static List<Student> Students() => new()
    {
        new() { LastName = "Young", Score = 70 },
        new() { LastName = "Adams", Score = 90 },
        new() { LastName = "Miller", Score = 70 },
        new() { LastName = "Baker", Score = 50 }
    };

    [Trait("Category", "Fast")]
    [Fact]
    public void OrderBy_WithByKeyComparer_SortsByStringKey()
    {
        var ordered = Students()
            .OrderBy(s => s, ByKeyComparer.For<Student>().Key(s => s.LastName))
            .Select(s => s.LastName)
            .ToList();

        ordered.ShouldBe(new[] { "Adams", "Baker", "Miller", "Young" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void ListSort_WithByKeyComparer_SortsByIntKey()
    {
        var students = Students();
        students.Sort(ByKeyComparer.For<Student>().Key(s => s.Score));

        students.Select(s => s.Score).ShouldBe(new[] { 50, 70, 70, 90 });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void Compare_ReportsLessEqualGreater()
    {
        var comparer = ByKeyComparer.For<Student>().Key(s => s.LastName);
        var adams = new Student { LastName = "Adams" };
        var adamsToo = new Student { LastName = "Adams" };
        var young = new Student { LastName = "Young" };

        comparer.Compare(adams, young).ShouldBeLessThan(0);
        comparer.Compare(adams, adamsToo).ShouldBe(0);
        comparer.Compare(young, adams).ShouldBeGreaterThan(0);
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void Compare_WithNullModel_Throws()
    {
        var comparer = ByKeyComparer.For<Student>().Key(s => s.LastName);
        var adams = new Student { LastName = "Adams" };

        Should.Throw<ArgumentException>(() => comparer.Compare(null, adams));
        Should.Throw<ArgumentException>(() => comparer.Compare(adams, null));
        Should.Throw<ArgumentException>(() => comparer.Compare(null, null));
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void DirectConstructor_MatchesBuilder()
    {
        var viaCtor = new ByKeyComparer<Student, string>(s => s.LastName);
        var viaBuilder = ByKeyComparer.For<Student>().Key(s => s.LastName);

        var a = Students()[0];
        var b = Students()[1];

        viaCtor.Compare(a, b).ShouldBe(viaBuilder.Compare(a, b));
    }
}
