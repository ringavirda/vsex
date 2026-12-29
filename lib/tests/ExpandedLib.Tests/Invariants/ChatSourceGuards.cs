using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>No exlib or dev tools source writes chat outside a command handler; the rule is
/// <see cref="ChatSource"/>.</summary>
[GuardOf(typeof(ChatSource), nameof(ChatSource.Check))]
public class ChatSourceGuards {
  private static readonly Dictionary<string, string> Allowed = new();

  private static readonly Dictionary<string, string> KnownFindings = new() {
    ["ExpandedLibModSystem.cs: StartServerSide calls SendMessage"] =
      "a server-start hook writes to chat",
    [
      "Structures/Multiblock/BEBehaviorMultiblockLayout.cs: ShowMissingBlocksReport calls ShowChatMessage"
    ] =
      "the missing-blocks report of a multiblock goes to chat; emptied by F3 casting plant furnaces",
  };

  private static readonly Dictionary<string, string> DevToolsFindings = new() {
    [
      "Recording/Commands/RecordClientSubCommand.cs: Build calls ShowChatMessage"
    ] =
      "the client recording sub-command prints its result to chat from the command builder",
    ["Recording/PlayRecorderModSystem.cs: OnClientControl calls SendMessage"] =
      "the recorder reports a key press to chat from the control handler",
    ["Scenarios/ScenarioRunner.cs: Emit calls SendMessage"] =
      "a scenario run prints its results to the player who started it",
  };

  [Fact]
  public void No_dev_tools_chat_is_written_outside_a_command_handler() {
    string src = Path.Combine(
      RepoPaths.Root,
      "lib",
      "src",
      "ExpandedLib.DevTools"
    );
    Premise.NotEmpty(
      Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories),
      "dev tools sources"
    );
    FindingLists.Assert(ChatSource.Check(src), Allowed, DevToolsFindings);
  }

  [Fact]
  public void No_chat_is_written_outside_a_command_handler() {
    string src = RepoPaths.Src("exlib");
    Premise.NotEmpty(
      Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories),
      "exlib sources"
    );
    FindingLists.Assert(ChatSource.Check(src), Allowed, KnownFindings);
  }
}
