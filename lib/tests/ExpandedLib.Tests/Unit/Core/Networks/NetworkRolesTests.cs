using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

public class NetworkRolesTests {
  private interface IRole;

  private sealed class RoleEntity : BlockEntity, IRole;

  private sealed class RoleBehavior(BlockEntity be)
    : BlockEntityBehavior(be),
      IRole;

  private sealed class PlainEntity : BlockEntity;

  private static (IRole First, IRole Second) AddRoles(BlockEntity be) {
    var first = new RoleBehavior(be);
    var second = new RoleBehavior(be);
    be.Behaviors.Add(first);
    be.Behaviors.Add(second);
    return (first, second);
  }

  // Fails when a behaviour is taken before the block entity itself.
  [Fact]
  public void Of_TheEntityBeatsItsBehaviours() {
    var be = new RoleEntity();
    AddRoles(be);

    Assert.Same(be, NetworkRoles.Of<IRole>(be));
  }

  // Fails when the behaviours are not searched, or the last one is taken.
  [Fact]
  public void Of_FallsBackToTheFirstBehaviour() {
    var be = new PlainEntity();
    var (first, _) = AddRoles(be);

    Assert.Same(first, NetworkRoles.Of<IRole>(be));
    Assert.Null(NetworkRoles.Of<IRole>(new PlainEntity()));
    Assert.Null(NetworkRoles.Of<IRole>(null));
  }

  // Fails when All lists the behaviours before the entity, or leaves one of them out.
  [Fact]
  public void All_TheEntityThenItsBehaviours() {
    var be = new RoleEntity();
    var (first, second) = AddRoles(be);

    Assert.Equal([be, first, second], NetworkRoles.All<IRole>(be));
    Assert.Empty(NetworkRoles.All<IRole>(null));
  }
}
