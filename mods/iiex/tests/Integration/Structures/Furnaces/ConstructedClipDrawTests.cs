using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A constructed block that declares clip actions, and the chimney top, have their built stages drawn once: the
/// construction behaviour pools no static copy of them over the moving one.
/// </summary>
public class ConstructedClipDrawTests {
  private static readonly BlockPos At = new(0, 64, 0);

  private static bool Declares(JToken blocktype) =>
    StageBillGuards.Constructable(blocktype) != null
    && blocktype["attributes"]?["clipActions"] != null;

  public static IEnumerable<object[]> Blocks() =>
    StageBillGuards
      .Defs.Value.Where(d =>
        d.ToJson() is JObject json
        && json["entityBehaviors"] != null
        && Declares(json)
      )
      .Select(d => new object[] { StageBillGuards.Key(d) })
      .OrderBy(r => (string)r[0], System.StringComparer.Ordinal);

  private static ClientTwin Stand(string key, bool tesselates) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.ClientTesselates = tesselates;
    ExBlockDef def = (ExBlockDef)
      StageBillGuards.Defs.Value.Single(d => StageBillGuards.Key(d) == key);
    Block block = world.DefineBlock(def, DefinitionCodes.Expand(def).First());
    world.Accessor.SetBlock(block.Id, At);
    return ClientTwin.Stand(world, world.GetBlockEntity(At)!)[0];
  }

  /// <summary>Every constructed block with clip actions either sets <c>EntityDrawsShape</c> or, by its first
  /// client frame, has a drawing subscribed to the shape. Fails if <c>BEBehaviorClipActions</c> stops driving the
  /// motion layer.</summary>
  [Theory]
  [MemberData(nameof(Blocks))]
  public void Each_block_leaves_the_built_stages_to_its_animator(string key) {
    ClientTwin twin = Stand(key, tesselates: false);
    twin.Frames(1f / 60f, 1);

    var rcc = twin.Twin.GetBehavior<ExRightClickConstructable>()!;
    object? subscribers = ReflectionHelpers.GetField(rcc, "OnShapeChanged");

    Assert.True(
      rcc.EntityDrawsShape || subscribers != null,
      $"{key} would draw its built stages twice"
    );
  }

  /// <summary>The chunk and the motion layer hold the chimney top's built stages once between them, and no animator
  /// draws. Fails if the damper stops driving the motion layer.</summary>
  [Fact]
  public void The_chimney_top_pools_no_static_copy() {
    ClientTwin twin = Stand("furnace/puddlingtop", tesselates: true);

    twin.Frames(1f / 60f, 3);
    DrawnCell cell = DrawnCell.Of(twin);
    twin.Frames(1f / 60f, 3);
    var motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    var world = (ICoreClientAPI)twin.Twin.Api;
    world.Tesselator.TesselateShape(
      twin.Twin.Block,
      ExMeshCache.LoadShape(world, ExMeshCache.ShapePathOf(twin.Twin.Block))!,
      out MeshData built,
      selectiveElements: twin.Twin.GetBehavior<ExRightClickConstructable>()!.shape!.SelectiveElements
    );

    Assert.True(cell.SkipsBlockMesh);
    Assert.False(cell.AnimatorDraws);
    Assert.DoesNotContain(cell.Meshes, m => m.FromBlock);
    Assert.NotNull(motion.Shown);
    Assert.Equal(
      built.VerticesCount,
      cell.Vertices + motion.Parts.Sum(p => p.Mesh.VerticesCount)
    );
  }
}
