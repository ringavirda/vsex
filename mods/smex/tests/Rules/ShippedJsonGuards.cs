using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// ppex's and smex's asset trees under <see cref="ShippedJson"/>: every JSON asset parses, carries
/// no stray control character, and every patch entry declares the side it runs on.
/// </summary>
[GuardOf(typeof(ShippedJson), nameof(ShippedJson.Check))]
public class ShippedJsonGuards(ITestOutputHelper output) {
  /// <summary>Finding, and why it stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  /// <summary>Finding, and the defect it records.</summary>
  private static readonly Dictionary<string, string> KnownFindings = new();

  // Fails when a shipped JSON stops parsing or a patch entry loses its side, e.g. a smex patch's
  // "side": "Server" removed.
  [Fact]
  public void Every_shipped_json_parses_and_every_patch_declares_its_side() {
    var findings = new List<string>();
    foreach (string mod in LoadedLine.Mods) {
      string tree = RepoPaths.Assets(mod);
      int files = Directory
        .EnumerateFiles(tree, "*.json", SearchOption.AllDirectories)
        .Count();
      IReadOnlyList<string> found = ShippedJson.Check(tree);
      output.WriteLine(
        $"{mod}: {files} JSON files, {ShippedJson.PatchFiles(tree).Count} patch "
          + $"file(s), {found.Count} finding(s)"
      );
      foreach (string finding in found)
        output.WriteLine("  " + finding);
      Assert.True(files > 0, $"{tree} holds no JSON");
      findings.AddRange(found);
    }

    FindingLists.Assert(findings, Allowed, KnownFindings);
  }
}
