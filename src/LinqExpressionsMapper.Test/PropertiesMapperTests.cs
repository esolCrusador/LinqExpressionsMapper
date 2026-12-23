using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// In-memory properties mapping: IPropertiesMapper resolution through
/// Mapper.From(source).To&lt;TDest&gt;() and Enumerable.Map().To&lt;TDest&gt;().
/// </summary>
public class PropertiesMapperTests
{
    [Fact]
    [Trait("Category", "Fast")]
    public void RegisterPropertiesMapper_MapSingleAndImplicitConversion()
    {
        Mapper.Register(new StudentDetailsAMapper());

        var student = TestData.Students()[0];

        var mapped = Mapper.From(student).To<StudentDetailsA>().Map();
        mapped.FullName.ShouldBe("Carson Alexander");
        mapped.EnrollmentYear.ShouldBe(2010);

        // Implicit conversion operator on the builder.
        StudentDetailsA implicitMapped = Mapper.From(student).To<StudentDetailsA>();
        implicitMapped.FullName.ShouldBe("Carson Alexander");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void DestImplementsIPropertiesMapper_UsedWithoutRegistration()
    {
        var student = TestData.Students()[1];

        var mapped = Mapper.From(student).To<StudentDetailsB>().Map();

        mapped.FullName.ShouldBe("Meredith Alonso");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void EnumerableMap_To_MapsWholeSequence()
    {
        Mapper.Register(new StudentDetailsCMapper());

        var result = TestData.Students().Map().To<StudentDetailsC>().ToList();

        result.Count.ShouldBe(5);
        result[2].FullName.ShouldBe("Arturo Anand");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void EnumerableMap_To_UsingConfiguration()
    {
        var result = TestData.Students().Map()
            .To<StudentDetailsD>(m => m.Using<StudentDetailsDMapper>()).ToList();

        result[3].FullName.ShouldBe("Gytis Barzdukas");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void MapIntoExistingDestination_AndUsingVariant()
    {
        var student = TestData.Students()[4];
        var existing = new StudentDetailsE { FullName = "placeholder" };

        var returned = Mapper.From(student).To(existing).Map();

        returned.ShouldBeSameAs(existing);
        existing.FullName.ShouldBe("Yan Li");

        var viaUsing = Mapper.From(student).To(new StudentDetailsF()).Using<StudentDetailsFMapper>().Map();
        viaUsing.FullName.ShouldBe("Yan Li");
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void UnregisteredPropertiesMapping_ThrowsNotSupported()
    {
        var student = TestData.Students()[0];

        Should.Throw<NotSupportedException>(
            () => Mapper.From(student).To<UnmappedModel>().Map());
    }

    // ---- A: registered IPropertiesMapper --------------------------------------
    public class StudentDetailsA
    {
        public string FullName { get; set; } = string.Empty;
        public int EnrollmentYear { get; set; }
    }

    public class StudentDetailsAMapper : IPropertiesMapper<Student, StudentDetailsA>
    {
        public void MapProperties(Student source, StudentDetailsA dest)
        {
            dest.FullName = source.FirstMidName + " " + source.LastName;
            dest.EnrollmentYear = source.EnrollmentDate.Year;
        }
    }

    // ---- B: dest is its own mapper ---------------------------------------------
    public class StudentDetailsB : IPropertiesMapper<Student, StudentDetailsB>
    {
        public string FullName { get; set; } = string.Empty;

        public void MapProperties(Student source, StudentDetailsB dest) =>
            dest.FullName = source.FirstMidName + " " + source.LastName;
    }

    // ---- C/D: enumerable mapping -----------------------------------------------
    public class StudentDetailsC
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class StudentDetailsCMapper : IPropertiesMapper<Student, StudentDetailsC>
    {
        public void MapProperties(Student source, StudentDetailsC dest) =>
            dest.FullName = source.FirstMidName + " " + source.LastName;
    }

    public class StudentDetailsD
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class StudentDetailsDMapper : IPropertiesMapper<Student, StudentDetailsD>
    {
        public void MapProperties(Student source, StudentDetailsD dest) =>
            dest.FullName = source.FirstMidName + " " + source.LastName;
    }

    // ---- E/F: map into existing dest --------------------------------------------
    public class StudentDetailsE : IPropertiesMapper<Student, StudentDetailsE>
    {
        public string FullName { get; set; } = string.Empty;

        public void MapProperties(Student source, StudentDetailsE dest) =>
            dest.FullName = source.FirstMidName + " " + source.LastName;
    }

    public class StudentDetailsF
    {
        public string FullName { get; set; } = string.Empty;
    }

    public class StudentDetailsFMapper : IPropertiesMapper<Student, StudentDetailsF>
    {
        public void MapProperties(Student source, StudentDetailsF dest) =>
            dest.FullName = source.FirstMidName + " " + source.LastName;
    }

    public class UnmappedModel
    {
        public string Anything { get; set; } = string.Empty;
    }
}
