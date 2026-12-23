namespace LinqExpressionsMapper.Test;

/// <summary>
/// ContosoUniversity-shaped seed data shared by the Fast tests.
/// Every test builds its own object graph so tests stay independent.
/// </summary>
public enum Grade { A, B, C, D, F }

public class Student
{
    public int Id { get; set; }
    public string FirstMidName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public DateTime EnrollmentDate { get; set; }
    public List<Enrollment> Enrollments { get; set; } = new();
}

public class Course
{
    public int CourseID { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Credits { get; set; }
    public List<Enrollment> Enrollments { get; set; } = new();
}

public class Enrollment
{
    public int EnrollmentID { get; set; }
    public int CourseID { get; set; }
    public int StudentId { get; set; }
    public Grade? Grade { get; set; }
    public Course Course { get; set; } = null!;
    public Student Student { get; set; } = null!;
}

public static class TestData
{
    public static List<Course> Courses() => new()
    {
        new Course { CourseID = 1050, Title = "Chemistry", Credits = 3 },
        new Course { CourseID = 4022, Title = "Microeconomics", Credits = 3 },
        new Course { CourseID = 4041, Title = "Macroeconomics", Credits = 4 },
    };

    public static List<Student> Students()
    {
        var chemistry = new Course { CourseID = 1050, Title = "Chemistry", Credits = 3 };
        var micro = new Course { CourseID = 4022, Title = "Microeconomics", Credits = 3 };
        var macro = new Course { CourseID = 4041, Title = "Macroeconomics", Credits = 4 };

        Enrollment Enroll(Student student, Course course, Grade? grade, int id) => new()
        {
            EnrollmentID = id,
            StudentId = student.Id,
            CourseID = course.CourseID,
            Grade = grade,
            Student = student,
            Course = course,
        };

        var carson = new Student { Id = 1, FirstMidName = "Carson", LastName = "Alexander", EnrollmentDate = new DateTime(2010, 9, 1) };
        carson.Enrollments.Add(Enroll(carson, chemistry, Grade.A, 1));
        carson.Enrollments.Add(Enroll(carson, micro, Grade.B, 2));

        var meredith = new Student { Id = 2, FirstMidName = "Meredith", LastName = "Alonso", EnrollmentDate = new DateTime(2012, 9, 1) };
        meredith.Enrollments.Add(Enroll(meredith, chemistry, Grade.B, 3));
        meredith.Enrollments.Add(Enroll(meredith, macro, Grade.F, 4));

        var arturo = new Student { Id = 3, FirstMidName = "Arturo", LastName = "Anand", EnrollmentDate = new DateTime(2013, 9, 1) };
        arturo.Enrollments.Add(Enroll(arturo, micro, Grade.C, 5));

        var gytis = new Student { Id = 4, FirstMidName = "Gytis", LastName = "Barzdukas", EnrollmentDate = new DateTime(2012, 9, 1) };
        gytis.Enrollments.Add(Enroll(gytis, chemistry, Grade.A, 6));
        gytis.Enrollments.Add(Enroll(gytis, macro, Grade.A, 7));

        var yan = new Student { Id = 5, FirstMidName = "Yan", LastName = "Li", EnrollmentDate = new DateTime(2012, 9, 1) };
        yan.Enrollments.Add(Enroll(yan, chemistry, Grade.D, 8));

        return new List<Student> { carson, meredith, arturo, gytis, yan };
    }
}
