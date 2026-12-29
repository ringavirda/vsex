using System;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A hand pour through a filler cell of a multi-cell sink, by the shank ladle and the vanilla crucible.</summary>
public sealed class HandPourFillerTests : IDisposable {
  private const float Hot = 1400f;
  private const string PatchId = "iiextest.cruciblefiller";

  public HandPourFillerTests() =>
    new Harmony(PatchId)
      .CreateClassProcessor(
        AccessTools.TypeByName(
          "ExpandedLib.Industry.Molten.CrucibleFillerPourPatch"
        )
      )
      .Patch();

  public void Dispose() => new Harmony(PatchId).UnpatchAll(PatchId);

  private sealed record Piece(CastingCellScenes Rig, BlockPos Cell, Vec3d Hit) {
    public int Filled =>
      Rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount;

    public BlockSelection Selection =>
      new() {
        Position = Cell.Copy(),
        Face = BlockFacing.UP,
        HitPosition = Hit.Clone(),
      };
  }

  // The flask turned to side with every piece bedded, and a pressed piece that lies outside the principal cell, under
  // a filler of the flask: the hit is in the filler's own frame and misses cup and pieces when read as the principal's.
  private static Piece Pressed(string station, string side) {
    bool isLong = station == "longflask";
    CastingCellScenes rig = isLong
      ? CastingCellScenes.RammedFullLongFlask(side)
      : CastingCellScenes.RammedFullFloorFlask(side);
    rig.CanalAt(FeedSide.Left);
    ItemStack pattern = rig.ShippedPatternStack(
      isLong ? "castflywheelboss" : "castgratebars"
    );
    do {
      rig.Interact(pattern);
      Assert.Null(rig.LastError);
      while (
        rig.Cell.Spec!.Core is { } core && rig.Cell.Cores < rig.Cell.Pressed
      ) {
        rig.Interact(rig.CoreStack(core));
        Assert.Null(rig.LastError);
      }
    } while (rig.Cell.Pressed < rig.Cell.Spec!.Pieces);

    foreach (Cuboidf voxels in rig.Cell.Spec!.PressedBoxes(rig.Cell.Pressed)) {
      Cuboidf turned = ExOrientation.RotateBoxes(
        [
          new Cuboidf(
            voxels.X1 / 16f,
            voxels.Y1 / 16f,
            voxels.Z1 / 16f,
            voxels.X2 / 16f,
            (voxels.Y1 + 1f) / 16f,
            voxels.Z2 / 16f
          ),
        ],
        ExOrientation.AngleFromSide(side)
      )[0];
      var world = new Vec3d(turned.MidX, turned.MidY, turned.MidZ);
      var offset = new Vec3i(
        (int)Math.Floor(world.X),
        (int)Math.Floor(world.Y),
        (int)Math.Floor(world.Z)
      );
      Vec3d local = world.AddCopy(-offset.X, -offset.Y, -offset.Z);
      if (offset.Equals(new Vec3i(0, 0, 0)) || Takes(rig, local))
        continue;
      BlockPos cell = rig.Cell.Pos.AddCopy(offset.X, offset.Y, offset.Z);
      rig.World.PlaceFiller(cell, principal: rig.Cell.Pos);
      return new Piece(rig, cell, local);
    }
    throw new InvalidOperationException(
      $"{station} {side} presses no piece outside its principal cell"
    );
  }

  private static bool Takes(CastingCellScenes rig, Vec3d hit) {
    rig.Cell.BeginFill(hit);
    bool taken = (bool)ReflectionHelpers.GetField(rig.Cell, "_pourAccepted")!;
    rig.Cell.OnPourOver();
    return taken;
  }

  private static bool BlockTakesClick(Piece piece, ItemStack held) {
    piece.Rig.Player.InventoryManager.ActiveHotbarSlot.Itemstack = held;
    return piece
      .Rig.World.GetBlock(piece.Cell)
      .OnBlockInteractStart(
        piece.Rig.World.World,
        piece.Rig.Player,
        piece.Selection
      );
  }

  private sealed class Crucible {
    private readonly IPlayer _player;

    public Crucible(CastingCellScenes rig, int units)
      : this(rig.World, rig.Player, units, CastingCellScenes.Metal) { }

    public Crucible(TestWorld world, IPlayer player, int units, string code) {
      _player = player;
      player.Entity.World = world.World;
      player.Entity.WatchedAttributes.SetString("playerUID", "crucible");
      world.World.PlayerByUid("crucible").Returns(player);
      Block block = TestBlocks.Configure(
        new BlockSmeltedContainer(),
        "game:crucible-blue-smelted",
        161
      );
      var stack = new ItemStack(block);
      ItemStack metal = MoltenMetal.CreateStack(world.World, code, Hot)!;
      ((BlockSmeltedContainer)block).SetContents(stack, metal, units);
      block.SetTemperature(world.World, stack, Hot);
      Slot = new DummySlot(stack);
    }

