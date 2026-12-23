using System.Linq;
using System.Linq.Expressions;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// IMultipleMappings: one container object implementing several mapping
/// contracts, registered at once with Mapper.RegisterAll (and implicitly
/// when passed to Mapper.Register).
/// </summary>
public class RegisterAllTests
{
    [Fact]
    [Trait("Category", "Fast")]
    public void RegisterAll_RegistersSelectPropertiesAndDynamicMappings()
    {
        Mapper.RegisterAll(new AllMappers());

        var select = Mapper.From<Student>().To<StudentSummary>().GetExpression().Compile();
        select(TestData.Students()[0]).FullName.ShouldBe("Carson Alexander");

        var mapped = Mapper.From(TestData.Courses()[0]).To<CourseDetails>().Map();
        mapped.Title.ShouldBe("Chemistry");

        var dynamic = Mapper.From<Enrollment>().To<EnrollmentSummary>().GetExpression().Compile();
        dynamic(TestData.Students()[0].Enrollments[0]).GradeText.ShouldBe("A");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Register_WithMultipleMappingsInstance_AlsoRegistersAll()
    {
        // Fresh dest types so this does not collide with the test above.
        // Casting picks one Register overload; the IMultipleMappings check
        // inside Register then registers every mapping the object provides.
        Mapper.Register((ISelectExpression<Student, StudentSummary2>)new AllMappers2());

        var select = Mapper.From<Student>().To<StudentSummary2>().GetExpression().Compile();
        select(TestData.Students()[1]).FullName.ShouldBe("Meredith Alonso");

        var mapped = Mapper.From(TestData.Courses()[1]).To<CourseDetails2>().Map();
        mapped.Title.ShouldBe("Microeconomics");
    }

    public class StudentSummary
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class CourseDetails
    {
        public string Title { get; set; } = string.Empty;
    }

    public class EnrollmentSummary
    {
        public string GradeText { get; set; } = string.Empty;
    }

    public class AllMappers : IMultipleMappings,
        ISelectExpression<Student, StudentSummary>,
        IPropertiesMapper<Course, CourseDetails>,
        ISelectDynamicExpression<Enrollment, EnrollmentSummary>
    {
        public Expression<Func<Student, StudentSummary>> GetSelectExpression() =>
            student => new StudentSummary { FullName = student.FirstMidName + " " + student.LastName };

        public void MapProperties(Course source, CourseDetails dest) =>
            dest.Title = source.Title;

        // Explicit: ISelectExpression<Student,...> above already provides a
        // public GetSelectExpression() with the same signature.
        Expression<Func<Enrollment, EnrollmentSummary>> ISelectExpression<Enrollment, EnrollmentSummary>.GetSelectExpression() =>
            enrollment => new EnrollmentSummary { GradeText = enrollment.Grade == null ? "none" : enrollment.Grade.Value.ToString() };
    }

    public class StudentSummary2
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class CourseDetails2
    {
        public string Title { get; set; } = string.Empty;
    }

    public class AllMappers2 : IMultipleMappings,
        ISelectExpression<Student, StudentSummary2>,
        IPropertiesMapper<Course, CourseDetails2>
    {
        public Expression<Func<Student, StudentSummary2>> GetSelectExpression() =>
            student => new StudentSummary2 { FullName = student.FirstMidName + " " + student.LastName };

        public void MapProperties(Course source, CourseDetails2 dest) =>
            dest.Title = source.Title;
    }
}
