using ExpandedLib.Registries;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Who may run a sub-command of <c>/exmod</c>, by the exlib its mod was compiled against, on the
/// game's own command tree.</summary>
public class OlderSubCommandTests {
  /// <summary>A sub-command that names no privilege, as smex 0.10.1's <c>molds</c>.</summary>
  public class Plain : IExSubCommand {
    public virtual string ParentName => "exmod";

    public virtual void Register(ICoreAPI api, Mod mod, IChatCommand parent) =>
      parent
        .BeginSubCommand("older")
        .WithDescription("older")
        .HandleWith(_ => TextCommandResult.Success())
        .EndSubCommand();
  }

  /// <summary>One that lets every player in by its own word.</summary>
  public class Open : Plain {
    public override void Register(ICoreAPI api, Mod mod, IChatCommand parent) =>
      parent
        .BeginSubCommand("older")
        .WithDescription("older")
        .RequiresPrivilege(Privilege.chat)
        .HandleWith(_ => TextCommandResult.Success())
        .EndSubCommand();
  }

  /// <summary>One under a root that is not exlib's.</summary>
  public class Elsewhere : Plain {
    public override string ParentName => "othermod";
  }

  private static Caller With(params string[] privileges) =>
    new() { Type = EnumCallerType.Console, CallerPrivileges = privileges };

  private static IChatCommand Attached(
    System.Type type,
    string exlib,
    EnumAppSide side = EnumAppSide.Server
  ) {
    var api = Substitute.For<ICoreAPI>();
    api.Side.Returns(side);
    var commands = new ChatCommandApi(api);
    api.ChatCommands.Returns(commands);
    var sub = (IExSubCommand)CompiledAgainst.New(type, exlib);
    IChatCommand root = commands
      .GetOrCreate(sub.ParentName)
      .RequiresPrivilege(Privilege.chat);
    root.BeginSubCommand("standing").EndSubCommand();

    CommandRegistry.Attach(api, Substitute.For<Mod>(), sub);

    Assert.True(root["standing"].IsAvailableTo(With(Privilege.chat)));
    return root["older"];
  }

  // Fails when Attach leaves an older mod's sub-command to the root's privilege.
  [Fact]
  public void An_older_mods_command_is_for_admins() {
    IChatCommand command = Attached(typeof(Plain), "0.8.0.0");

    Assert.False(command.IsAvailableTo(With(Privilege.chat)));
    Assert.True(command.IsAvailableTo(With(Privilege.controlserver)));
  }

  // Fails when Attach asks no exlib version.
  [Fact]
  public void A_current_mods_command_follows_the_root() =>
    Assert.True(
      Attached(typeof(Plain), "0.9.0.0").IsAvailableTo(With(Privilege.chat))
    );

  // Fails when Attach asks no side: a client has no controlserver on a server it joined.
  [Fact]
  public void An_older_mods_client_command_follows_the_root() =>
    Assert.True(
      Attached(typeof(Plain), "0.8.0.0", EnumAppSide.Client)
        .IsAvailableTo(With(Privilege.chat))
    );

  // Fails when Attach asks no parent.
  [Fact]
  public void An_older_mods_command_under_another_root_follows_that_root() =>
    Assert.True(
      Attached(typeof(Elsewhere), "0.8.0.0").IsAvailableTo(With(Privilege.chat))
    );

  // Fails when Attach asks no privilege of the command's own.
  [Fact]
  public void An_older_mods_command_keeps_the_privilege_it_names() =>
    Assert.True(
      Attached(typeof(Open), "0.8.0.0").IsAvailableTo(With(Privilege.chat))
    );
}