    public DummySlot Slot { get; }

    public int Units => Slot.Itemstack!.Attributes.GetInt("units");

    public EnumHandHandling Start(BlockSelection aim) {
      var handling = EnumHandHandling.NotHandled;
      Slot.Itemstack!.Collectible.OnHeldInteractStart(
        Slot,
        _player.Entity,
        aim,
        null,
        true,
        ref handling
      );
      return handling;
    }

    public bool Step(float seconds, BlockSelection aim) =>
      Slot.Itemstack!.Collectible.OnHeldInteractStep(
        seconds,
        Slot,
        _player.Entity,
        aim,
        null
      );

    public void Stop(BlockSelection aim) =>
      Slot.Itemstack!.Collectible.OnHeldInteractStop(
        1f,
        Slot,
        _player.Entity,
        aim,
        null
      );
  }

  private static int Offered(CastingCellScenes rig) {
    var metal = new ItemStack(
      rig.World.World.GetItem(new AssetLocation(CastingCellScenes.Metal))
    );
    int amount = 2;
    ((ILiquidMetalSink)rig.Cell).ReceiveLiquidMetal(metal, ref amount, Hot);
    return 2 - amount;
  }

  // Fails when the filler swallows the ladle's click (mutant: PoursInto's footprint arm false), or the hit offset is
  // dropped or counted twice on the ladle's path.
  [Theory]
  [InlineData("floorflask", "n")]
  [InlineData("floorflask", "e")]
  [InlineData("floorflask", "s")]
  [InlineData("floorflask", "w")]
  [InlineData("longflask", "n")]
  [InlineData("longflask", "e")]
  [InlineData("longflask", "s")]
  [InlineData("longflask", "w")]
  public void A_ladle_pours_on_a_piece_through_a_filler(
    string station,
    string side
  ) {
    Piece piece = Pressed(station, side);
    var hand = new LadlePourInTests.Hand(
      piece.Rig,
      600,
      Hot,
      piece.Hit,
      piece.Cell
    );
    Assert.False(BlockTakesClick(piece, hand.Slot.Itemstack!));

    hand.Start();
    Assert.True(hand.Step(1.67f));
    hand.Stop(piece.Cell);

    Assert.Equal(50, piece.Filled);
    Assert.Equal(600 - piece.Filled, hand.Units);
    Assert.Equal(0, Offered(piece.Rig));
  }

  // Fails when the crucible is swallowed, the patch gives the filler no sink, or FillerSink drops or doubles
  // the offset (mutants: PoursInto crucible arm false; SinkFor null on a filler; BeginFill hit as is or twice).
  [Theory]
  [InlineData("floorflask", "n")]
  [InlineData("floorflask", "e")]
  [InlineData("floorflask", "s")]
  [InlineData("floorflask", "w")]
  [InlineData("longflask", "n")]
  [InlineData("longflask", "e")]
  [InlineData("longflask", "s")]
  [InlineData("longflask", "w")]
  public void A_crucible_pours_on_a_piece_through_a_filler(
    string station,
    string side
  ) {
    Piece piece = Pressed(station, side);
    var crucible = new Crucible(piece.Rig, 100);
    Assert.False(BlockTakesClick(piece, crucible.Slot.Itemstack!));

    Assert.Equal(
      EnumHandHandling.PreventDefault,
      crucible.Start(piece.Selection)
    );
    for (int step = 0; step < 3; step++)
      Assert.True(crucible.Step(1f, piece.Selection));
    crucible.Stop(piece.Selection);

    Assert.Equal(6, piece.Filled);
    Assert.Equal(100 - piece.Filled, crucible.Units);
    Assert.Equal(0, Offered(piece.Rig));
  }

