using System.Linq;
using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Real-provider proof: projections registered with Mapper translate and
/// execute on EF Core + SQLite (in-memory, no Docker, fully Fast tier).
/// </summary>
public class EfCoreSqliteTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SchoolDbContext _context;

    public EfCoreSqliteTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SchoolDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new SchoolDbContext(options);
        _context.Database.EnsureCreated();

        var chemistry = new EfCourse { CourseID = 1050, Title = "Chemistry", Credits = 3 };
        var micro = new EfCourse { CourseID = 4022, Title = "Microeconomics", Credits = 3 };
        _context.Courses.AddRange(chemistry, micro);

        var carson = new EfStudent { Id = 1, FirstMidName = "Carson", LastName = "Alexander", EnrollmentDate = new DateTime(2010, 9, 1) };
        carson.Enrollments.Add(new EfEnrollment { EnrollmentID = 1, StudentId = 1, CourseID = 1050, Grade = Grade.A, Student = carson, Course = chemistry });
        carson.Enrollments.Add(new EfEnrollment { EnrollmentID = 2, StudentId = 1, CourseID = 4022, Grade = Grade.B, Student = carson, Course = micro });

        var yan = new EfStudent { Id = 2, FirstMidName = "Yan", LastName = "Li", EnrollmentDate = new DateTime(2012, 9, 1) };
        yan.Enrollments.Add(new EfEnrollment { EnrollmentID = 3, StudentId = 2, CourseID = 1050, Grade = Grade.D, Student = yan, Course = chemistry });

        _context.Students.AddRange(carson, yan);
        _context.SaveChanges();
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Project_To_TranslatesFlatProjectionToSql()
    {
        Mapper.Register(new EfStudentSummaryMapper());

        var result = _context.Students
            .Where(s => s.LastName.Contains("a"))
            .Project().To<EfStudentSummary>()
            .OrderBy(s => s.StudentId)
            .ToList();

        result.Count.ShouldBe(1);
        result[0].FullName.ShouldBe("Carson Alexander");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Project_To_TranslatesNestedCollectionProjection()
    {
        Mapper.Register(new EfCourseSummaryMapper());
        Mapper.Register(new EfStudentWithCoursesMapper());

        var result = _context.Students
            .Project().To<EfStudentWithCourses>()
            .OrderBy(s => s.StudentId)
            .ToList();

        result.Count.ShouldBe(2);
        result[0].Courses.Select(c => c.Title).ShouldBe(new[] { "Chemistry", "Microeconomics" });
        result[1].Courses.Select(c => c.Title).ShouldBe(new[] { "Chemistry" });
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    public class SchoolDbContext : DbContext
    {
        public SchoolDbContext(DbContextOptions<SchoolDbContext> options) : base(options) { }

        public DbSet<EfStudent> Students => Set<EfStudent>();
        public DbSet<EfCourse> Courses => Set<EfCourse>();
        public DbSet<EfEnrollment> Enrollments => Set<EfEnrollment>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<EfStudent>().HasKey(s => s.Id);
            modelBuilder.Entity<EfCourse>().HasKey(c => c.CourseID);
            modelBuilder.Entity<EfEnrollment>().HasKey(e => e.EnrollmentID);

            modelBuilder.Entity<EfStudent>()
                .HasMany(s => s.Enrollments).WithOne(e => e.Student)
                .HasForeignKey(e => e.StudentId);
            modelBuilder.Entity<EfCourse>()
                .HasMany(c => c.Enrollments).WithOne(e => e.Course)
                .HasForeignKey(e => e.CourseID);
        }
    }

    public class EfStudent
    {
        public int Id { get; set; }
        public string FirstMidName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public DateTime EnrollmentDate { get; set; }
        public List<EfEnrollment> Enrollments { get; set; } = new();
    }

    public class EfCourse
    {
        public int CourseID { get; set; }
        public string Title { get; set; } = string.Empty;
        public int Credits { get; set; }
        public List<EfEnrollment> Enrollments { get; set; } = new();
    }

    public class EfEnrollment
    {
        public int EnrollmentID { get; set; }
        public int CourseID { get; set; }
        public int StudentId { get; set; }
        public Grade? Grade { get; set; }
        public EfStudent Student { get; set; } = null!;
        public EfCourse Course { get; set; } = null!;
    }

    public class EfStudentSummary
    {
        public int StudentId { get; set; }
        public string FullName { get; set; } = string.Empty;
    }

    public class EfStudentSummaryMapper : ISelectExpression<EfStudent, EfStudentSummary>
    {
        public Expression<Func<EfStudent, EfStudentSummary>> GetSelectExpression() =>
            student => new EfStudentSummary
            {
                StudentId = student.Id,
                FullName = student.FirstMidName + " " + student.LastName,
            };
    }

    public class EfCourseSummary
    {
        public int CourseId { get; set; }
        public string Title { get; set; } = string.Empty;
    }

    public class EfCourseSummaryMapper : ISelectExpression<EfCourse, EfCourseSummary>
    {
        public Expression<Func<EfCourse, EfCourseSummary>> GetSelectExpression() =>
            course => new EfCourseSummary { CourseId = course.CourseID, Title = course.Title };
    }

    public class EfStudentWithCourses
    {
        public int StudentId { get; set; }
        public IEnumerable<EfCourseSummary> Courses { get; set; } = Enumerable.Empty<EfCourseSummary>();
    }

    public class EfStudentWithCoursesMapper : ISelectExpression<EfStudent, EfStudentWithCourses>
    {
        public Expression<Func<EfStudent, EfStudentWithCourses>> GetSelectExpression()
        {
            Expression<Func<EfStudent, EfStudentWithCourses>> select = student => new EfStudentWithCourses
            {
                StudentId = student.Id,
                Courses = Mapper.From<EfCourse>().To<EfCourseSummary>().GetExpression()
                    .InvokeEnumerable(student.Enrollments.Select(e => e.Course)),
            };

            return select.ApplyExpressions();
        }
    }
}
