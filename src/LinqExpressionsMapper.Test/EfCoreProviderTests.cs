using System.ComponentModel;
using System.Linq;
using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Testcontainers.PostgreSql;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Real-provider proof: projections registered with Mapper translate and execute
/// on a real EF Core provider. Following the repository Fast/Slow pattern: nested
/// <c>Fast</c> subclasses run on in-memory SQLite (no Docker), nested <c>Slow</c>
/// subclasses run the same tests on Testcontainers PostgreSQL, exercising Npgsql
/// SQL translation. Each test class instance gets a fresh database.
/// </summary>
public abstract class EfCoreProviderTests : IAsyncLifetime
{
    [Trait("Category", "Fast")]
    public class Fast : EfCoreProviderTests
    {
        private SqliteConnection? _connection;

        protected override async Task<DbContextOptions<SchoolDbContext>> CreateOptionsAsync()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            await _connection.OpenAsync();

            return new DbContextOptionsBuilder<SchoolDbContext>()
                .UseSqlite(_connection)
                .Options;
        }

        protected override ValueTask CleanupAsync() => _connection?.DisposeAsync() ?? default;
    }

    [Trait("Category", "Slow")]
    public class Slow : EfCoreProviderTests
    {
        private PostgreSqlContainer? _container;

        protected override async Task<DbContextOptions<SchoolDbContext>> CreateOptionsAsync()
        {
            _container = new PostgreSqlBuilder("postgres:16-alpine").Build();
            await _container.StartAsync();

            return new DbContextOptionsBuilder<SchoolDbContext>()
                .UseNpgsql(_container.GetConnectionString())
                .Options;
        }

        protected override ValueTask CleanupAsync() => _container?.DisposeAsync() ?? default;
    }

    private SchoolDbContext _context = null!;

    protected abstract Task<DbContextOptions<SchoolDbContext>> CreateOptionsAsync();

    protected virtual ValueTask CleanupAsync() => default;

    public async Task InitializeAsync()
    {
        _context = new SchoolDbContext(await CreateOptionsAsync());
        await _context.Database.EnsureCreatedAsync();

        var chemistry = new EfCourse { CourseID = 1050, Title = "Chemistry", Credits = 3 };
        var micro = new EfCourse { CourseID = 4022, Title = "Microeconomics", Credits = 3 };
        _context.Courses.AddRange(chemistry, micro);

        var carson = new EfStudent { Id = 1, FirstMidName = "Carson", LastName = "Alexander", EnrollmentDate = new DateTime(2010, 9, 1, 0, 0, 0, DateTimeKind.Utc) };
        carson.Enrollments.Add(new EfEnrollment { EnrollmentID = 1, StudentId = 1, CourseID = 1050, Grade = Grade.A, Student = carson, Course = chemistry });
        carson.Enrollments.Add(new EfEnrollment { EnrollmentID = 2, StudentId = 1, CourseID = 4022, Grade = Grade.B, Student = carson, Course = micro });

        var yan = new EfStudent { Id = 2, FirstMidName = "Yan", LastName = "Li", EnrollmentDate = new DateTime(2012, 9, 1, 0, 0, 0, DateTimeKind.Utc) };
        yan.Enrollments.Add(new EfEnrollment { EnrollmentID = 3, StudentId = 2, CourseID = 1050, Grade = Grade.D, Student = yan, Course = chemistry });

        _context.Students.AddRange(carson, yan);
        await _context.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await CleanupAsync();
    }

    [Fact]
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

    [Fact]
    public void Project_To_TranslatesParameterizedSelectWithAggregatedFilterAndSort()
    {
        Mapper.Register(new EfStudentBadgeMapper());

        Expression<Func<EfStudent, bool>> hasEnrollments = s => s.Enrollments.Count >= 1;
        Expression<Func<EfStudent, bool>> longFirstName = s => s.FirstMidName.Length > 2;

        var combined = new List<Expression<Func<EfStudent, bool>>> { hasEnrollments, longFirstName }
            .AggregateExpressions((a, b) => a && b);

        var result = _context.Students
            .Where(combined)
            .Sort("LastName", ListSortDirection.Descending)
            .Project().To<EfStudentBadge>(c => c.WithParam("!"))
            .ToList();

        result.Count.ShouldBe(2);
        result[0].StudentId.ShouldBe(2);
        result[0].Badge.ShouldBe("Li!");
        result[1].StudentId.ShouldBe(1);
        result[1].Badge.ShouldBe("Alexander!");
    }

    [Fact]
    public void Project_To_TranslatesAggregatedFilterSortAndNestedProjection()
    {
        Mapper.Register(new EfCourseSummaryMapper());
        Mapper.Register(new EfStudentWithCoursesMapper());

        Expression<Func<EfStudent, bool>> isLi = s => s.LastName == "Li";
        Expression<Func<EfStudent, bool>> hasTwoEnrollments = s => s.Enrollments.Count >= 2;

        var combined = new List<Expression<Func<EfStudent, bool>>> { isLi, hasTwoEnrollments }
            .AggregateExpressions((a, b) => a || b);

        var result = _context.Students
            .Where(combined)
            .Sort("Enrollments.Count", ListSortDirection.Descending)
            .ThenSort("LastName", ListSortDirection.Ascending)
            .Project().To<EfStudentWithCourses>()
            .ToList();

        result.Count.ShouldBe(2);
        result[0].StudentId.ShouldBe(1);
        result[0].Courses.Select(c => c.Title).ShouldBe(new[] { "Chemistry", "Microeconomics" });
        result[1].StudentId.ShouldBe(2);
        result[1].Courses.Select(c => c.Title).ShouldBe(new[] { "Chemistry" });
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

    public class EfStudentBadge
    {
        public int StudentId { get; set; }
        public string Badge { get; set; } = string.Empty;
    }

    public class EfStudentBadgeMapper : ISelectExpression<EfStudent, EfStudentBadge, string>
    {
        public Expression<Func<EfStudent, EfStudentBadge>> GetSelectExpression(string suffix) =>
            student => new EfStudentBadge { StudentId = student.Id, Badge = student.LastName + suffix };
    }
}
