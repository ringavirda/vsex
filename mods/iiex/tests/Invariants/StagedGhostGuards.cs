using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ghost of a staged golden blocktype, tesselated from its real shape file, draws the elements of
/// every stage and not only the first.</summary>
public class StagedGhostGuards {
  private static string ModRoot => Path.Combine(RepoPaths.Root, "mods", "iiex");

  private static (ITesselatorAPI Tesselator, Block Block)? Staged(
    JObject blocktype,
    Block? block = null
  ) {
    JToken? behavior = blocktype["entityBehaviors"]
      ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable");
    if (behavior == null || behavior["properties"]?["stages"]?.Count() < 2)
      return null;

    JToken shape =
      blocktype["shapebytype"]?.First?.First ?? blocktype["shape"]!;
    var composite = shape.ToObject<CompositeShape>()!;
    string file = Path.Combine(
      ModRoot,
      "assets",
      composite.Base.Domain,
      "shapes",
      composite.Base.Path + ".json"
    );
    block ??= new Block();
    block.Code = new AssetLocation("iiex", "staged-ghost");
    block.Shape = composite;
    block.Attributes = new JsonObject(blocktype["attributes"]);
    block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType
      {
        Name = "ExRightClickConstructable",
        properties = new JsonObject(behavior["properties"]!),
      },
    ];
    return (DrawTesselator.OfShapeJson(File.ReadAllText(file)), block);
  }

  private static JObject Golden(string name) =>
    DefinitionLayouts.Resolved(
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(ModRoot, "assets", "iiex", "blocktypes", name + ".json")
        )
      )
    );

  // Fails when the ghost of the cupola top's real definition tesselates the block's own first-stage shape
  // (no hat) or drops the hat group.
  [Fact]
  public void The_cupola_top_ghost_holds_the_hat() {
    (ITesselatorAPI tesselator, Block block) = Staged(
      Golden("furnace/cupolatop")
    )!.Value;

    MeshData ghost = HandAssemblyClient.GhostMesh(tesselator, block);
    tesselator.TesselateBlock(block, out MeshData first);
    var hat = new Block {
      Code = block.Code,
      Shape = new CompositeShape {
        Base = block.Shape.Base,
        rotateY = block.Shape.rotateY,
        SelectiveElements = [CupolaTopLayout.StageGroups[^1][0] + "/*"],
      },
    };
    tesselator.TesselateBlock(hat, out MeshData hatMesh);

    Assert.True(hatMesh.VerticesCount > 0);
    Assert.True(
      ghost.VerticesCount >= first.VerticesCount + hatMesh.VerticesCount,
      $"ghost {ghost.VerticesCount}, first stage {first.VerticesCount}, hat {hatMesh.VerticesCount}"
    );
  }

  // A top-level Band group is a course banded by choice. Lining, hoops and the round plate and corners a hoop brings
  // come after the last stage.
  private static bool ShownFinished(string group, bool root) =>
    !group.EndsWith("Cast")
    && !group.StartsWith("Hoops")
    && !(
      root
      && (
        group.StartsWith("Band")
        || group.StartsWith("Lined")
        || group == "PlateRound"
        || group.StartsWith("RoundY")
      )
    );

  // The shape file less every group a finished, empty hearth does not show: the bands, the
  // lining, the hoops with their round plate and corners, and the cast tuyeres and nozzles.
  private static string Finished(JObject blocktype) {
    var shapePath = blocktype["shapebytype"]!.First!.First!["base"]!;
    var location = new AssetLocation((string)shapePath!);
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          ModRoot,
          "assets",
          location.Domain,
          "shapes",
          location.Path + ".json"
        )
      )
    );
    Strip((JArray)shape["elements"]!, true);
    return shape.ToString();
  }

  private static void Strip(JArray elements, bool root) {
    foreach (JToken element in elements.ToList()) {
      if (!ShownFinished((string)element["name"]!, root))
        element.Remove();
      else if (element["children"] is JArray children)
        Strip(children, false);
    }
  }

  private static List<(float, float, float)> Vertices(MeshData mesh) =>
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(i =>
          (mesh.xyz[i * 3], mesh.xyz[(i * 3) + 1], mesh.xyz[(i * 3) + 2])
        )
        .Order(),
    ];

  // Fails when a hearth's ghost leaves out a tuyere or a nozzle, or draws a plug, a band or both kinds of a side.
  [Theory]
  [InlineData("furnace/coldblasthearth")]
  [InlineData("furnace/cupolahearth")]
  public void A_hearth_ghost_holds_what_a_finished_hearth_shows(string name) {
    JObject blocktype = Golden(name);
    (ITesselatorAPI tesselator, Block block) = Staged(
      blocktype,
      name.EndsWith("coldblasthearth")
        ? new BlockColdBlastHearth()
        : new BlockCupolaHearth()
    )!.Value;
    var whole = new Block {
      Code = block.Code,
      Shape = new CompositeShape {
        Base = block.Shape.Base,
        rotateY = block.Shape.rotateY,
      },
    };
    DrawTesselator
      .OfShapeJson(Finished(blocktype))
      .TesselateBlock(whole, out MeshData expected);

    MeshData ghost = HandAssemblyClient.GhostMesh(tesselator, block);

    Assert.Equal(Vertices(expected), Vertices(ghost));
  }

  /// <summary>The finding for <paramref name="blocktype"/> whose ghost draws no more than its first stage, as
  /// <c>path: ghost n, first stage m</c>; null when it draws more or is not staged. A blocktype with a single stage is
  /// placed finished and is not staged.</summary>
  /// <param name="path">The name the finding carries.</param>
  /// <param name="blocktype">A golden blocktype with its layout read in.</param>
  /// <param name="staged">Whether the blocktype has an <c>ExRightClickConstructable</c>.</param>
  public static string? Underdrawn(
    string path,
    JObject blocktype,
    out bool staged
  ) {
    staged = Staged(blocktype) is not null;
    if (Staged(blocktype) is not { } built)
      return null;
    MeshData ghost = HandAssemblyClient.GhostMesh(
      built.Tesselator,
      built.Block
    );
    built.Tesselator.TesselateBlock(built.Block, out MeshData first);
    return ghost.VerticesCount <= first.VerticesCount
      ? $"{path}: ghost {ghost.VerticesCount}, first stage {first.VerticesCount}"
      : null;
  }

  // Fails when the ghost of any staged golden blocktype draws no more than the block's own first stage.
  [Fact]
  public void Every_staged_ghost_draws_more_than_its_first_stage() {
    var files = SelectorCoverage.GoldenBlocktypes("iiex");
    Premise.NotEmpty(files, "golden blocktypes");

    var found = new List<string>();
    int staged = 0;
    foreach (string path in files) {
      string? finding = Underdrawn(
        path,
        DefinitionLayouts.Resolved(
          JObject.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, path)))
        ),
        out bool isStaged
      );
      if (isStaged)
        staged++;
      if (finding != null)
        found.Add(finding);
    }

    Premise.NotEmpty(Enumerable.Repeat(0, staged), "staged blocktypes");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when Underdrawn passes a ghost no larger than its first stage or flags a single-stage blocktype.
  [Fact]
  [PlantedDefect(typeof(StagedGhostGuards), nameof(Underdrawn))]
  public void A_ghost_no_larger_than_its_first_stage_is_a_finding() {
    Assert.Null(
      Underdrawn("real", Golden("furnace/cupolatop"), out bool staged)
    );
    Assert.True(staged);

    JObject single = Golden("furnace/cupolatop");
    var stages = (JArray)
      single["entityBehaviors"]!.First(b =>
        (string?)b["name"] == "ExRightClickConstructable"
      )["properties"]!["stages"]!;
    for (int i = 1; i < stages.Count; i++)
      stages[i]["addElements"] = new JArray();

    Assert.StartsWith("planted: ghost ", Underdrawn("planted", single, out _));

    while (stages.Count > 1)
      stages.RemoveAt(1);

    Assert.Null(Underdrawn("finished", single, out bool finished));
    Assert.False(finished);
  }
}
