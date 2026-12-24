using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace LinqExpressionsMapper.Test;

/// <summary>
/// Tests for the <c>Merge()</c> collection-sync executor (port from the
/// maintained Wisk.Common copy), pinning its exact callback semantics:
/// matched pairs fire Update + CreateOrUpdate + DeleteOrUpdate (gated by
/// IsChanged when set); missing sides fire Create/Delete plus the
/// OrUpdate hook with a default counterpart.
/// </summary>
public class MergeExecutorTests
{
    private sealed class Role
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
    }

    private sealed class UserRole
    {
        public int UserId { get; init; }
        public int RoleId { get; init; }
    }

    private static LinqExpressionsMapper.MergeExecutor<Role, Role, int> MergeRoles(List<Role> existing, List<Role> desired)
    {
        return existing.JoinTo(desired).LeftKey(r => r.Id).RightKey(r => r.Id).Merge();
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void MatchedPair_FiresUpdateCreateOrUpdateAndDeleteOrUpdate_InOrder()
    {
        var calls = new List<string>();
        var existing = new List<Role> { new() { Id = 1, Name = "old" } };
        var desired = new List<Role> { new() { Id = 1, Name = "new" } };

        MergeRoles(existing, desired)
            .Update((e, d) => calls.Add($"update:{e.Name}->{d.Name}"))
            .CreateOrUpdate((e, d) => calls.Add(e == null ? "cou:create" : "cou:update"))
            .DeleteOrUpdate((e, d) => calls.Add(d == null ? "dou:delete" : "dou:update"))
            .Execute();

        calls.ShouldBe(new[] { "update:old->new", "cou:update", "dou:update" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void IsChangedFalse_SuppressesAllUpdateFamilyCallbacks()
    {
        var calls = new List<string>();
        var existing = new List<Role> { new() { Id = 1, Name = "same" } };
        var desired = new List<Role> { new() { Id = 1, Name = "same" } };

        MergeRoles(existing, desired)
            .IsChanged((e, d) => e!.Name != d!.Name)
            .Update((e, d) => calls.Add("update"))
            .CreateOrUpdate((e, d) => calls.Add("cou"))
            .DeleteOrUpdate((e, d) => calls.Add("dou"))
            .Execute();

        calls.ShouldBeEmpty();
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void RightOnly_FiresCreateAndCreateOrUpdateWithNullLeft_AndCollectsMissing()
    {
        var calls = new List<string>();
        var created = new List<Role>();
        var existing = new List<Role>();
        var desired = new List<Role> { new() { Id = 2, Name = "new-role" } };

        MergeRoles(existing, desired)
            .Create(r => calls.Add($"create:{r.Name}"))
            .CreateOrUpdate((e, d) => calls.Add(e == null ? "cou:null-left" : "cou:update"))
            .CreateMany(list => created.AddRange(list))
            .Execute();

        calls.ShouldBe(new[] { "create:new-role", "cou:null-left" });
        created.Select(r => r.Name).ShouldBe(new[] { "new-role" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void LeftOnly_FiresDeleteAndDeleteOrUpdateWithNullRight_AndCollectsMissing()
    {
        var calls = new List<string>();
        var deleted = new List<Role>();
        var existing = new List<Role> { new() { Id = 3, Name = "stale" } };
        var desired = new List<Role>();

        MergeRoles(existing, desired)
            .Delete(r => calls.Add($"delete:{r.Name}"))
            .DeleteOrUpdate((e, d) => calls.Add(d == null ? "dou:null-right" : "dou:update"))
            .DeleteMany(list => deleted.AddRange(list))
            .Execute();

        calls.ShouldBe(new[] { "delete:stale", "dou:null-right" });
        deleted.Select(r => r.Name).ShouldBe(new[] { "stale" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void Execute_CallerSuppliedLists_PopulatedEvenWithoutManyHandlers()
    {
        var existing = new List<Role> { new() { Id = 1, Name = "keep" }, new() { Id = 2, Name = "drop" } };
        var desired = new List<Role> { new() { Id = 1, Name = "keep" }, new() { Id = 3, Name = "add" } };
        var missingInRight = new List<Role>();
        var missingInLeft = new List<Role>();

        // NOTE: no CreateMany/DeleteMany handlers — caller lists still collect.
        MergeRoles(existing, desired).Execute(missingInRight, missingInLeft);

        missingInRight.Select(r => r.Name).ShouldBe(new[] { "drop" });
        missingInLeft.Select(r => r.Name).ShouldBe(new[] { "add" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void CreateManyDeleteMany_ReceiveFullMissingLists()
    {
        List<Role>? created = null;
        List<Role>? deleted = null;
        var existing = new List<Role>
        {
            new() { Id = 1, Name = "keep" },
            new() { Id = 2, Name = "drop-a" },
            new() { Id = 3, Name = "drop-b" }
        };
        var desired = new List<Role>
        {
            new() { Id = 1, Name = "keep" },
            new() { Id = 4, Name = "add-a" },
            new() { Id = 5, Name = "add-b" }
        };

        MergeRoles(existing, desired)
            .CreateMany(list => created = list.ToList())
            .DeleteMany(list => deleted = list.ToList())
            .Execute();

        created!.Select(r => r.Name).ToList().ShouldBeEquivalentTo(new List<string> { "add-a", "add-b" });
        deleted!.Select(r => r.Name).ToList().ShouldBeEquivalentTo(new List<string> { "drop-a", "drop-b" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void ZipMerge_PairsByIndex()
    {
        var calls = new List<string>();
        var existing = new List<string> { "a", "b", "c" };
        var desired = new List<string> { "A", "B" };

        existing.ZipMerge(desired)
            .Update((e, d) => calls.Add($"update:{e.Value}->{d.Value}"))
            .Delete(e => calls.Add($"delete:{e.Value}"))
            .Create(d => calls.Add($"create:{d.Value}"))
            .Execute();

        calls.ShouldBeEquivalentTo(new List<string> { "update:a->A", "update:b->B", "delete:c" });
    }

    [Trait("Category", "Fast")]
    [Fact]
    public void RoleSync_Scenario_MirrorsUpdateUserRoles()
    {
        // Mirrors Wisk.UserManager.Core Mapper.UpdateUserRoles: sync a user's
        // persisted role links against the desired role id set.
        var persisted = new List<UserRole>
        {
            new() { UserId = 7, RoleId = 10 },
            new() { UserId = 7, RoleId = 20 }
        };
        var desiredRoleIds = new List<int> { 20, 30 };

        bool hasChanges = false;
        var deleted = new List<int>();
        var created = new List<int>();

        persisted.JoinTo(desiredRoleIds)
            .LeftKey(ur => ur.RoleId)
            .RightKey(id => id)
            .Merge()
            .Delete(link =>
            {
                hasChanges = true;
                deleted.Add(link.RoleId);
            })
            .Create(roleId =>
            {
                hasChanges = true;
                created.Add(roleId);
            })
            .Execute();

        hasChanges.ShouldBeTrue();
        deleted.ShouldBe(new[] { 10 });
        created.ShouldBe(new[] { 30 });
    }
}
