using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex source writes chat outside a command handler; the rule is
/// <see cref="ChatSource"/>.</summary>
[GuardOf(typeof(ChatSource), nameof(ChatSource.Check))]
public class ChatSourceGuards {
  private static readonly Dictionary<string, string> Allowed = new();

  private static readonly Dictionary<string, string> KnownFindings = new() {
    [
      "Networks/Energy/Shafts/ShaftDropSystem.cs: Fall calls SendLocalisedMessage"
    ] =
      "the shaft drop reports to chat from the fall handler; emptied by F5 power line",
    [
      "Structures/Steam/Engines/BlockEngine.cs: TryRepair calls SendLocalisedMessage"
    ] = "the engine repair reports to chat; emptied by F9 steam",
    [
      "Structures/Steam/Engines/BlockEngine.cs: (outside a method) calls SendLocalisedMessage"
    ] =
      "the engine repair reports to chat from a handler outside a method; emptied by F9 steam",
  };

  // Fails when a chat call outside a command handler is not known, or a known call is gone.
  [Fact]
  public void No_chat_is_written_outside_a_command_handler() {
    string src = Path.Combine(RepoPaths.Mod("iiex"), "src");
    Premise.NotEmpty(
      Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories),
      "iiex sources"
    );

    FindingLists.Assert(ChatSource.Check(src), Allowed, KnownFindings);
  }
}
