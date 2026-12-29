using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>What each kind of place holds of each piece, against what the floor packed close holds; written to
/// <c>EXMOD_FIRE_TABLE</c> when it is set.</summary>
public class HollowFireTableTests {
  private static readonly MethodInfo PackedOf =
    typeof(HollowFireLayout).GetMethod(
      "Packed",
      BindingFlags.NonPublic | BindingFlags.Static
    )!;

  internal static IEnumerable<(string Name, Heated Piece)> Pieces() {
    foreach ((string code, var size) in RolledItemDefinitions.Sizes)
      yield return (
        code,
        new Heated((float)size.Length, (float)size.Width, (float)size.Height)
      );
    yield return ("20x1x1 (task)", new Heated(20f, 1f, 1f));
    yield return ("20x4x0.25 (task)", new Heated(20f, 4f, 0.25f));
    yield return ("4x7x1 (task)", new Heated(4f, 7f, 1f));
    yield return ("bloom stock 5x2x2", new Heated(5f, 2f, 2f));
    yield return ("ingot", new Heated(7f, 3f, 2f));
    yield return ("metal plate", new Heated(9f, 9f, 1f));
    yield return ("anvil face", new Heated(16f, 6f, 2f));
    yield return ("ironbloom", new Heated(7f, 5f, 5f, true));
    yield return ("puddled ball", new Heated(5f, 3.5f, 3.25f, Lump: true));
  }

  private static Grid Before(Kind kind, Heated piece) =>
    (Grid)PackedOf.Invoke(null, [kind, piece])!;

  [Fact]
  public void The_table_of_counts_is_written_on_request() {
    string? path = Environment.GetEnvironmentVariable("EXMOD_FIRE_TABLE");
    if (path == null)
      return;
    var lines = new List<string> { "piece\tplace\tbefore\tnow\tlayers" };
    foreach ((string name, Heated piece) in Pieces())
      foreach (Kind kind in Enum.GetValues<Kind>()) {
        if (Admit(piece) != Refusal.None)
          continue;
        Grid was = Before(kind, piece),
          now = GridOf(kind, piece);
        lines.Add(
          $"{name} {piece.Length}x{piece.Width}x{piece.Thickness}\t{kind}\t{was.Capacity}\t{now.Capacity}\t{now.Layers}x{now.PerLayer}"
        );
      }
    File.WriteAllLines(path, lines);
  }
}
