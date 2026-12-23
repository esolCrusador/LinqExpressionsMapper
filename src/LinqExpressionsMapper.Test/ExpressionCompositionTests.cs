using System.Linq;
using System.Linq.Expressions;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Projection composition: ApplyExpressions (Invoke/InvokeEnumerable
/// placeholders), InheritInit, AddMemberInit and ResolveMemberInit.
/// </summary>
public class ExpressionCompositionTests
{
    [Fact]
    [Trait("Category", "Fast")]
    public void InheritInit_CopiesBaseMembersNotSetByChild()
    {
        Expression<Func<Course, CourseModel>> child = course => new CourseModel
        {
            Title = course.Title,
            EnrollmentsCount = course.Enrollments.Count,
        };

        var combined = child.InheritInit(Mapper.From<Course>().To<CourseBaseModel>().GetExpression());

        var course = TestData.Courses()[0];
        course.Enrollments = TestData.Students()[0].Enrollments.Where(e => e.CourseID == course.CourseID).ToList();

        var model = combined.Compile()(course);
        model.CourseId.ShouldBe(1050);          // copied from base projection
        model.Title.ShouldBe("Chemistry");      // child's own initialization wins
        model.EnrollmentsCount.ShouldBe(1);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void AddMemberInit_EnumerableMember_FromFilteredSourceMember()
    {
        Expression<Func<Student, StudentWithCoursesModel>> select = student => new StudentWithCoursesModel
        {
            StudentId = student.Id,
        };

        select = select.AddMemberInit(
            s => s.Enrollments.Where(e => e.Grade <= Grade.C).Select(e => e.Course),
            m => m.PositiveGradedCourses,
            Mapper.From<Course>().To<CourseModel>().GetExpression());

        var model = select.Compile()(TestData.Students()[0]);

        // Carson: Chemistry (A) and Microeconomics (B) are both <= C.
        model.PositiveGradedCourses.Select(c => c.Title).ShouldBe(new[] { "Chemistry", "Microeconomics" });
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void ApplyExpressions_InvokeEnumerable_InlinesNestedProjection()
    {
        Expression<Func<Student, StudentWithCoursesModel>> select = student => new StudentWithCoursesModel
        {
            StudentId = student.Id,
            Courses = Mapper.From<Course>().To<CourseModel>().GetExpression()
                .InvokeEnumerable(student.Enrollments.Select(e => e.Course)),
        };

        select = select.ApplyExpressions();
        var model = select.Compile()(TestData.Students()[1]);

        model.Courses.Select(c => c.Title).ShouldBe(new[] { "Chemistry", "Macroeconomics" });
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void ApplyExpressions_Invoke_InlinesSingleProjection()
    {
        Expression<Func<Student, StudentTopCourseModel>> select = student => new StudentTopCourseModel
        {
            StudentId = student.Id,
            TopCourse = Mapper.From<Course>().To<CourseModel>().GetExpression()
                .Invoke(student.Enrollments.First().Course),
        };

        select = select.ApplyExpressions();
        var model = select.Compile()(TestData.Students()[2]);

        model.TopCourse.Title.ShouldBe("Microeconomics");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void AddMemberInit_SingleMember_UsesSameSourceExpression()
    {
        Expression<Func<Student, CourseModel>> memberInit =
            s => Mapper.From<Course>().To<CourseModel>().GetExpression()
                .Invoke(s.Enrollments.First().Course);
        memberInit = memberInit.ApplyExpressions();

        Expression<Func<Student, StudentTopCourseModel>> select = student => new StudentTopCourseModel
        {
            StudentId = student.Id,
        };

        select = select.AddMemberInit(m => m.TopCourse, memberInit);
        var model = select.Compile()(TestData.Students()[3]);

        model.TopCourse.Title.ShouldBe("Chemistry");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void ResolveMemberInit_UsesSelfSelectingMemberType()
    {
        Expression<Func<Student, StudentWithCoursesModel>> select = student => new StudentWithCoursesModel
        {
            StudentId = student.Id,
        };

        select = select.ResolveMemberInit(
            s => s.Enrollments.Select(e => e.Course),
            m => m.PositiveGradedCourses);

        var model = select.Compile()(TestData.Students()[0]);

        model.PositiveGradedCourses.Select(c => c.Title).ShouldBe(new[] { "Chemistry", "Microeconomics" });
    }

    // ---- shared composition models (dest types are only read after compile) ----
    public class CourseBaseModel : ISelectExpression<Course, CourseBaseModel>
    {
        public int CourseId { get; set; }
        public string Title { get; set; } = string.Empty;

        public Expression<Func<Course, CourseBaseModel>> GetSelectExpression() =>
            course => new CourseBaseModel { CourseId = course.CourseID, Title = course.Title + "!" };
    }

    public class CourseModel : CourseBaseModel, ISelectExpression<Course, CourseModel>
    {
        public int EnrollmentsCount { get; set; }

        public new Expression<Func<Course, CourseModel>> GetSelectExpression() =>
            course => new CourseModel { CourseId = course.CourseID, Title = course.Title };
    }

    public class StudentWithCoursesModel
    {
        public int StudentId { get; set; }
        public IEnumerable<CourseModel> PositiveGradedCourses { get; set; } = Enumerable.Empty<CourseModel>();
        public IEnumerable<CourseModel> Courses { get; set; } = Enumerable.Empty<CourseModel>();
    }

    public class StudentTopCourseModel
    {
        public int StudentId { get; set; }
        public CourseModel TopCourse { get; set; } = null!;
    }
}
