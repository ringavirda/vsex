using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using BoilerState = PipesAndPowerExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// A boiler at the edge of the loaded chunks stands still while its steam pipe, its exhaust run or
/// a cell of its own is unloaded, and goes on from the same water and steam once it is back.
/// </summary>
public class BoilerChunkEdgeTests {
  #region Fixtures

  private const float Water = 600f;
  private const float Steam = 800f;

  /// <summary>A boiling Cornish boiler with <c>steam</c> pipes up from its steam neck, sealed, and,
  /// unless <c>flue</c> is null, an exhaust outlet with that many pipes and a chimney above it.</summary>
  internal sealed class Plant {
    public readonly Scene Scene = new Scene().Network(
      "pipe",
      s => new PipeNetwork(s)
    );
    public readonly BoilerFixture Boiler;

    public Plant(BlockPos at, int? flue = null, int steam = 1) {
      Boiler = new BoilerFixture(Scene, at);
      Boiler.Block.Attributes = new JsonObject(
        JToken.Parse(
          "{ fillerOffsets: [{ x: -1, y: 0, z: 0 }], fastForward: 'loaded' }"
        )
      );
      BlockPos attach = Boiler.SteamPipeAttachPos;
      for (int i = 0; i < steam; i++)
        EnginePlant.Pipe(Scene, attach.UpCopy(i), "ud", 40);
      Scene.Block(attach.UpCopy(steam), PpexScenes.Cap(51));
      Scene.Block(attach.DownCopy(), PpexScenes.Cap(51));

      if (flue is { } pipes) {
        BlockPos cell = Boiler.Block.ExhaustOutletWorldPos(at);
        var outlet = new BlockEntityPipeOutlet();
        Scene.World.Place(cell, PpexScenes.UpOutlet(96), outlet);
        Scene.World.Initialize(outlet);
        for (int i = 1; i <= pipes; i++)
          EnginePlant.Pipe(Scene, cell.UpCopy(i), "ud", 40);
        Scene.Block(cell.UpCopy(pipes + 1), PpexScenes.Chimney(97));
      }
      Scene.Build();
      Boiler.Prime(BoilerState.Boiling, Water, Steam);
    }

    public float WaterVolume =>
      (float)ReflectionHelpers.GetField(Boiler.Be, "_waterVolume")!;

    public bool PileBurning =>
      Scene
        .EntityAt<BlockEntityCoalPile>(
          Boiler.Block.FuelWorldPos(Boiler.Be.Pos)
        )!
        .IsBurning;

    public void AssertStandsWithout(BlockPos cell) {
      Scene.World.UnloadChunkAt(cell);

      Scene.Step(15);

      Assert.Equal(Steam, Boiler.SteamVolume);
      Assert.Equal(Water, WaterVolume);
      Assert.True(PileBurning, "a fire at the chunk edge was put out");
    }
  }

  #endregion

  #region Standing still

  // Fails when the steam pipe's cell is not asked for: the neck reads as open and blows down.
  [Fact]
  public void An_unloaded_steam_pipe_holds_the_boiler() {
    var plant = new Plant(new BlockPos(5, 30, 5));

    plant.AssertStandsWithout(plant.Boiler.SteamPipeAttachPos);
  }

  // Fails when the firebox cell is not asked for: the fire reads as out.
  [Fact]
  public void An_unloaded_firebox_holds_the_boiler() {
    var plant = new Plant(new BlockPos(5, 8, 31));
    BlockPos fuel = plant.Boiler.Block.FuelWorldPos(plant.Boiler.Be.Pos);
    Assert.Equal(32, fuel.Z);

    plant.AssertStandsWithout(fuel);
  }

  // Fails when the body cells beside the boiler's own block are not asked for.
  [Fact]
  public void An_unloaded_body_cell_holds_the_boiler() {
    var plant = new Plant(new BlockPos(31, 8, 5));
    BlockPos body = Assert
      .Single(
        StructureFillers.FootprintCells(
          (IFillerHost)plant.Boiler.Block,
          plant.Boiler.Be.Pos,
          plant.Boiler.Block.StructureAngle
        )
      )
      .Pos;
    Assert.Equal(32, body.X);

    plant.AssertStandsWithout(body);
  }

  // Fails when the outlet cell is not asked for: a run never loaded reads as none.
  [Fact]
  public void An_unloaded_exhaust_outlet_holds_the_boiler() {
    var plant = new Plant(new BlockPos(5, 8, 35));
    BlockPos outlet = plant.Boiler.Block.ExhaustOutletWorldPos(
      plant.Boiler.Be.Pos
    );
    Assert.Equal(31, outlet.Z);

    plant.AssertStandsWithout(outlet);
  }

  // Fails when only the outlet of the exhaust run is asked for. At 28 the run crosses into the
  // unloaded chunk; at 27 it ends under it, with the chimney beyond.
  [Theory]
  [InlineData(28)]
  [InlineData(27)]
  public void An_unloaded_flue_end_holds_the_boiler(int y) =>
    new Plant(new BlockPos(5, y, 5), flue: 3).AssertStandsWithout(
      new BlockPos(5, 32, 1)
    );

  // Fails when only the first pipe of the steam run is asked for: a relief valve further on lifts nothing
  // while its chunk is away. With four pipes the run crosses into the unloaded chunk; with two it ends under it.
  [Theory]
  [InlineData(4)]
  [InlineData(2)]
  public void An_unloaded_part_of_the_steam_run_holds_the_boiler(int pipes) {
    var plant = new Plant(new BlockPos(5, 28, 5), steam: pipes);
    BlockPos first = plant.Boiler.SteamPipeAttachPos;
    Assert.Equal(30, first.Y);

    plant.AssertStandsWithout(first.UpCopy(2));
  }

  // Fails when a hold outlives the chunk's return, or a boiler with all it needs loaded is held.
  [Fact]
  public void The_boiler_goes_on_once_the_chunk_is_back() {
    var plant = new Plant(new BlockPos(5, 27, 5), flue: 3);
    var far = new BlockPos(5, 32, 1);
    plant.AssertStandsWithout(far);

    plant.Scene.World.LoadChunkAt(far);
    plant.Scene.Step(3);

    Assert.True(plant.WaterVolume < Water, "the boiler never boiled again");
  }

  // Fails when the water of the days stood still evaporates at once on the chunk's return.
  [Fact]
  public void The_days_stood_still_evaporate_nothing() {
    var plant = new Plant(new BlockPos(5, 30, 5));
    BlockPos pipe = plant.Boiler.SteamPipeAttachPos;
    plant.Scene.Step();
    float before = plant.WaterVolume;
    plant.Scene.World.UnloadChunkAt(pipe);
    plant.Scene.World.AdvanceDays(30);
    plant.Scene.Step();

    plant.Scene.World.LoadChunkAt(pipe);
    plant.Scene.Step();

    Assert.InRange(plant.WaterVolume, before - 2.5f, before);
  }

  #endregion

  #region A server that stalls

  // Fails when a loaded machine is handed the whole length of a stalled server tick: the boiler makes 40
  // seconds of steam at once, with nothing let out between, and bursts in that one tick.
  [Fact]
  public void A_stalled_server_tick_bursts_no_boiler() {
    var plant = new Plant(new BlockPos(5, 8, 5));

    plant.Scene.World.FireBlockEntityTicks(40f);

    Assert.Same(
      plant.Boiler.Be,
      plant.Scene.World.GetBlockEntity(plant.Boiler.Be.Pos)
    );
    Assert.InRange(plant.Boiler.Be.InternalPressure, 3f, 5f);
  }

  #endregion
}
