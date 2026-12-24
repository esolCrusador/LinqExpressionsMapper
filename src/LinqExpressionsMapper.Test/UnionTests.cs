using System;
using System.Linq.Expressions;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Tests for <c>Union</c> — the alias of <c>InheritInit</c> ported from the
/// maintained Wisk.Common copy (Extensions/Linq/ExpressionUnionExtensions.cs),
/// whose call sites migrate unchanged.
/// </summary>
public class UnionTests
{
    private class EntityBase
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
    }

    private sealed class EntityChild : EntityBase
    {
        public string Extra { get; init; } = "";
    }

    private class ModelBase
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
    }

    private sealed class ModelChild : ModelBase
    {
        public string Extra { get; init; } = "";
    }

    private static readonly Expression<Func<EntityBase, ModelBase>> BaseInit =
        e => new ModelBase { Id = e.Id, Name = e.Name };

    private static readonly Expression<Func<EntityChild, ModelChild>> ChildInit =
        e => new ModelChild { Extra = e.Extra };

    private static readonly EntityChild Sample = new() { Id = 7, Name = "seven", Extra = "x" };

    [Trait("Category", "Fast")]
    [Fact]
    public void Union_CopiesBaseMembersNotInitializedByChild()
    {
        var model = ChildInit.Union(BaseInit).Compile()(Sample);

        model.Id.ShouldBe(7);
        model.Name.ShouldBe("seven");
        model.Extra.ShouldBe("x");
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void Union_MatchesInheritInit()
    {
        var viaUnion = ChildInit.Union(BaseInit).Compile()(Sample);
        var viaInheritInit = ChildInit.InheritInit(BaseInit).Compile()(Sample);

        viaUnion.Id.ShouldBe(viaInheritInit.Id);
        viaUnion.Name.ShouldBe(viaInheritInit.Name);
        viaUnion.Extra.ShouldBe(viaInheritInit.Extra);
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void Union_ChildInitializationWinsOverBase()
    {
        Expression<Func<EntityChild, ModelChild>> child = e => new ModelChild { Id = -1, Extra = e.Extra };

        var model = child.Union(BaseInit).Compile()(Sample);

        model.Id.ShouldBe(-1);        // child's own initialization wins
        model.Name.ShouldBe("seven"); // base member still copied
        model.Extra.ShouldBe("x");
    }
}
