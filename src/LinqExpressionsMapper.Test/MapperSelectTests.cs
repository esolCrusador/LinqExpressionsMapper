using System.Linq;
using System.Linq.Expressions;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Projection-expression resolution: Register + cache, self-selecting dest,
/// Using&lt;T&gt; auto-registration, dynamic (non-cached) factories,
/// parameterized selects, and Queryable.Project().
/// Each test uses its own dest type because Mapper's cache is a static
/// (TSource, TDest)-keyed registry shared by the whole test run.
/// </summary>
public class MapperSelectTests
{
    [Fact]
    [Trait("Category", "Fast")]
    public void Register_ThenFromToGetExpression_ProjectsStudents()
    {
        Mapper.Register(new StudentSummaryAMapper());

        Expression<Func<Student, StudentSummaryA>> expr =
            Mapper.From<Student>().To<StudentSummaryA>().GetExpression();

        var result = TestData.Students().AsQueryable().Select(expr).ToList();

        result.Count.ShouldBe(5);
        result[0].StudentId.ShouldBe(1);
        result[0].FullName.ShouldBe("Carson Alexander");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void DestImplementsISelectExpression_ResolvesViaActivator()
    {
        // No explicit registration: TDest itself is the select-expression container.
        Expression<Func<Student, StudentSummaryB>> expr =
            Mapper.From<Student>().To<StudentSummaryB>().GetExpression();

        var result = TestData.Students().AsQueryable().Select(expr).ToList();

        result[1].FullName.ShouldBe("Meredith Alonso");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void UsingSelectType_AutoRegistersOnFirstUse()
    {
        Expression<Func<Student, StudentSummaryC>> expr =
            Mapper.From<Student>().To<StudentSummaryC>().Using<StudentSummaryCMapper>().GetExpression();

        var result = TestData.Students().AsQueryable().Select(expr).ToList();

        result[2].FullName.ShouldBe("Arturo Anand");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void DynamicSelect_FactoryIsReinvokedOnEveryResolution()
    {
        var mapper = new DynamicStudentMapperD();
        Mapper.Register(mapper);

        // ISelectDynamicExpression: only the factory delegate is cached,
        // GetSelectExpression() runs again for every resolution.
        var first = Mapper.From<Student>().To<StudentSummaryD>().GetExpression().Compile();
        var second = Mapper.From<Student>().To<StudentSummaryD>().GetExpression().Compile();

        var student = TestData.Students()[0];
        first(student).CallNumber.ShouldBe(1);
        second(student).CallNumber.ShouldBe(2);
        mapper.CallCount.ShouldBe(2);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void ParameterizedSelect_WithParamProducesDifferentProjectionsPerParam()
    {
        var bang = Mapper.From<Course>().To<CourseTitleE>().WithParam("!").GetExpression().Compile();
        var question = Mapper.From<Course>().To<CourseTitleE>().WithParam("?").GetExpression().Compile();

        var course = TestData.Courses()[0];
        bang(course).Title.ShouldBe("Chemistry!");
        question(course).Title.ShouldBe("Chemistry?");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void ParameterizedSelect_WithParamAndUsing()
    {
        var expr = Mapper.From<Course>().To<CourseTitleF>()
            .WithParam("-x").Using<CourseTitleFMapper>().GetExpression().Compile();

        expr(TestData.Courses()[1]).Title.ShouldBe("Microeconomics-x");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void QueryableProject_To_RegisteredAndUsingConfiguration()
    {
        Mapper.Register(new StudentSummaryGMapper());

        var direct = TestData.Students().AsQueryable().Project().To<StudentSummaryG>().ToList();
        direct[0].FullName.ShouldBe("Carson Alexander");

        var viaUsing = TestData.Students().AsQueryable()
            .Project().To<StudentSummaryH>(p => p.Using<StudentSummaryHMapper>()).ToList();
        viaUsing[0].FullName.ShouldBe("Carson Alexander");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void QueryableProject_WithParam()
    {
        Mapper.Register(new CourseTitleIMapper());

        var result = TestData.Courses().AsQueryable()
            .Project().To<CourseTitleI>(c => c.WithParam(" (archived)")).ToList();

        result[0].Title.ShouldBe("Chemistry (archived)");
        result[1].Title.ShouldBe("Microeconomics (archived)");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void UnregisteredPair_ThrowsNotSupported()
    {
        Should.Throw<NotSupportedException>(
            () => Mapper.From<Student>().To<UnregisteredModel>().GetExpression());
    }

    // ---- A: registered ISelectExpression -----------------------------------
    public class StudentSummaryA
    {
        public int StudentId { get; set; }
        public string FullName { get; set; } = string.Empty;
    }

    public class StudentSummaryAMapper : ISelectExpression<Student, StudentSummaryA>
    {
        public Expression<Func<Student, StudentSummaryA>> GetSelectExpression() =>
            student => new StudentSummaryA
            {
                StudentId = student.Id,
                FullName = student.FirstMidName + " " + student.LastName,
            };
    }

    // ---- B: dest is its own select container -------------------------------
    public class StudentSummaryB : ISelectExpression<Student, StudentSummaryB>
    {
        public string FullName { get; set; } = string.Empty;

        public Expression<Func<Student, StudentSummaryB>> GetSelectExpression() =>
            student => new StudentSummaryB { FullName = student.FirstMidName + " " + student.LastName };
    }

    // ---- C: Using<TSelect> auto-registration --------------------------------
    public class StudentSummaryC
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class StudentSummaryCMapper : ISelectExpression<Student, StudentSummaryC>
    {
        public Expression<Func<Student, StudentSummaryC>> GetSelectExpression() =>
            student => new StudentSummaryC { FullName = student.FirstMidName + " " + student.LastName };
    }

    // ---- D: dynamic select ---------------------------------------------------
    public class StudentSummaryD
    {
        public int CallNumber { get; set; }
    }

    public class DynamicStudentMapperD : ISelectDynamicExpression<Student, StudentSummaryD>
    {
        public int CallCount { get; private set; }

        public Expression<Func<Student, StudentSummaryD>> GetSelectExpression()
        {
            var callNumber = ++CallCount;
            return student => new StudentSummaryD { CallNumber = callNumber };
        }
    }

    // ---- E/F/I: parameterized selects ----------------------------------------
    // Dest is its own parameterized select container (the CultureResolve shape).
    public class CourseTitleE : ISelectExpression<Course, CourseTitleE, string>
    {
        public string Title { get; set; } = string.Empty;

        public Expression<Func<Course, CourseTitleE>> GetSelectExpression(string suffix) =>
            course => new CourseTitleE { Title = course.Title + suffix };
    }

    public class CourseTitleF
    {
        public string Title { get; set; } = string.Empty;
    }

    public class CourseTitleFMapper : ISelectExpression<Course, CourseTitleF, string>
    {
        public Expression<Func<Course, CourseTitleF>> GetSelectExpression(string suffix) =>
            course => new CourseTitleF { Title = course.Title + suffix };
    }

    public class CourseTitleI
    {
        public string Title { get; set; } = string.Empty;
    }

    public class CourseTitleIMapper : ISelectExpression<Course, CourseTitleI, string>
    {
        public Expression<Func<Course, CourseTitleI>> GetSelectExpression(string suffix) =>
            course => new CourseTitleI { Title = course.Title + suffix };
    }

    // ---- G/H: Queryable.Project ----------------------------------------------
    public class StudentSummaryG
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class StudentSummaryGMapper : ISelectExpression<Student, StudentSummaryG>
    {
        public Expression<Func<Student, StudentSummaryG>> GetSelectExpression() =>
            student => new StudentSummaryG { FullName = student.FirstMidName + " " + student.LastName };
    }

    public class StudentSummaryH
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class StudentSummaryHMapper : ISelectExpression<Student, StudentSummaryH>
    {
        public Expression<Func<Student, StudentSummaryH>> GetSelectExpression() =>
            student => new StudentSummaryH { FullName = student.FirstMidName + " " + student.LastName };
    }

    public class UnregisteredModel
    {
        public string Anything { get; set; } = string.Empty;
    }
}
