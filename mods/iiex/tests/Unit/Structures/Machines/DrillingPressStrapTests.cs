using System.IO;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The strap the drilling machine draws between its cone pairs: where its anchors lie on the drawn shafts, how
/// many turns the drive pulley makes for one turn of the node, and which way the texture runs for each facing.</summary>
public class DrillingPressStrapTests {
  private const float Tolerance = 1e-4f;

  private static JObject Shape() =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "drillingpress.json"
        )
      )
    );

  private static JToken Element(JToken parent, string name) =>
    ((JArray)parent).Single(e => (string)e["name"]! == name);

  private static (float X, float Y) Centre(JToken e, float dy) =>
    (
      ((float)e["from"]![0]! + (float)e["to"]![0]!) / 2f,
      ((float)e["from"]![1]! + (float)e["to"]![1]!) / 2f + dy
    );

  // Fails when an anchor leaves the axis of the shaft it stands for (mutant: DrivePulley or HeadPulley moved by a voxel).
  [Fact]
  public void The_anchors_lie_on_the_drawn_shafts() {
    JToken roots = Shape()["elements"]!;
    JToken lower = Element(Element(roots, "Base")["children"]!, "Shaft2");
    JToken housing = Element(roots, "DrillHousing");
    JToken upper = Element(housing["children"]!, "Shaft5");

    var drive = Centre(lower, 0f);
    var head = Centre(upper, (float)housing["from"]![1]!);

    Assert.Equal(
      drive.X,
      BlockEntityDrillingPress.DrivePulley.Pivot.X,
      Tolerance
    );
    Assert.Equal(
      drive.Y,
      BlockEntityDrillingPress.DrivePulley.Pivot.Y,
      Tolerance
    );
    Assert.Equal(
      head.X,
      BlockEntityDrillingPress.HeadPulley.Pivot.X,
      Tolerance
    );
    Assert.Equal(
      head.Y,
      BlockEntityDrillingPress.HeadPulley.Pivot.Y,
      Tolerance
    );
  }

  // Fails when the drive pulley's turns per node turn leave what the cycle clip keys for Shaft2 (mutant: DrivePulleyTurns 2).
  [Fact]
  public void The_drive_pulley_turns_as_the_cycle_clip_keys_it() {
    JToken cycle = Shape()["animations"]!.Single(a =>
      (string)a["code"]! == "cycle"
    );
    JToken last = cycle["keyframes"]!.Last();
    float frames = (float)cycle["quantityframes"]!;
    float degrees = (float)last["elements"]!["Shaft2"]!["rotationZ"]!;

    float turns =
      degrees
      / (frames - 1f)
      * BlockEntityDrillingPress.CycleFramesPerTurn
      / 360f;

    Assert.Equal(BlockEntityDrillingPress.DrivePulleyTurns, turns, 0.05f);
  }

  // Fails when the strap runs the same way for every facing, or drops the pulley's turns (mutant: SideSign removed from
  // StrapTravelPerNodeRad, or DrivePulleyTurns left out of it).
  [Fact]
  public void The_strap_runs_with_the_pulley_for_each_facing() {
    float rim = BeltMesh.TravelPerRad(
      EnumAxis.Z,
      BlockEntityDrillingPress.DrivePulley,
      BlockEntityDrillingPress.HeadPulley
    );

    Assert.Equal(
      -BlockEntityDrillingPress.DrivePulleyTurns * rim,
      BlockEntityDrillingPress.StrapTravelPerNodeRad(180f),
      Tolerance
    );
    Assert.Equal(
      BlockEntityDrillingPress.DrivePulleyTurns * rim,
      BlockEntityDrillingPress.StrapTravelPerNodeRad(90f),
      Tolerance
    );
  }
}
