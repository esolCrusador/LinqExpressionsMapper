using System.ComponentModel;
using System.Linq;
using System.Linq.Expressions;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Filter-expression composition (IFilterExpression.GetFilter()),
/// string-path dynamic sorting (Sort/ThenSort), and enum-to-string
/// expression building (including null/zero/delimiter overrides).
/// </summary>
public class FilterSortEnumTests
{
    [Fact]
    [Trait("Category", "Fast")]
    public void EmptyFilter_MatchesEveryStudent()
    {
        var filter = new StudentFilter();

        var result = TestData.Students().AsQueryable().Where(filter.GetFilter()).ToList();

        result.Count.ShouldBe(5);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void PopulatedFilter_CombinesSegmentsWithAnd()
    {
        var filter = new StudentFilter
        {
            ContainsInName = new[] { "a", "b" },
            EnrollmentMinDate = new DateTime(2002, 1, 1),
            MinCourses = 2,
            MaxCourses = 3,
        };

        var result = TestData.Students().AsQueryable().Where(filter.GetFilter()).Select(s => s.LastName).ToList();

        result.ShouldBe(new[] { "Alexander", "Barzdukas" });
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void SortAndThenSort_ByNestedMemberPath()
    {
        var result = TestData.Students().AsQueryable()
            .Sort("Enrollments.Count", ListSortDirection.Descending)
            .ThenSort("LastName", ListSortDirection.Ascending)
            .Select(s => s.LastName)
            .ToList();

        // Counts: Alexander/Alonso/Barzdukas have 2 enrollments, Anand/Li have 1.
        result.ShouldBe(new[] { "Alexander", "Alonso", "Barzdukas", "Anand", "Li" });
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Sort_MultipleKeyValuePairs()
    {
        var sorts = new[]
        {
            new KeyValuePair<string, ListSortDirection>("LastName", ListSortDirection.Descending),
        };

        var result = TestData.Students().AsQueryable().Sort(sorts).Select(s => s.LastName).ToList();

        result.ShouldBe(new[] { "Li", "Barzdukas", "Anand", "Alonso", "Alexander" });
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Sort_MultipleKeyValuePairs_SecondKeyContinuesOrdering()
    {
        var sorts = new[]
        {
            new KeyValuePair<string, ListSortDirection>("Enrollments.Count", ListSortDirection.Descending),
            new KeyValuePair<string, ListSortDirection>("LastName", ListSortDirection.Ascending),
        };

        var result = TestData.Students().AsQueryable().Sort(sorts).Select(s => s.LastName).ToList();

        result.ShouldBe(new[] { "Alexander", "Alonso", "Barzdukas", "Anand", "Li" });
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void EnumToString_NullableEnum_NullAndZeroOverrides()
    {
        var expr = EnumExpressionExtensions.GetEnumToStringExpression<Rating?>(
            e => e.ToString(), nullEnumString: "<none>", zeroEnumString: "unrated").Compile();

        expr(Rating.Great).ShouldBe("Great");
        expr(Rating.Good).ShouldBe("Good");
        expr((Rating)0).ShouldBe("unrated");
        expr(null).ShouldBe("<none>");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void EnumToString_DefaultNullIsNull_AndUnknownIsEmpty()
    {
        var expr = EnumExpressionExtensions.GetEnumToStringExpression<Rating?>(
            e => e.ToString()).Compile();

        expr(Rating.Poor).ShouldBe("Poor");
        expr(null).ShouldBeNull();
        expr((Rating)0).ShouldBe(string.Empty);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void EnumToString_FlagsEnum_CustomDelimiterAndZero()
    {
        var expr = EnumExpressionExtensions.GetEnumToStringExpression<Rights>(
            e => e.ToString(), zeroEnumString: "nothing", delimiter: "; ").Compile();

        // Flags are emitted in alphabetical order of their folded names
        // (existing lib behavior, kept in 4.x).
        expr(Rights.Read | Rights.Execute).ShouldBe("Execute; Read");
        expr(Rights.None).ShouldBe("nothing");
        expr(Rights.Write).ShouldBe("Write");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void EnumToString_ZeroMemberUsesItsNameByDefault()
    {
        var expr = EnumExpressionExtensions.GetEnumToStringExpression<Rights>(
            e => e.ToString()).Compile();

        expr((Rights)0).ShouldBe("None");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void EnumToString_UsedInsideProjection_GradeString()
    {
        Expression<Func<Enrollment, EnrollmentGradeModel>> select = enrollment => new EnrollmentGradeModel
        {
            EnrollmentId = enrollment.EnrollmentID,
        };

        select = select.AddMemberInit(
            e => e.Grade,
            m => m.GradeString,
            EnumExpressionExtensions.GetEnumToStringExpression<Grade?>(g => g.ToString()));

        var compiled = select.Compile();
        var enrollments = TestData.Students()[0].Enrollments;

        compiled(enrollments[0]).GradeString.ShouldBe("A");

        var ungraded = new Enrollment { EnrollmentID = 99, Grade = null };
        compiled(ungraded).GradeString.ShouldBeNull();
    }

    // ---- filter ported from the original samples -------------------------------
    public class StudentFilter : IFilterExpression<Student>
    {
        public string[]? ContainsInName { get; set; }
        public DateTime? EnrollmentMinDate { get; set; }
        public int? MinCourses { get; set; }
        public int? MaxCourses { get; set; }

        public IEnumerable<Expression<Func<Student, bool>>> GetFilterExpressions()
        {
            if (ContainsInName != null)
            {
                var containsFilters = ContainsInName.Select(c =>
                {
                    Expression<Func<Student, bool>> filter =
                        student => student.FirstMidName.Contains(c) || student.LastName.Contains(c);
                    return filter;
                });

                yield return containsFilters.Combine(Expression.OrElse);
            }

            if (EnrollmentMinDate.HasValue)
            {
                yield return student => student.EnrollmentDate >= EnrollmentMinDate.Value;
            }

            if (MinCourses.HasValue)
            {
                yield return student => student.Enrollments.Count >= MinCourses.Value;
            }

            if (MaxCourses.HasValue)
            {
                yield return student => student.Enrollments.Count <= MaxCourses.Value;
            }
        }
    }

    public enum Rating { Great = 5, Good = 10, Poor = 20 }

    [Flags]
    public enum Rights { None = 0, Read = 1, Write = 2, Execute = 4 }

    public class EnrollmentGradeModel
    {
        public int EnrollmentId { get; set; }
        public string GradeString { get; set; } = string.Empty;
    }
}
