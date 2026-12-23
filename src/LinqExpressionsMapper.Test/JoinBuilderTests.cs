using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Tests for the fluent <c>JoinTo</c> builder (port from the maintained
/// Wisk.Common copy): join flavors, duplicate keys, defaults and empties.
/// </summary>
public class JoinBuilderTests
{
    private sealed class Student
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
    }

    private sealed class Enrollment
    {
        public int StudentId { get; init; }
        public string Course { get; init; } = "";
    }

    private static List<Student> Students() => new()
    {
        new() { Id = 1, Name = "Ana" },
        new() { Id = 2, Name = "Ben" },
        new() { Id = 3, Name = "Cid" }
    };

    private static List<Enrollment> Enrollments() => new()
    {
        new() { StudentId = 1, Course = "Math" },
        new() { StudentId = 1, Course = "History" },
        new() { StudentId = 4, Course = "Art" }
    };

    [Trait("Category", "Fast")]
    [Fact]
    public void InnerJoin_PairsMatchedKeysOnly()
    {
        var result = Students().JoinTo(Enrollments())
            .LeftKey(s => s.Id)
            .RightKey(e => e.StudentId)
            .Join((s, e) => $"{s.Name}:{e.Course}")
            .ToList();

        result.ShouldBe(new[] { "Ana:Math", "Ana:History" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void InnerJoin_DuplicateKeys_ProduceGroupCrossProduct()
    {
        var left = new[] { ("L1", 1), ("L2", 1) };
        var right = new[] { ("R1", 1), ("R2", 1) };

        var result = left.JoinTo(right)
            .LeftKey(l => l.Item2)
            .RightKey(r => r.Item2)
            .Join((l, r) => $"{l.Item1}-{r.Item1}")
            .ToList();

        result.Count.ShouldBe(4);
        result.ShouldBeEquivalentTo(new List<string> { "L1-R1", "L1-R2", "L2-R1", "L2-R2" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void LeftJoin_UnmatchedLeft_UsesDefaultRight()
    {
        var result = Students().JoinTo(Enrollments())
            .LeftKey(s => s.Id)
            .RightKey(e => e.StudentId)
            .LeftJoin(new Enrollment { Course = "(none)" }, (s, e) => $"{s.Name}:{e!.Course}")
            .ToList();

        result.ShouldContain("Ana:Math");
        result.ShouldContain("Ana:History");
        result.ShouldContain("Ben:(none)");
        result.ShouldContain("Cid:(none)");
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void LeftJoin_HasRightFlag_ReportsMatchPresence()
    {
        var result = Students().JoinTo(Enrollments())
            .LeftKey(s => s.Id)
            .RightKey(e => e.StudentId)
            .LeftJoin((s, e, hasRight) => $"{s.Name}:{(hasRight ? e!.Course : "no-enrollment")}")
            .ToList();

        result.ShouldContain("Ana:Math");
        result.ShouldContain("Ben:no-enrollment");
        result.ShouldContain("Cid:no-enrollment");
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void RightJoin_UnmatchedRight_UsesDefaultLeft()
    {
        var result = Students().JoinTo(Enrollments())
            .LeftKey(s => s.Id)
            .RightKey(e => e.StudentId)
            .RightJoin(new Student { Name = "(ghost)" }, (s, e) => $"{s!.Name}:{e.Course}")
            .ToList();

        result.ShouldContain("Ana:Math");
        result.ShouldContain("(ghost):Art");
        result.ShouldNotContain("Ben:Math");
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void LeftGroupJoin_OneResultPerLeft_WithFullRightGroup()
    {
        var result = Students().JoinTo(Enrollments())
            .LeftKey(s => s.Id)
            .RightKey(e => e.StudentId)
            .LeftGroupJoin((s, group) => $"{s.Name}=[{string.Join(",", group.Select(e => e.Course))}]")
            .ToList();

        result.ShouldBe(new[] { "Ana=[Math,History]", "Ben=[]", "Cid=[]" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void FullOuterJoin_CoversMatchedLeftOnlyAndRightOnly()
    {
        var result = Students().JoinTo(Enrollments())
            .LeftKey(s => s.Id)
            .RightKey(e => e.StudentId)
            .FullOuterJoin((s, e) => $"{s?.Name ?? "(no-left)"}:{e?.Course ?? "(no-right)"}")
            .ToList();

        result.ShouldContain("Ana:Math");
        result.ShouldContain("Ana:History");
        result.ShouldContain("Ben:(no-right)");
        result.ShouldContain("Cid:(no-right)");
        result.ShouldContain("(no-left):Art");
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void EmptySequences_Behave()
    {
        var emptyStudents = new List<Student>();
        var emptyEnrollments = new List<Enrollment>();

        Students().JoinTo(emptyEnrollments)
            .LeftKey(s => s.Id).RightKey(e => e.StudentId)
            .Join((s, e) => s.Name)
            .ShouldBeEmpty();

        // Left join over an empty right side still yields one row per left element.
        Students().JoinTo(emptyEnrollments)
            .LeftKey(s => s.Id).RightKey(e => e.StudentId)
            .LeftJoin((s, e) => s.Name)
            .ShouldBe(new[] { "Ana", "Ben", "Cid" });

        emptyStudents.JoinTo(Enrollments())
            .LeftKey(s => s.Id).RightKey(e => e.StudentId)
            .FullOuterJoin((s, e) => e!.Course)
            .ToList()
            .ShouldBeEquivalentTo(new List<string> { "Math", "History", "Art" });
    }
}
