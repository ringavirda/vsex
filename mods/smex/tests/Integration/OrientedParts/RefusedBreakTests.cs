using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using SteelmakingExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>A machine, pipe, canal or barrel of ppex or smex whose break is refused, as a reinforcement refuses
/// it, keeps everything; the first break that is allowed takes it as it always did.</summary>
public class RefusedBreakTests {
  private static readonly BlockPos At = new(500, 20, 500);

  private static void Strike(
    TestWorld world,
    BlockPos pos,
    bool exploded,
    int times = 1,
    IPlayer? by = null
  ) {
    for (int i = 0; i < times; i++) {
      Block block = world.GetBlock(pos);
      if (!exploded) {
        block.OnBlockBroken(world.World, pos.Copy(), by);
        continue;
      }
      block.OnBlockExploded(
        world.World,
        pos.Copy(),
        pos.AddCopy(3, 0, 0),
        EnumBlastType.RockBlast,
        null
      );
      world.World.BulkBlockAccessor.Commit();
    }
  }

  private static int Sounds(TestWorld world) =>
    world
      .World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt));

  private static List<BlockPos> Fillers(TestWorld world) {
    var cells = new List<BlockPos>();
    for (int x = -8; x <= 8; x++)
      for (int y = -8; y <= 8; y++)
        for (int z = -8; z <= 8; z++)
          if (
            world.GetBlock(At.AddCopy(x, y, z)) is BlockStructureFiller filler
            && filler.Id != 0
          )
            cells.Add(At.AddCopy(x, y, z));
    return cells;
  }

  // Fails for a machine that removes its fillers before the base call, or without asking whether it still stands.
  [Theory]
  [InlineData("ppex:boilercornish-", false)]
  [InlineData("ppex:boilercornish-", true)]
  [InlineData("ppex:boilerlancashire-", false)]
  [InlineData("ppex:boilerlancashire-", true)]
  [InlineData("ppex:enginewatt-", false)]
  [InlineData("ppex:enginewatt-", true)]
  [InlineData("ppex:enginecornish-", false)]
  [InlineData("ppex:enginecornish-", true)]
  [InlineData("ppex:mpfluidpump-", false)]
  [InlineData("ppex:mpfluidpump-", true)]
  [InlineData("ppex:manualfluidpump-", false)]
  [InlineData("ppex:manualfluidpump-", true)]
  [InlineData("smex:mpblower-", false)]
  [InlineData("smex:mpblower-", true)]
  [InlineData("smex:converterbessemer-", false)]
  [InlineData("smex:converterbessemer-", true)]
  public void A_machine_that_stays_keeps_its_unseen_cells(
    string machine,
    bool exploded
  ) {
    Block[] sides =
    [
      .. LoadedLine.Blocks.Where(b =>
        b.Code.ToString().StartsWith(machine, StringComparison.Ordinal)
      ),
    ];
    Assert.NotEmpty(sides);
    foreach (Block side in sides) {
      Block block = RefusingBehavior.Guarded(side);
      var world = new TestWorld();
      foreach (Block other in sides)
        world.Register(other);
      world.Place(At, block);
      var host = (IFillerHost)block;
      BlockPos[] own =
      [
        .. StructureFillers
          .FootprintCells(host, At, host.StructureAngle)
          .Select(c => c.Pos.Copy()),
      ];
      Assert.NotEmpty(own);
      foreach (BlockPos cell in own)
        world.PlaceFiller(cell, principal: At);
      int raised = Fillers(world).Count;

      Strike(world, At, exploded, times: 3);
      Assert.Same(block, world.GetBlock(At));
      Assert.Equal(raised, Fillers(world).Count);

      if (!exploded)
        Strike(world, own[0], exploded);
      Assert.Same(block, world.GetBlock(At));
      Assert.Equal(raised, Fillers(world).Count);
      Assert.Empty(world.Drops);

      RefusingBehavior.Release(block);
      Strike(world, At, exploded);
      Assert.Equal(0, world.GetBlock(At).Id);
      Assert.Empty(Fillers(world));
    }
  }

  // Fails when a network block leaves its run before the base call, or stays a node once it is broken.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_pipe_that_stays_keeps_its_place_in_the_run(bool exploded) {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    Block pipe = RefusingBehavior.Guarded(
      OrientedPartsScene.Loaded("ppex:pipe-straight-ns-iron")
    );
    BlockPos[] run = [At.NorthCopy(), At, At.SouthCopy()];
    foreach (BlockPos pos in run) {
      var be = new BlockEntityPipe();
      world.Place(pos, pipe, be);
      world.Initialize(be);
    }

    Strike(world, At, exploded, times: 3);

    Assert.NotNull(world.NetworkAt(At));
    Assert.Same(world.NetworkAt(run[0]), world.NetworkAt(At));
    Assert.Same(world.NetworkAt(run[0]), world.NetworkAt(run[2]));
    Assert.Empty(world.Drops);

    RefusingBehavior.Release(pipe);
    Strike(world, At, exploded);
    Assert.Null(world.NetworkAt(At));
    Assert.NotSame(world.NetworkAt(run[0]), world.NetworkAt(run[2]));
  }

  /// <summary>Parks a barrel or mold with 120 units of iron at the line's second piece.</summary>
  /// <returns>The vessel's block and the key its units are kept under.</returns>
  private static (Block Block, string Key) Park(
    CanalLine line,
    string piece,
    string vessel
  ) {
    TestWorld world = line.Scene.World;
    bool barrel = vessel == "barrel";
    string key = barrel
      ? MoltenContents.BarrelUnitsKey
      : MoltenContents.MoldUnitsKey;
    Block block = barrel
      ? TestBlocks.Configure(new BlockMoltenBarrel(), "smex:moltenbarrel", 950)
      : MoltenClock.DoubleIngotMold();
    world.Register(block);
    var parked = new ItemStack(block);
    MoltenContents.Write(
      parked,
      key,
      MoltenMetal.CreateStack(world.World, MoltenClock.Iron, 1700f)!,
      120
    );
    if (piece == "pedestal")
      line.Pedestal.AddMold(parked);
    else if (barrel)
      line.Tap.AddBarrel(parked);
    else
      line.Tap.AddMold(parked);
    return (block, key);
  }

  // Fails when the tap or pedestal hands its vessel out before the base call or without asking whether it still
  // stands.
  [Theory]
  [InlineData("tap", "barrel", false)]
  [InlineData("tap", "barrel", true)]
  [InlineData("tap", "mold", false)]
  [InlineData("tap", "mold", true)]
  [InlineData("pedestal", "mold", false)]
  [InlineData("pedestal", "mold", true)]
  public void A_canal_piece_that_stays_keeps_its_parked_vessel(
    string piece,
    string vessel,
    bool exploded
  ) {
    var line = new CanalLine("start", piece);
    TestWorld world = line.Scene.World;
    (Block block, string key) = Park(line, piece, vessel);
    BlockPos pos = line[1].Pos.Copy();
    Block canal = world.GetBlock(pos);
    RefusingBehavior.Guard(canal);

    Strike(world, pos, exploded, times: 3);

    Assert.Empty(world.Drops);
    Assert.True(
      piece == "pedestal" ? line.Pedestal.IsMold : line.Tap.HasContent
    );

    RefusingBehavior.Release(canal);
    Strike(world, pos, exploded);
    ItemStack drop = Assert.Single(
      world.Drops,
      d => d.Collectible.Code.Equals(block.Code)
    );
    Assert.Equal(120, MoltenContents.Read(drop, key, world.World).units);
  }

  // Fails when a creative break hands the parked vessel out, or a survival one keeps it.
  [Theory]
  [InlineData("tap", "barrel")]
  [InlineData("tap", "mold")]
  [InlineData("pedestal", "mold")]
  public void A_creative_break_drops_no_parked_vessel(
    string piece,
    string vessel
  ) {
    foreach (
      EnumGameMode mode in new[]
      {
        EnumGameMode.Creative,
        EnumGameMode.Survival,
      }
    ) {
      var line = new CanalLine("start", piece);
      TestWorld world = line.Scene.World;
      (Block block, _) = Park(line, piece, vessel);
      TestPlayer player = world.Player();
      player.GameMode = mode;
      BlockPos pos = line[1].Pos.Copy();

      Strike(world, pos, exploded: false, by: player.Player);

      Assert.Equal(0, world.GetBlock(pos).Id);
      Assert.Equal(
        mode == EnumGameMode.Creative ? 0 : 1,
        world.Drops.Count(d => d.Collectible.Code.Equals(block.Code))
      );
    }
  }

  // Fails when a canal with liquid metal hisses, loses metal or leaves its run ahead of the base call.
  [Fact]
  public void A_canal_that_stays_keeps_its_metal_and_makes_no_sound() {
    var line = new CanalLine("start", "straight", "straight");
    TestWorld world = line.Scene.World;
    Assert.True(line.Pour(1, 20) > 0);
    float held = line[1].CellAmount;
    BlockPos pos = line[1].Pos.Copy();
    Block canal = world.GetBlock(pos);
    RefusingBehavior.Guard(canal);
    int sounds = Sounds(world);

    Strike(world, pos, exploded: false, times: 3);

    Assert.Equal(sounds, Sounds(world));
    Assert.Equal(held, line[1].CellAmount);
    Assert.Same(world.NetworkAt(line[0].Pos), world.NetworkAt(line[2].Pos));
    Assert.Empty(world.Drops);

    RefusingBehavior.Release(canal);
    Strike(world, pos, exploded: false);
    Assert.True(Sounds(world) > sounds);
    Assert.Null(world.NetworkAt(pos));
  }

  // Fails when a refused strike pays the canal's drops.
  [Fact]
  public void A_clogged_canal_pays_its_own_metal_once() {
    var line = new CanalLine("start", "straight", "straight");
    TestWorld world = line.Scene.World;
    world.RegisterItem("game:metalbit-iron");
    line.Pour(1, 20, 300f);
    ReflectionHelpers.Invoke(line[1], "UpdateThermal", world.World);
    Assert.True(line[1].Solidified);
    int bits = line[1].GetSolidifiedDrop(world.World)!.StackSize;
    BlockPos pos = line[1].Pos.Copy();
    Block canal = world.GetBlock(pos);
    RefusingBehavior.Guard(canal);

    Strike(world, pos, exploded: false, times: 3);
    Assert.Empty(world.Drops);

    RefusingBehavior.Release(canal);
    Strike(world, pos, exploded: false);
    Assert.Equal(
      bits,
      world
        .Drops.Where(d => d.Collectible.Code.ToString() == "game:metalbit-iron")
        .Sum(d => d.StackSize)
    );
  }

  // Fails when a barrel of liquid metal hisses ahead of the base call.
  [Fact]
  public void A_barrel_that_stays_keeps_its_metal_and_makes_no_sound() {
    var world = new TestWorld();
    MoltenClock.RegisterMetals(world);
    Block block = TestBlocks.Configure(
      new BlockMoltenBarrel(),
      "smex:moltenbarrel",
      950
    );
    var be = new BlockEntityMoltenBarrel();
    world.Place(At, block, be);
    world.Attach(be);
    int units = 30;
    be.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, MoltenClock.Iron, 1700f)!,
      ref units,
      1700f
    );
    RefusingBehavior.Guard(block);
    int sounds = Sounds(world);

    Strike(world, At, exploded: false, times: 3);

    Assert.Equal(sounds, Sounds(world));
    Assert.Equal(30, be.CurrentUnitAmount);
    Assert.Empty(world.Drops);

    RefusingBehavior.Release(block);
    Strike(world, At, exploded: false);
    Assert.True(Sounds(world) > sounds);
    Assert.Equal(0, world.GetBlock(At).Id);
  }
}
