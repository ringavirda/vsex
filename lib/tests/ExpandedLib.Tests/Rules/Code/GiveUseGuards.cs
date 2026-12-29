using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="GiveUse"/> over the sources of exlib and its samples, and against a fixture
/// that breaks its rule.</summary>
[GuardOf(typeof(GiveUse), nameof(GiveUse.DirectGives))]
public class GiveUseGuards {
  // The test tools' stand-ins for the game's inventory and their stock grants.
  private static readonly string[] Tools =
  [
    "/ExpandedLib.Testing/",
    "/ExpandedLib.DevTools/",
  ];

  // Fails when the guard's allowlist loses ExDrops.cs, or an exlib or sample file outside it calls
  // TryGiveItemstack.
  [Fact]
  public void Exlibs_stacks_all_go_through_ExDrops() {
    string[] files = new[] { "lib/src", "lib/samples", "mods/bbm" }
      .SelectMany(dir =>
        Directory.EnumerateFiles(
          Path.Combine(RepoPaths.Root, dir),
          "*.cs",
          SearchOption.AllDirectories
        )
      )
      .Select(f => f.Replace('\\', '/'))
      .Where(f =>
        !f.Contains("/bin/", StringComparison.Ordinal)
        && !f.Contains("/obj/", StringComparison.Ordinal)
        && !f.Contains("/tests/", StringComparison.Ordinal)
        && !Tools.Any(t => f.Contains(t, StringComparison.Ordinal))
      )
      .ToArray();
    Premise.NotEmpty(files, "exlib sources");

    Assert.Empty(GiveUse.DirectGives(files));
    Assert.Contains(
      files,
      f =>
        f.EndsWith("ExDrops.cs", StringComparison.Ordinal)
        && File.ReadAllText(f).Contains(".TryGiveItemstack(")
    );
  }

  // Fails when DirectGives stops matching TryGiveItemstack, or reads a commented-out call.
  [Fact]
  [PlantedDefect(typeof(GiveUse), nameof(GiveUse.DirectGives))]
  public void A_direct_give_is_named_and_a_comment_is_not() {
    string file = Path.Combine(
      Path.GetTempPath(),
      $"giveuse-{Guid.NewGuid():N}.cs"
    );
    File.WriteAllText(
      file,
      "if (!player.InventoryManager.TryGiveItemstack(stack))\n"
        + "  // player.InventoryManager.TryGiveItemstack(stack);\n"
        + "  world.GiveOrDrop(player, stack, at);\n"
    );
    try {
      IReadOnlyList<string> offenders = GiveUse.DirectGives([file]);

      Assert.EndsWith(
        ":1: TryGiveItemstack called directly; use ExDrops",
        Assert.Single(offenders)
      );
    } finally {
      File.Delete(file);
    }
  }
}
