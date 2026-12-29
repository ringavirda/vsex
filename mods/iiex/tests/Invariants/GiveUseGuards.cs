using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's stacks given to a player under <see cref="GiveUse"/>: every one goes through
/// ExDrops, which drops what did not fit.</summary>
[GuardOf(typeof(GiveUse), nameof(GiveUse.DirectGives))]
public class GiveUseGuards {
  // Fails when a source file calls TryGiveItemstack itself.
  [Fact]
  public void Every_stack_given_goes_through_ExDrops() {
    string[] files = Directory
      .EnumerateFiles(
        RepoPaths.Src("iiex"),
        "*.cs",
        SearchOption.AllDirectories
      )
      .Where(f =>
        !f.Contains("/bin/", StringComparison.Ordinal)
        && !f.Contains("/obj/", StringComparison.Ordinal)
      )
      .ToArray();

    Premise.NotEmpty(
      files.Where(f => File.ReadAllText(f).Contains(".GiveOrDrop(")),
      "source files that give through ExDrops"
    );
    Assert.Empty(GiveUse.DirectGives(files));
  }
}
