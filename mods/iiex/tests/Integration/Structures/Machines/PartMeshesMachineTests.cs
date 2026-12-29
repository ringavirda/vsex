using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Lathe;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The forming machines' own shapes cut by <see cref="PartMeshes"/>, at every construction stage and with
/// the lip half each side draws.</summary>
public class PartMeshesMachineTests {
  private static ExBlockDef Def(string machine) =>
    machine switch {
      "drillingpress" => BlockDrillingPress.Definitions("iiex").Single(),
      "bellyhelve" => BlockBellyHelve.Definitions("iiex").Single(),
      _ => IiexFileDefs.Block("forming/" + machine),
    };

  private static TestWorld World(string machine) {
    TestWorld world = PortLips.World([Def(machine)]);
    world.ClientAssets("iiex", RepoPaths.Assets("iiex"));
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    return world;
  }

  /// <summary>One block of each turn.</summary>
  private static Block[] Sides(TestWorld world, string machine) =>
    [
      .. DefinitionCodes
        .Expand(Def(machine))
        .Select(v => PortLips.Block(world, v.Code))
        .DistinctBy(b => b.Shape.rotateY),
    ];

  private static string[]?[] StageElements(string machine) =>
    [
      .. MeshWarm.StageElements(
        DefinitionStages.Of(Def(machine)).ToObject<ExConstructionStage[]>()!,
        null
      ),
    ];

  private static PartMeshSpec Spec(
    TestWorld world,
    string machine,
    Block block,
    string[]? elements
  ) =>
    machine switch {
      "lathe" => new(block) {
        Elements = elements,
        Hidden = [BlockLathe.HiddenPortLip(block)],
      },
      "drillingpress" => new(block) {
        Elements = elements,
        Hidden = [BlockDrillingPress.HiddenPortLip(block)],
      },
      _ => new(block) {
        Elements = UndrawnLips.Shown(block, world.World, elements),
      },
    };

  // Fails when a nested part of a real machine is also left in its parent, or a stage's elements are not passed on.
  [Theory]
  [InlineData("lathe")]
  [InlineData("drillingpress")]
  [InlineData("bellyhelve")]
  public void Every_stage_of_a_machine_is_its_body_and_its_parts(string machine) {
    using TestWorld world = World(machine);
    ICoreClientAPI capi = world.ClientApi;
    Block block = Sides(world, machine)[0];
    int most = 0;

    foreach (string[]? elements in StageElements(machine)) {
      PartMeshSpec spec = Spec(world, machine, block, elements);
      using PartMeshLease lease = PartMeshes.Of(capi).Acquire(spec)!;

      Shape shape = ExMeshCache.LoadShape(
        capi,
        ExMeshCache.ShapePathOf(block)
      )!;
      foreach (string name in spec.Hidden)
        shape.RemoveElementByName(name);
      capi.Tesselator.TesselateShape(
        new TesselationMetaData {
          SelectiveElements = spec.Elements,
          TexSource = capi.Tesselator.GetTextureSource(block),
          TypeForLogging = machine,
        },
        shape,
        out MeshData whole
      );

      Assert.Equal(
        MeshFaces.Of(whole),
        MeshFaces.Of([lease.Set.Body, .. lease.Set.Parts.Select(p => p.Mesh)])
      );
      most = Math.Max(most, lease.Set.Parts.Count);
    }

    Assert.True(most > 0, $"{machine} shows no part");
  }

  // Fails when the chunk's body holds a part too, or is not turned as the block.
  [Fact]
  public void The_chunk_and_the_parts_are_the_drilling_machine_at_each_stage() {
    using TestWorld world = World("drillingpress");
    ICoreClientAPI capi = world.ClientApi;
    Block block = Sides(world, "drillingpress")
      .Single(b => b.Shape.rotateY == 270);
    var entity = new PlainEntity {
      Pos = new BlockPos(0, 64, 0),
      Block = block,
    };
    var motion = new BEBehaviorMotion(entity);
    entity.Behaviors.Add(motion);
    motion.Initialize(capi, new JsonObject(new JObject()));
    string[]? built = null;
    motion.Drive(
      new MotionSetup {
        Compose = _ => built,
        Hidden = () => [BlockDrillingPress.HiddenPortLip(block)],
      }
    );
    var chunk = new List<MeshData>();
    ITerrainMeshPool pool = Substitute.For<ITerrainMeshPool>();
    pool.AddMeshData(Arg.Do<MeshData>(chunk.Add), Arg.Any<int>());

    foreach (
      string[]? elements in MeshWarm.StageElements(
        DefinitionStages
          .Of(Def("drillingpress"))
          .ToObject<ExConstructionStage[]>()!,
        BlockEntityHeldTool.Drawn
      )
    ) {
      built = elements;
      motion.Refresh();
      chunk.Clear();
      motion.OnTesselation(pool, world.DrawTesselator);
      MotionRenderer.For(capi).OnRenderFrame(0.1f, EnumRenderStage.Before);

      Shape shape = ExMeshCache.LoadShape(
        capi,
        ExMeshCache.ShapePathOf(block)
      )!;
      shape.RemoveElementByName(BlockDrillingPress.HiddenPortLip(block));
      capi.Tesselator.TesselateShape(
        new TesselationMetaData {
          SelectiveElements = built,
          TexSource = capi.Tesselator.GetTextureSource(block),
          TypeForLogging = "drillingpress",
        },
        shape,
        out MeshData whole
      );
      Assert.Equal(
        MeshFaces.Of(Turned(whole)),
        MeshFaces.Of([
          .. chunk,
          .. motion.Parts.Select(p => Turned(p.Mesh.Clone())),
        ])
      );
    }

    Assert.NotEmpty(motion.Parts);

    MeshData Turned(MeshData mesh) {
      ExMesh.RotateByShape(mesh, block);
      return mesh;
    }
  }

  private sealed class PlainEntity : BlockEntity;

  // Fails when the lip half a side draws is left out of the key: sides that draw the other half would share its mesh.
  [Theory]
  [InlineData("lathe")]
  [InlineData("drillingpress")]
  [InlineData("bellyhelve")]
  public void Sides_share_a_set_when_they_draw_the_same_lip_halves(
    string machine
  ) {
    using TestWorld world = World(machine);
    PartMeshes meshes = PartMeshes.Of(world.ClientApi);
    string[]? built = StageElements(machine)[^1];
    var faces = new Dictionary<PartMeshSet, string>();
    Block[] sides = Sides(world, machine);

    foreach (Block block in sides) {
      PartMeshSet set = meshes.Acquire(Spec(world, machine, block, built))!.Set;
      faces[set] = string.Join(
        '\n',
        MeshFaces.Of([set.Body, .. set.Parts.Select(p => p.Mesh)])
      );
    }

    Assert.Equal(4, sides.Length);
    Assert.InRange(faces.Count, 2, 3);
    Assert.Equal(faces.Count, faces.Values.Distinct().Count());
  }
}
