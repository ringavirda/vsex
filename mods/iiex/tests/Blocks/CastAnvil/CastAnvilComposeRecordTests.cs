using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The boxes the cast anvil composes, recorded for every state and turn before its table became a layout
/// file.</summary>
public class CastAnvilComposeRecordTests {
  private static readonly string Recorded = Path.Combine(
    RepoPaths.Root,
    "mods",
    "iiex",
    "tests",
    "Blocks",
    "CastAnvil",
    "compose-record.txt"
  );

  private static readonly float[] Angles =
  [
    0f,
    MathF.PI / 4,
    MathF.PI / 2,
    MathF.PI,
    3 * MathF.PI / 2,
    -MathF.PI / 4,
    -1.1781f,
    0.3927f,
  ];

  private static string Read() {
    Cuboidf[] voxels =
    [
      null!,
      new Cuboidf(0.1f, 0.8f, 0.2f, 0.2f, 0.9f, 0.3f),
      new Cuboidf(0.4f, 0.8f, 0.5f, 0.5f, 0.9f, 0.6f),
    ];
    var text = new StringBuilder();
    foreach (
      (string state, bool faced, bool loose) in new[]
      {
        ("faced", true, false),
        ("bare", false, false),
        ("loose", false, true),
      }
    )
      foreach (bool collision in new[] { false, true })
        foreach (float angle in Angles) {
          text.AppendLine(
            $"{state} {(collision ? "collision" : "selection")} {angle:F4}"
          );
          foreach (
            Cuboidf box in BlockCastAnvil.Compose(
              CastAnvilCells.Principal(faced),
              voxels,
              angle,
              collision,
              !faced && !loose
            )
          ) {
            string id = box is CuboidfWithId with ? with.Id : "-";
            text.AppendLine(
              $"  {id} {box.X1:F4} {box.Y1:F4} {box.Z1:F4} {box.X2:F4} {box.Y2:F4} {box.Z2:F4}"
            );
          }
        }
    return text.ToString().ReplaceLineEndings("\n");
  }

  // Fails when a recorded box is moved, dropped, reordered, turned by the wrong angle or given another id;
  // EXLIB_WRITE_GOLDENS=castanvil-compose records the file.
  [Fact]
  public void The_composed_boxes_are_the_recorded_ones() {
    string now = Read();
    if (
      (Environment.GetEnvironmentVariable("EXLIB_WRITE_GOLDENS") ?? "")
        .Split(',')
        .Contains("castanvil-compose")
    )
      File.WriteAllText(Recorded, now);
    Assert.Null(
      LayoutProofGuards.Moved(
        "compose-record",
        File.ReadAllText(Recorded).ReplaceLineEndings("\n"),
        now
      )
    );
  }
}
