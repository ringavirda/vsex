using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The sand casting bed's trough as the client draws it: a thin stream on its floor while a canal end runs metal into
/// the basin, nothing once the pour stops, and the face of the stream falling from the trough's lip into the basin.
/// </summary>
public class SandBedStreamTests {
  private const string Pig = BlockEntitySandCastingBed.PigIronCode;

  private sealed record Pour(
    SandBedControlTests.Rig Rig,
    ClientTwin Twin,
    Func<int> Canal,
    Action<int> Charge
  ) {
    public BlockEntitySandCastingBed Bed => Rig.Bed;

    public void Tick() {
      ReflectionHelpers.Invoke(Bed, "OnServerTick", 1f);
      Twin.Sync();
      Twin.Frames(1f, 1);
    }

    // The twin's molten renderers in the order the bed builds them: the basin's pool, the trough's stream, then
    // the slots.
    public MoltenSurfaceRenderer Surface(int index) =>
      (MoltenSurfaceRenderer)
        ReflectionHelpers.GetProperty(
          (
            (System.Collections.IList)
              ReflectionHelpers.GetField(Twin.Twin, "_surfaces")!
          )[index]!,
          "Renderer"
        )!;
  }

  // A bed with its main channel still sand, so the basin keeps what it takes, a canal end at a side of its
  // principal outside the pit holding the given units, and the client's copy of the bed.
  private static Pour Ready(int units) {
    SandBedControlTests.Rig rig = SandBedControlTests.Stand();
    TestWorld world = rig.World;

    HashSet<BlockPos> footprint =
    [
      .. rig.Block.FootprintPositions(rig.Bed.Pos),
    ];
    BlockPos end = BlockFacing
      .HORIZONTALS.Select(f => rig.Bed.Pos.AddCopy(f))
      .First(p => !footprint.Contains(p));
    int held = units;
    BlockEntity canal = Substitute.For<BlockEntity, IMoltenCell>();
    var cell = (IMoltenCell)canal;
    cell.CellAmount.Returns(_ => held);
    cell.CellMetalType.Returns(Pig);
    cell.CellTemperature.Returns(1500f);
    cell.DrainMetal(Arg.Any<int>())
      .Returns(c => {
        int taken = Math.Min(held, c.Arg<int>());
        held -= taken;
        return taken;
      });
    world.Place(
      end,
      new Block { Code = new AssetLocation("iiex:canalend") },
      canal
    );

    world
      .ClientApi.ClassRegistry.CreateBlockEntityBehavior(
        Arg.Any<BlockEntity>(),
        "exlib.BEBehaviorMoltenCell"
      )
      .Returns(ci => new BEBehaviorMoltenCell(ci.Arg<BlockEntity>()));
    world
      .ClientApi.World.GetItem(Arg.Any<AssetLocation>())
      .Returns(ci => world.World.GetItem(ci.Arg<AssetLocation>()));
    // The drawing side reads the metal's baked texture and the viewer's camera.
    world.World.GetItem(new AssetLocation(Pig))!.Textures = new() {
      ["all"] = new CompositeTexture(
        new AssetLocation("block/metal/ingot/iron")
      ) {
        Baked = new BakedCompositeTexture(),
      },
    };
    EntityPlayer viewer = world.Player("viewer").Player.Entity;
    viewer.CameraPos = new Vec3d();
    world.ClientApi.World.Player.Entity.Returns(viewer);
    ClientTwin twin = ClientTwin.Stand(world, rig.Bed)[0];
    return new Pour(rig, twin, () => held, n => held = n);
  }

  // World x and z of a point of the shape's frame, in voxels, turned as the bed's surfaces turn.
  private static (float X, float Z) World(Pour pour, float x, float z) {
    float rotY = (pour.Bed.Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;
    float c = MathF.Cos(rotY);
    float s = MathF.Sin(rotY);
    float cx = x / 16f - 0.5f;
    float cz = z / 16f - 0.5f;
    return (
      pour.Bed.Pos.X + 0.5f + c * cx + s * cz,
      pour.Bed.Pos.Z + 0.5f - s * cx + c * cz
    );
  }

  // Fails when the trough follows the basin's fill (mutant: the stream's fill read from the basin), or keeps its
  // stream after the canal runs dry (mutant: Pouring never cleared).
  [Fact]
  public void The_trough_shows_a_thin_stream_only_while_the_canal_runs_in() {
    Pour pour = Ready(250);

    pour.Tick();

    Assert.True(pour.Bed.Pouring);
    Assert.Equal(
      BlockEntitySandCastingBed.StreamFill,
      pour.Surface(1).FillRatio
    );
    Assert.NotNull(pour.Surface(1).MetalStack);

    pour.Charge(0);
    pour.Tick();

    Assert.False(pour.Bed.Pouring);
    Assert.Equal(0f, pour.Surface(1).FillRatio);
    Assert.True(
      pour.Surface(0).FillRatio > 0f,
      "the basin emptied with the stream"
    );
  }

  // Fails when the stream's end over the basin draws no face (mutant: the renderers of the same block left out of
  // the faces), one in the plane of the trough's lip, or no side face (mutants: FallSurface left out; its width 7..9).
  [Fact]
  public void The_stream_falls_from_the_trough_lip_into_the_basin() {
    Pour pour = Ready(250);
    pour.Tick();
    MoltenSurfaceRenderer stream = pour.Surface(1);
    MoltenSurfaceRenderer pool = pour.Surface(0);
    Assert.True(pool.FillRatio > 0f);

    var steps = new List<MoltenStep>();
    stream.CollectSteps(steps);

    (float x, float z) = World(pour, 8f, 9f);
    MoltenStep lip = Assert.Single(
      steps,
      s =>
        MathF.Abs((s.X1 + s.X2) / 2f - x) < 0.001f
        && MathF.Abs((s.Z1 + s.Z2) / 2f - z) < 0.001f
    );
    float y = pour.Bed.Pos.Y;
    Assert.Equal(y + (11f + pool.FillRatio * 0.99f) / 16f, lip.Low, 0.0001f);
    Assert.Equal(
      y + (14f + BlockEntitySandCastingBed.StreamFill * 0.99f) / 16f,
      lip.High,
      0.0001f
    );
    Assert.Equal(
      1.8f / 16f,
      MathF.Abs(lip.X2 - lip.X1) + MathF.Abs(lip.Z2 - lip.Z1),
      0.0001f
    );
    foreach (float side in new[] { 7.1f, 8.9f }) {
      (float sx, float sz) = World(pour, side, 9.5f);
      Assert.Contains(
        steps,
        s =>
          MathF.Abs((s.X1 + s.X2) / 2f - sx) < 0.001f
          && MathF.Abs((s.Z1 + s.Z2) / 2f - sz) < 0.001f
      );
    }
  }

  // Fails when the stream draws its side face under the trough floor's overhang, where it lies in the floor and in the
  // plane of the rim (mutant: the floor left out of the renderers' solids).
  [Fact]
  public void The_stream_draws_no_face_inside_the_trough_floor() {
    Pour pour = Ready(250);
    pour.Tick();
    var steps = new List<MoltenStep>();
    pour.Surface(1).CollectSteps(steps);

    (float x, float z) = World(pour, 7f, 11f);
    Assert.DoesNotContain(
      steps,
      s =>
        MathF.Abs((s.X1 + s.X2) / 2f - x) < 0.001f
        && MathF.Abs((s.Z1 + s.Z2) / 2f - z) < 0.001f
    );
    Assert.NotEmpty(steps);
  }
}
