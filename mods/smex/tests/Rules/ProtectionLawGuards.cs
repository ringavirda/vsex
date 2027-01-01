using System;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace SteelmakingExpanded.Tests;

/// <summary>Every smex block, loaded from its shipped JSON and built, under the protection law.</summary>
[GuardOf(typeof(ProtectionLaw), nameof(ProtectionLaw.Run))]
public class ProtectionLawGuards(ITestOutputHelper output) {
  // The control stands here without its vessel, so its click still builds the converter; the furnace door is opened by
  // the game's own door behaviour, which takes the click of any item.
  private static readonly string[] Kept =
  [
    "smex:convertercontrol-",
    "smex:blastfurnacedoor-",
  ];

  // Fails when a finished machine takes a click made with a plumb and square or a padlock in hand.
  [Fact]
  public void Every_finished_block_leaves_protection_to_the_item() {
    BlockLaws.Law law = ProtectionLaw.Run(
      LoadedLine.Load(LoadedLine.Mods),
      "smex"
    );
    output.WriteLine(law.ToString());
    output.WriteLine(string.Join("\n", law.Structures));
    Assert.True(
      law.Blocks >= 1 && law.Cases >= 6,
      $"the law judged {law.Blocks} smex blocktypes in {law.Cases} cases"
    );
    string[] found =
    [
      .. law.Findings.Where(f =>
        !Kept.Any(k => f.StartsWith(k, StringComparison.Ordinal))
      ),
    ];
    Assert.True(found.Length == 0, string.Join("; ", found));
  }
}