  // Fails when the patched lookup loses the sink of the aimed block itself (mutant: SinkFor's first return dropped).
  [Fact]
  public void A_crucible_still_pours_on_the_principal_cell() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.ShippedPatternStack("bushblankbrass"));
    var crucible = new Crucible(rig, 100);
    var aim = new BlockSelection {
      Position = rig.Cell.Pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.65, 0.9, 0.7),
    };

    crucible.Start(aim);
    crucible.Step(1f, aim);

    Assert.Equal(98, crucible.Units);
    Assert.Equal(2, rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount);
  }

  // Fails when a filler lets a vessel through though its principal takes no pour (mutant: the crucible arm true for
  // any principal), or lets any held block through (mutant: the footprint arm true for any held block).
  [Fact]
  public void A_filler_of_no_sink_and_a_block_that_pours_nothing_stay_swallowed() {
    Piece piece = Pressed("floorflask", "n");
    var plain = TestBlocks.Configure(new Block(), "game:plain", 162);
    Assert.True(BlockTakesClick(piece, new ItemStack(plain)));

    var crucible = new Crucible(piece.Rig, 100);
    var ladle = new LadlePourInTests.Hand(
      piece.Rig,
      600,
      Hot,
      piece.Hit,
      piece.Cell
    );
    BlockPos principal = piece.Cell.AddCopy(0, 3, 0);
    BlockPos cell = principal.UpCopy();
    piece.Rig.World.Place(principal, plain);
    piece.Rig.World.PlaceFiller(cell, principal: principal);
    Piece idle = piece with { Cell = cell };

    Assert.True(BlockTakesClick(idle, crucible.Slot.Itemstack!));
    Assert.True(BlockTakesClick(idle, ladle.Slot.Itemstack!));
  }

  // Units of 2 offered with no pour begun.
  private static int Unbegun(
    TestWorld world,
    ILiquidMetalSink sink,
    string code
  ) {
    ItemStack metal = MoltenMetal.CreateStack(world.World, code, Hot)!;
    int amount = 2;
    sink.ReceiveLiquidMetal(metal, ref amount, Hot);
    return 2 - amount;
  }

  // Fails when the bed takes a pour begun off its principal cell (mutant: _pourAccepted ignored or set true), none
  // on it (mutant: never set), or keeps one past its end (mutant: OnPourOver keeps it).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_hand_pour_on_the_casting_bed_is_taken_at_the_basin_only(
    bool ladle
  ) {
    SandBedControlTests.Rig rig = SandBedControlTests.Stand();
    const string pig = BlockEntitySandCastingBed.PigIronCode;
    BEBehaviorMoltenCell basin = rig.Bed.GetBehavior<BEBehaviorMoltenCell>()!;
    var fillers = rig
      .Block.FootprintPositions(rig.Bed.Pos)
      .Where(p => !p.Equals(rig.Bed.Pos))
      .ToList();
    Assert.NotEmpty(fillers);

    int Pour(BlockPos at) {
      var hit = new Vec3d(0.5, 0.9, 0.5);
      if (ladle) {
        var hand = new LadlePourInTests.Hand(
          rig.World,
          rig.Player.Player,
          600,
          1600f,
          hit,
          at,
          pig
        );
        hand.Start();
        hand.Step(1.67f);
        hand.Stop(at);
        return 600 - hand.Units;
      }
      var crucible = new Crucible(rig.World, rig.Player.Player, 100, pig);
      var aim = new BlockSelection {
        Position = at.Copy(),
        Face = BlockFacing.UP,
        HitPosition = hit,
      };
      crucible.Start(aim);
      crucible.Step(1f, aim);
      crucible.Stop(aim);
      return 100 - crucible.Units;
    }

    foreach (BlockPos filler in fillers) {
      Assert.Equal(0, Pour(filler));
      Assert.Equal(0, basin.CellAmount);
    }
    int taken = Pour(rig.Bed.Pos);
    Assert.Equal(ladle ? 50 : 2, taken);
    Assert.Equal(taken, basin.CellAmount);
    // The ended pour leaves nothing accepted.
    Assert.Equal(0, Unbegun(rig.World, rig.Bed, pig));
  }

  // Each side uses another cell edge. Fails when a bound of InPrincipalCell is dropped, a pour begun off the bowl
  // is taken (mutant: _pourAccepted ignored) or kept past its end (mutant: OnPourOver keeps it).
  [Theory]
  [InlineData(0, 1)]
  [InlineData(0, -1)]
  [InlineData(1, 0)]
  [InlineData(-1, 0)]
  public void A_placed_shank_ladle_takes_a_pour_at_its_bowl_only(int x, int z) {
    Piece piece = Pressed("floorflask", "n");
    CastingCellScenes rig = piece.Rig;
    BlockPos bowl = rig.Cell.Pos.AddCopy(0, 6, 0);
    BlockPos shank = bowl.AddCopy(x, 0, z);
    var placed = new BlockEntityShankLadle {
      Pos = bowl,
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-shankladle-riveted-dried-n",
        163
      ),
    };
    rig.World.Place(bowl, placed.Block, placed);
    rig.World.Attach(placed);
    rig.World.PlaceFiller(shank, principal: bowl);

    var crucible = new Crucible(rig, 100);
    var aim = new BlockSelection {
      Position = shank,
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.45, 0.5),
    };
    crucible.Start(aim);
    crucible.Step(1f, aim);
    crucible.Stop(aim);
    Assert.Equal(100, crucible.Units);
    Assert.Equal(0, placed.CurrentUnitAmount);

    aim.Position = bowl;
    crucible.Start(aim);
    crucible.Step(1f, aim);
    Assert.Equal(98, crucible.Units);
    Assert.Equal(2, placed.CurrentUnitAmount);
    crucible.Stop(aim);
    Assert.Equal(0, Unbegun(rig.World, placed, CastingCellScenes.Metal));
  }
}
