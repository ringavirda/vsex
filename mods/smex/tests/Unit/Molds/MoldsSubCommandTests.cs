using ExpandedLib.Testing;
using NSubstitute;
using SteelmakingExpanded.Commands;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>Who may use <c>/exmod molds</c>.</summary>
public class MoldsSubCommandTests {
  // Red without RequiresPrivilege on the sub-command: every player may switch a mold type.
  [Fact]
  public void The_command_asks_for_the_server_control_right() {
    TestLang.Init();
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "smex" }
    );
    var root = Substitute.For<IChatCommand>();
    var molds = Substitute.For<IChatCommand>();
    root.BeginSubCommand("molds").Returns(molds);
    molds.WithDescription(Arg.Any<string>()).Returns(molds);
    molds.WithArgs(Arg.Any<ICommandArgumentParser[]>()).Returns(molds);
    molds.RequiresPrivilege(Arg.Any<string>()).Returns(molds);
    molds.HandleWith(Arg.Any<OnCommandDelegate>()).Returns(molds);

    var api = Substitute.For<ICoreAPI>();
    var commands = Substitute.For<IChatCommandApi>();
    commands.Parsers.Returns(new CommandArgumentParsers(api));
    api.ChatCommands.Returns(commands);

    new MoldsSubCommand().Register(api, mod, root);

    molds.Received(1).RequiresPrivilege(Privilege.controlserver);
    molds.Received(1).HandleWith(Arg.Any<OnCommandDelegate>());
  }
}
