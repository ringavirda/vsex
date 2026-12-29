using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

/// <summary>Reads every setup file under <c>tests/EndToEnd/live/setups</c> through the harness reader, so a file the
/// reader refuses fails here and not as one undiscoverable row of <see cref="IiexSetupTests"/>.</summary>
public class SetupFilesLoadTests {
  private static readonly string Folder = Path.Combine(
    RepoPaths.Root,
    "mods",
    "iiex",
    "tests",
    "EndToEnd",
    "live",
    "setups"
  );

  [Fact]
  public void Every_setup_file_loads() {
    var refused = new List<string>();
    foreach (
      string path in Directory
        .GetFiles(Folder, "*.json")
        .OrderBy(p => p, StringComparer.Ordinal)
    ) {
      try {
        SetupFile.Load(path);
      } catch (Exception e) {
        refused.Add($"{Path.GetFileName(path)}: {e.Message}");
      }
    }
    Assert.True(refused.Count == 0, string.Join("\n", refused));
  }

  [Fact]
  public void Every_live_only_setup_says_why_it_runs_live() =>
    Assert.Empty(SetupLiveTags.Untagged(Folder));
}
