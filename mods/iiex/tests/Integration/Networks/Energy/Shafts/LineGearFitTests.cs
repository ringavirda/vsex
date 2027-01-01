using System;
using System.IO;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The line gear a cast main shaft cell takes: what its fit spends and refuses, the ring a 21 wheel holds, and what a take-off and a break give back.</summary>
[Collection(IiexWorldCollection.Name)]
public class LineGearFitTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const string ShaftCode = "iiex:mpenergy-shaft-main-ns";

  private readonly TestWorld _world = LoadFitted(shared.World);

  private static TestWorld LoadFitted(TestWorld world) {
    foreach (string wheel in new[] { "16", "21", "11" })
      foreach (string orientation in new[] { "ns", "we", "ud" })
        world
          .World.GetBlock(
            new AssetLocation(
              $"iiex:mpenergy-shaft-linegear{wheel}-{orientation}"
            )
          )
          .OnLoaded(world.Api);
    return world;
  }

  private Block Get(string code) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    block.OnLoaded(_world.Api);
    return block;
  }

  private ItemStack Stack(string code, int count = 1) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private string CodeAt(BlockPos cell) =>
    _world.World.BlockAccessor.GetBlock(cell).Code.Path;

  private TestPlayer Survivor(BlockPos cell, int keys) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.OffHandSlot.Itemstack = Stack("game:hammer-iron");
    player.Hotbar[1].Itemstack = keys > 0 ? Stack("iiex:shaftkey", keys) : null;
    return player;
  }

  // A shaft standing on a floor of its own in the cell, put there by a creative placement.
  private BlockPos Main(BlockPos cell) {
    BlockPos ground = cell.DownCopy();
    _world.Place(
      ground,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    TestPlayer maker = _world.Player();
    maker.GameMode = EnumGameMode.Creative;
    maker.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Block shaft = Get(ShaftCode);
    string failure = "";
    Assert.True(
      shaft.TryPlaceBlock(
        _world.World,
        maker.Player,
        new ItemStack(shaft),
        new BlockSelection {
          Position = ground.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        },
        ref failure
      )
    );
    return cell;
  }

  // The cell with no floor of its own, held between two shafts on floors along its axis, so its ring and side cells are air.
  private BlockPos Anchored(BlockPos cell) {
    foreach (int dz in new[] { -1, 1 }) {
      BlockPos end = cell.AddCopy(0, 0, dz);
      _world.Place(
        end.DownCopy(),
        _world.World.GetBlock(new AssetLocation("game:rock-granite"))
      );
      _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, end);
    }
    _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, cell);
    return cell;
  }

  private BlockPos Cell() => Anchored(shared.Cell(5));

  private object? Reflect(string type, string method, params object[] args) =>
    typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling." + type)!
      .GetMethod(method)!
      .Invoke(null, args);

  private object NewPacket(
    string type,
    params (string Name, object Value)[] set
  ) {
    object packet = System.Activator.CreateInstance(
      typeof(HandAssemblySpec).Assembly.GetType(
        "ExpandedLib.Assembling." + type
      )!
    )!;
    foreach ((string name, object value) in set)
      packet.GetType().GetField(name)!.SetValue(packet, value);
    return packet;
  }

  private string[] _args = [];

  private string? Fit(TestPlayer player, BlockPos cell, string itemCode) {
    object packet = NewPacket(
      "AssemblyFit",
      ("X", cell.X),
      ("Y", cell.Y),
      ("Z", cell.Z),
      ("HitX", 0.5),
      ("HitY", 0.5),
      ("HitZ", 0.5),
      ("Slot", player.ActiveNumber),
      ("ItemCode", itemCode)
    );
    object? result = Reflect(
      "HandAssemblyServer",
      "Fit",
      _world.World,
      player.Player,
      packet
    );
    _args =
      result?.GetType().GetField("Args")!.GetValue(result) as string[] ?? [];
    return result?.GetType().GetField("Code")!.GetValue(result) as string;
  }

  private string? TakeOff(TestPlayer player, BlockPos cell) {
    object packet = NewPacket(
      "AssemblyTakeOff",
      ("X", cell.X),
      ("Y", cell.Y),
      ("Z", cell.Z),
      ("HitX", 0.5),
      ("HitY", 0.5),
      ("HitZ", 0.5)
    );
    object? result = Reflect(
      "HandAssemblyServer",
      "TakeOff",
      _world.World,
      player.Player,
      packet
    );
    return result?.GetType().GetField("Code")!.GetValue(result) as string;
  }

  private BEBehaviorAssembled Record(BlockPos cell) =>
    Assert.IsType<BEBehaviorAssembled>(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)
        ?.GetBehavior<BEBehaviorAssembled>()
    );

  private static int Held(TestPlayer player, string path) =>
    player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.Path == path)
      .Sum(s => s.StackSize);

  private string? FitWheel(TestPlayer player, BlockPos cell, int wheel) {
    string code = "iiex:linegear-" + wheel + "-main";
    player.Hold(Stack(code));
    return Fit(player, cell, code);
  }

  private int Fillers(BlockPos cell) =>
    BEBehaviorPulley
      .RingCells(cell, "ns")
      .Count(p =>
        _world.World.BlockAccessor.GetBlockEntity(p)
          is BlockEntityStructureFiller { Principal: { } principal }
        && principal.Equals(cell)
      );

  // Fails when the fit spends nothing, or not the wheel, the key and the hammer's wear (mutant: LineGearFit.Fit skips held.TakeOut).
  [Fact]
  public void A_fit_spends_the_wheel_a_key_and_a_hammer_wear() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    ItemStack hammer = player.OffHandSlot.Itemstack!;
    int before = hammer.Collectible.GetRemainingDurability(hammer);
    player.Hold(Stack("iiex:linegear-16-main", 2));

    string? refusal = Fit(player, cell, "iiex:linegear-16-main");

    Assert.Null(refusal);
    Assert.Equal("mpenergy-shaft-linegear16-ns", CodeAt(cell));
    Assert.Equal(1, player.ActiveSlot.StackSize);
    Assert.Equal(3, Held(player, "shaftkey"));
    Assert.Equal(1, Record(cell).Joint?.StackSize);
    Assert.Equal(
      before - 1,
      hammer.Collectible.GetRemainingDurability(player.OffHandSlot.Itemstack!)
    );
  }

  // Fails when a creative click spends the wheel or leaves the cell bare (mutant: BlockCastIronShaft.OnBlockInteractStart skips LineGearFit.TryFit).
  [Fact]
  public void A_creative_click_fits_and_spends_nothing() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 0);
    player.GameMode = EnumGameMode.Creative;
    ItemStack held = Stack("iiex:linegear-21-main", 2);
    player.Hold(held);

    player.Interact(cell, held, false);

    Assert.Equal("mpenergy-shaft-linegear21-ns", CodeAt(cell));
    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  // Fails when a survival plain click fits (mutant: BlockCastIronShaft.OnBlockInteractStart fits whatever the mode).
  [Fact]
  public void A_survival_click_asks_for_the_hammer() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    ItemStack held = Stack("iiex:linegear-16-main");
    player.Hold(held);

    player.Interact(cell, held, false);

    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "exlib-handassembly-needstool",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when a second wheel fits over the first (mutant: LineGearFit.Refusal drops the fitted check).
  [Fact]
  public void A_fitted_cell_takes_no_second_wheel() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 16));

    string? refusal = FitWheel(player, cell, 11);

    Assert.Equal("iiex-linegear-fitted", refusal);
    Assert.Equal("mpenergy-shaft-linegear16-ns", CodeAt(cell));
    Assert.Equal(3, Held(player, "shaftkey"));
  }

  // Fails when a sheared shaft takes a wheel (mutant: LineGearFit.Refusal drops the sheared check).
  [Fact]
  public void A_sheared_cell_takes_no_wheel() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    (
      (BlockEntityCastIronShaft)_world.World.BlockAccessor.GetBlockEntity(cell)!
    ).Part();

    string? refusal = FitWheel(player, cell, 16);

    Assert.Equal("iiex-linegear-sheared", refusal);
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    Assert.Equal(4, Held(player, "shaftkey"));
  }

  // Fails when a floating cell takes a wheel (mutant: LineGearFit.Refusal drops the support check).
  [Fact]
  public void A_cell_with_no_support_takes_no_wheel() {
    BlockPos cell = shared.Cell(5).UpCopy(2);
    _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, cell);
    TestPlayer player = Survivor(cell, 4);

    string? refusal = FitWheel(player, cell, 16);

    Assert.Equal("iiex-linegear-unsupported", refusal);
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
  }

  // Fails when a refused line gear answers no block with its refusal (mutant: BlockCastIronShaft.FitResult answers null
  // when the failure code is set).
  [Fact]
  public void A_refused_fit_answers_the_fitted_block_with_the_refusal() {
    BlockPos cell = Cell();
    _world.Place(
      cell.AddCopy(1, 1, 0),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );

    Block? result = ((BlockCastIronShaft)Get(ShaftCode)).FitResult(
      _world.World.BlockAccessor,
      cell,
      Stack("iiex:linegear-21-main"),
      out string? failure
    );

    Assert.Equal("mpenergy-shaft-linegear21-ns", result?.Code.Path);
    Assert.StartsWith("iiex-linegear-ring", failure);
  }

  // Fails when a line gear shaft cell is named as the bare shaft (mutant: GetPlacedBlockName override removed).
  [Fact]
  public void A_fitted_cell_is_named_with_its_wheel() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 16));
    Block fitted = _world.World.BlockAccessor.GetBlock(cell);

    string name = fitted.GetPlacedBlockName(_world.World, cell);

    Assert.Contains("linegear16", name);
  }

  // Fails when a wheel is refused a line that stands on one point (mutant: LineGearFit.Check refuses a line of fewer than two points).
  [Fact]
  public void A_line_standing_on_one_point_takes_a_wheel() {
    BlockPos cell = shared.Cell(5);
    Main(cell.AddCopy(0, 0, 1));
    _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, cell);
    TestPlayer player = Survivor(cell, 4);

    string? refusal = FitWheel(player, cell, 16);

    Assert.Null(refusal);
    Assert.Equal("mpenergy-shaft-linegear16-ns", CodeAt(cell));
    Assert.Equal(3, Held(player, "shaftkey"));
  }

  // Fails when a 21 wheel's ring is laid in another player's claim, by hand or by a creative click, or a wheel without
  // a ring is refused for it.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_l21_is_refused_with_its_ring_in_a_claim(bool creative) {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    BlockPos corner = cell.AddCopy(1, 1, 0);
    ClaimedLand.Take(_world, [corner]);

    if (creative) {
      player.GameMode = EnumGameMode.Creative;
      ItemStack held = Stack("iiex:linegear-21-main");
      player.Hold(held);
      player.Interact(cell, held, false);
    } else
      Assert.Equal("exlib-handassembly-claimed", FitWheel(player, cell, 21));

    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(corner).Id);
    Assert.Equal(1, player.ActiveSlot.StackSize);
    Assert.Equal(4, Held(player, "shaftkey"));
    ClaimedLand.AssertOwnerNamed(_world, player.Player, corner);
    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(
        "exlib-handassembly-claimed",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );

    player.GameMode = EnumGameMode.Survival;
    Assert.Null(FitWheel(player, cell, 16));
  }

  // Fails when a 21 wheel claims its ring over an entity standing in it.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void An_l21_is_refused_while_an_entity_stands_in_its_ring(bool animal) {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    BlockPos corner = cell.AddCopy(1, 1, 0);
    Action leave = StandingEntity.In(_world, corner, animal);

    string? refusal = FitWheel(player, cell, 21);

    Assert.Equal("entityintersecting", refusal);
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(corner).Id);
    Assert.Equal(1, player.ActiveSlot.StackSize);
    Assert.Equal(4, Held(player, "shaftkey"));

    leave();

    Assert.Null(FitWheel(player, cell, 21));
    Assert.Equal("mpenergy-shaft-linegear21-ns", CodeAt(cell));
    Assert.NotEqual(0, _world.World.BlockAccessor.GetBlock(corner).Id);
  }

  // Fails when a 21 wheel fits with a block in its ring (mutant: LineGearFit.Refusal drops the ring check).
  [Fact]
  public void An_l21_needs_its_ring_clear() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    _world.Place(
      cell.AddCopy(1, 1, 0),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );

    string? refusal = FitWheel(player, cell, 21);

    Assert.Equal("iiex-linegear-ring", refusal);
    Assert.Contains("granite", _args[0], StringComparison.OrdinalIgnoreCase);
    Assert.Equal(2, _args.Length);
    Assert.Contains("east", _args[1]);
    Assert.Contains("up", _args[1]);
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    Assert.Equal(4, Held(player, "shaftkey"));
  }

  // Fails when a fitted 21 wheel holds no ring, or its ring cells collide on more than the rim or not at all (mutants: LineGearFit.Ring returns no cells; gives the fillers no collision boxes).
  [Fact]
  public void An_l21_fills_its_ring_and_collides_on_the_rim_only() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);

    Assert.Null(FitWheel(player, cell, 21));

    Assert.Equal(8, Fillers(cell));
    foreach (BlockPos ring in BEBehaviorPulley.RingCells(cell, "ns")) {
      Cuboidf[] boxes = _world
        .World.BlockAccessor.GetBlock(ring)
        .GetCollisionBoxes(_world.World.BlockAccessor, ring);
      Assert.NotEmpty(boxes);
      Assert.Equal(
        ShaftFittings
          .Ring(
            "linegear21",
            "ns",
            new Vec3i(ring.X - cell.X, ring.Y - cell.Y, ring.Z - cell.Z)
          )
          .Select(b => b.ToString()),
        boxes.Select(b => b.ToString())
      );
    }
  }

  // Fails when a fitted wheel's cell keeps the boxes of its definition (mutant: BlockCastIronLineGearShaft.OnLoaded applies no layout).
  [Theory]
  [InlineData(16, 0f, 16f)]
  [InlineData(21, 0f, 16f)]
  [InlineData(11, 1.94f, 14.06f)]
  public void A_wheels_own_cell_is_the_shafts_bar_and_a_slab(
    int wheel,
    float reach,
    float far
  ) {
    Block block = Get($"iiex:mpenergy-shaft-linegear{wheel}-ns");
    Cuboidf[] want =
    [
      new(5f / 16f, 5f / 16f, 0f, 11f / 16f, 11f / 16f, 1f),
      new(
        reach / 16f,
        reach / 16f,
        5.1f / 16f,
        far / 16f,
        far / 16f,
        10.9f / 16f
      ),
    ];

    Assert.Equal(
      want.Select(b => b.ToString()),
      block.SelectionBoxes.Select(b => b.ToString())
    );
    Assert.Equal(
      want.Select(b => b.ToString()),
      block.CollisionBoxes.Select(b => b.ToString())
    );
  }

  // Fails when an L21 refuses its own L11 as a block in its ring, or the L11 stands on the L21's ring fillers (mutants: LineGearFit.Ring does not remove the partners; ShaftSupports.PickAt counts a filler of a line gear's ring as a support).
  [Fact]
  public void An_l21_fits_beside_its_l11() {
    BlockPos cell = Cell();
    BlockPos partner = Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, partner, 11));

    string? refusal = FitWheel(player, cell, 21);

    Assert.Null(refusal);
    Assert.Equal("mpenergy-shaft-linegear21-ns", CodeAt(cell));
    Assert.Equal("mpenergy-shaft-linegear11-ns", CodeAt(partner));
    Assert.Equal(7, Fillers(cell));
    Assert.Equal(0, ShaftSupports.Points(_world.World.BlockAccessor, partner));
  }

  // Fails when an L21 fits beside a bare parallel shaft (mutant: LineGearFit.Refusal drops the first check).
  [Fact]
  public void An_l21_beside_a_bare_shaft_is_refused() {
    BlockPos cell = Cell();
    Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 4);

    string? refusal = FitWheel(player, cell, 21);

    Assert.Equal("iiex-linegear-first", refusal);
    Assert.Contains(
      "shaft",
      Assert.Single(_args),
      StringComparison.OrdinalIgnoreCase
    );
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    Assert.Equal(0, Fillers(cell));
  }

  // The two cells along the axis of a cell, each on a floor of its own, the cell itself left unplaced.
  private void Ends(BlockPos cell) {
    foreach (int dz in new[] { -1, 1 }) {
      BlockPos end = cell.AddCopy(0, 0, dz);
      _world.Place(
        end.DownCopy(),
        _world.World.GetBlock(new AssetLocation("game:rock-granite"))
      );
      _world.World.BlockAccessor.SetBlock(Get(ShaftCode).BlockId, end);
    }
  }

  // A creative aim at the cell with the shaft in hand, as the hand assembly places it.
  private bool Lay(BlockPos cell) {
    TestPlayer maker = _world.Player();
    maker.GameMode = EnumGameMode.Creative;
    maker.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Block shaft = Get(ShaftCode);
    string failure = "";
    return shaft.TryPlaceBlock(
      _world.World,
      maker.Player,
      new ItemStack(shaft),
      new BlockSelection {
        Position = cell.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      ref failure
    );
  }

  // Fails when a side cell of a fitted L21's ring refuses a parallel shaft, or the filler it replaces stays counted (mutant: BlockCastIronLineGearShaft.TakesReplacement answers false).
  [Fact]
  public void A_side_cell_of_an_l21_ring_takes_a_parallel_shaft() {
    BlockPos cell = Cell();
    BlockPos side = cell.EastCopy();
    Ends(side);
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 21));
    Assert.Equal(8, Fillers(cell));

    Assert.True(Lay(side));

    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(side));
    Assert.Equal(7, Fillers(cell));
  }

  // Fails when a corner cell of the ring takes a shaft (mutant: LineGearFit.TakesRingShaft drops the side cell test).
  [Fact]
  public void A_corner_cell_of_an_l21_ring_takes_no_shaft() {
    BlockPos cell = Cell();
    BlockPos corner = cell.AddCopy(1, 1, 0);
    Ends(corner);
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 21));

    Assert.False(Lay(corner));

    Assert.Equal(8, Fillers(cell));
  }

  // Fails when an L11 fitted on the shaft laid in the ring does not mesh with the L21 (mutant: BEBehaviorLineGear.Mesh does nothing).
  [Fact]
  public void An_l11_fitted_on_the_shaft_in_the_ring_meshes_with_the_l21() {
    BlockPos cell = Cell();
    BlockPos side = cell.EastCopy();
    Ends(side);
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, cell, 21));
    Assert.True(Lay(side));
    Assert.Empty(Meshes(side).Meshes);

    string? refusal = FitWheel(player, side, 11);

    Assert.Null(refusal);
    Assert.Equal(cell, Assert.Single(Meshes(side).Meshes).FarCell);
  }

  // Fails when an L16 fits beside an L21 (mutant: LineGearFit.Check drops the L21 test of the tips check).
  [Fact]
  public void An_l16_beside_an_l21_is_refused() {
    BlockPos cell = Cell();
    BlockPos side = cell.EastCopy();
    Ends(side);
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, cell, 21));
    Assert.True(Lay(side));

    string? refusal = FitWheel(player, side, 16);

    Assert.Equal("iiex-linegear-tips", refusal);
    Assert.Contains("21", _args[0]);
    Assert.Equal("iiex:linegear-side-west", Assert.Single(_args[1..]));
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(side));
  }

  // Fails when an L16 fits with a solid block at its tip (mutant: LineGearFit.Refusal drops the tips check).
  [Fact]
  public void An_l16_needs_its_tips_clear() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    _world.Place(
      cell.EastCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );

    string? refusal = FitWheel(player, cell, 16);

    Assert.Equal("iiex-linegear-tips", refusal);
    Assert.Contains("granite", _args[0], StringComparison.OrdinalIgnoreCase);
    Assert.Equal("iiex:linegear-side-east", Assert.Single(_args[1..]));
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
  }

  // Fails when an L16 refuses its partner L16 as a solid tip (mutant: LineGearFit.Refusal reads every non-air side cell as solid).
  [Fact]
  public void An_l16_fits_beside_its_l16() {
    BlockPos cell = Cell();
    BlockPos partner = Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, partner, 16));

    string? refusal = FitWheel(player, cell, 16);

    Assert.Null(refusal);
    Assert.Equal("mpenergy-shaft-linegear16-ns", CodeAt(cell));
  }

  // Fails when a wheel fitted between two others, or beside one that already meshes, holds fewer meshes than neighbours (mutant: BEBehaviorLineGear.Mesh skips a partner that holds a mesh).
  [Fact]
  public void Three_l16_fitted_in_a_row_each_mesh_their_neighbour() {
    BlockPos middle = Cell();
    BlockPos west = Anchored(middle.WestCopy());
    BlockPos east = Anchored(middle.EastCopy());
    TestPlayer player = Survivor(middle, 8);
    Assert.Null(FitWheel(player, west, 16));
    Assert.Null(FitWheel(player, middle, 16));

    string? refusal = FitWheel(player, east, 16);

    Assert.Null(refusal);
    Assert.Equal(2, Meshes(middle).Meshes.Count);
    Assert.Single(Meshes(west).Meshes);
    Assert.Single(Meshes(east).Meshes);
  }

  // Fails when a pulley fits over a wheel (mutant: BEBehaviorPulley.FitRefusal drops the line gear guard).
  [Fact]
  public void A_pulley_fits_no_wheeled_cell() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 16));
    Block fitted = _world.World.BlockAccessor.GetBlock(cell);

    Block? result = ((BlockCastIronShaft)fitted).FitResult(
      _world.World.BlockAccessor,
      cell,
      Stack("iiex:pulley-1-main"),
      out string? failure
    );

    Assert.Null(result);
    Assert.Equal("iiex-pulley-fitted", failure);
  }

  // Fails when the crowbar leaves the ring, loses the wheel or the key, or touches the partner (mutant: BlockCastIronLineGearShaft.TakeOff skips ClearRing).
  [Fact]
  public void The_crowbar_takes_a_wheel_off_and_clears_the_ring() {
    BlockPos cell = Cell();
    BlockPos partner = Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, partner, 11));
    Assert.Null(FitWheel(player, cell, 21));
    Assert.Equal(4, Held(player, "shaftkey"));
    player.Sneaking = true;
    player.Hold(CrowbarTool.In(_world));

    string? refusal = TakeOff(player, cell);

    Assert.Null(refusal);
    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    Assert.Equal(0, Fillers(cell));
    Assert.Equal(1, Held(player, "linegear-21-main"));
    Assert.Equal(5, Held(player, "shaftkey"));
    Assert.Equal("mpenergy-shaft-linegear11-ns", CodeAt(partner));
    Assert.Equal(1, Record(partner).Joint?.StackSize);
  }

  // Fails when a stripped L21 keeps its ring, its mesh or its wheel, or touches the partner (mutant: BlockCastIronLineGearShaft.Strip skips ClearRing; or skips Unmesh).
  [Fact]
  public void A_stripped_l21_returns_to_the_bare_shaft_with_its_ring_and_mesh_cleared() {
    BlockPos cell = Cell();
    BlockPos partner = Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, partner, 11));
    Assert.Null(FitWheel(player, cell, 21));
    Assert.True(Fillers(cell) > 0);
    Block fitted = _world.World.BlockAccessor.GetBlock(cell);

    ((BlockCastIronLineGearShaft)fitted).Strip(_world.World, cell, null);

    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(cell));
    Assert.Equal(0, Fillers(cell));
    Assert.Empty(Meshes(partner).Meshes);
    Assert.Equal("mpenergy-shaft-linegear11-ns", CodeAt(partner));
    Assert.Equal(1, Record(partner).Joint?.StackSize);
    Assert.Null(Record(cell).Joint);
  }

  // Fails when a broken wheeled cell drops no wheel or no shaft, or leaves its ring (mutant: BlockCastIronLineGearShaft.GetDrops answers the bare shaft alone).
  [Fact]
  public void A_broken_wheeled_cell_drops_the_wheel_and_the_shaft() {
    BlockPos cell = Cell();
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 21));
    Block fitted = _world.World.BlockAccessor.GetBlock(cell);

    ItemStack[] drops = fitted.GetDrops(_world.World, cell, player.Player);
    fitted.OnBlockBroken(_world.World, cell, player.Player);

    Assert.Equal(
      ["linegear-21-main", "mpenergy-shaft-main-ns"],
      drops.Select(d => d.Collectible.Code.Path).Order().ToArray()
    );
    Assert.Equal(0, Fillers(cell));
  }

  // Fails when a refused break clears the ring (mutant: BlockCastIronLineGearShaft.OnBlockBroken calls ClearRing ahead of the base call).
  [Fact]
  public void A_refused_break_leaves_an_l21_its_ring_and_its_wheel() {
    BlockPos cell = Anchored(new BlockPos(14, 10, 2));
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 21));
    Block fitted = _world.World.BlockAccessor.GetBlock(cell);
    int ring = Fillers(cell),
      drops = _world.Drops.Count;
    Assert.True(ring > 0);
    BlockBehavior[] own = fitted.BlockBehaviors;
    CollectibleBehavior[] ownCollectible = fitted.CollectibleBehaviors;
    var refusal = new BreakRefusal(fitted);
    fitted.BlockBehaviors = [.. own, refusal];
    fitted.CollectibleBehaviors = [.. ownCollectible, refusal];
    try {
      fitted.OnBlockBroken(_world.World, cell, player.Player);
    } finally {
      fitted.BlockBehaviors = own;
      fitted.CollectibleBehaviors = ownCollectible;
    }

    Assert.Equal(1, refusal.Asked);
    Assert.Equal(ring, Fillers(cell));
    Assert.Equal(drops, _world.Drops.Count);
    Assert.Same(fitted, _world.World.BlockAccessor.GetBlock(cell));
    Assert.Equal(1, Record(cell).Joint?.StackSize);
  }

  // Two L21 two cells apart on parallel shafts, the L11 between them: the corner cells of both rings are the two cells above and below the L11. Laid ten cells above the ground layer, clear of the shared.Cell grid.
  private (BlockPos A, BlockPos Mid, BlockPos B, TestPlayer Player) Pair(
    int slot
  ) {
    BlockPos a = Anchored(new BlockPos(2, 10, 2 + 6 * slot));
    BlockPos mid = Anchored(a.EastCopy());
    BlockPos b = Anchored(a.AddCopy(2, 0, 0));
    TestPlayer player = Survivor(a, 8);
    Assert.Null(FitWheel(player, mid, 11));
    Assert.Null(FitWheel(player, a, 21));
    return (a, mid, b, player);
  }

  private int CornersHeldBy(BlockPos cell, BlockPos holder) =>
    new[] { 1, -1 }.Count(dy =>
      _world.World.BlockAccessor.GetBlockEntity(cell.AddCopy(1, dy, 0))
        is BlockEntityStructureFiller { Principal: { } principal }
      && principal.Equals(holder)
    );

  // Fails when a second L21 two cells from the first is refused for the corner cells their rings share, a corner held by anything but the other wheel's ring is let through, or the shared corners are filled twice over (mutants: LineGearFit.SharesCorner answers false; answers true for a cell holding any block; LineGearFit.Ring keeps the shared corners).
  [Fact]
  public void Two_l21_two_cells_apart_share_the_corner_cells_of_their_rings() {
    var (a, _, b, player) = Pair(0);
    BlockPos foreign = b.AddCopy(1, 1, 0);
    _world.Place(
      foreign,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    Assert.Equal("iiex-linegear-ring", FitWheel(player, b, 21));
    _world.World.BlockAccessor.SetBlock(0, foreign);

    string? refusal = FitWheel(player, b, 21);

    Assert.Null(refusal);
    Assert.Equal("mpenergy-shaft-linegear21-ns", CodeAt(b));
    Assert.Equal(7, Fillers(a));
    Assert.Equal(5, Fillers(b));
    Assert.Equal(2, CornersHeldBy(a, a));
  }

  // Fails when taking off or breaking one of two L21 sharing corner cells clears the other's rim there (mutants: BlockCastIronLineGearShaft.ClearRing skips LineGearFit.KeepSharedCorners; LineGearFit.KeepSharedCorners places none).
  [Fact]
  public void Taking_off_or_breaking_one_l21_keeps_the_corner_cells_of_the_other() {
    var (a, _, b, player) = Pair(1);
    Assert.Null(FitWheel(player, b, 21));
    _world
      .World.BlockAccessor.GetBlock(b)
      .OnBlockBroken(_world.World, b, player.Player);
    Assert.Equal(7, Fillers(a));
    Assert.Equal(0, Fillers(b));
    Anchored(b);
    Assert.Null(FitWheel(player, b, 21));
    player.Sneaking = true;
    player.Hold(CrowbarTool.In(_world));

    Assert.Null(TakeOff(player, a));

    Assert.Equal(0, Fillers(a));
    Assert.Equal(7, Fillers(b));
    Assert.Equal(2, CornersHeldBy(a, b));
    foreach (int dy in new[] { 1, -1 })
      Assert.Equal(
        ShaftFittings
          .Ring("linegear21", "ns", new Vec3i(-1, dy, 0))
          .Select(box => box.ToString()),
        _world
          .World.BlockAccessor.GetBlock(a.AddCopy(1, dy, 0))
          .GetCollisionBoxes(_world.World.BlockAccessor, a.AddCopy(1, dy, 0))
          .Select(box => box.ToString())
      );
  }

  private BEBehaviorMpMesh Meshes(BlockPos cell) =>
    Assert.IsType<BEBehaviorMpMesh>(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)
        ?.GetBehavior<BEBehaviorMpMesh>()
    );

  // Fails when a fit leaves the wheel unmeshed (mutant: LineGearFit.Fit skips BEBehaviorLineGear.Mesh).
  [Fact]
  public void A_wheel_fitted_beside_its_partner_meshes_with_it() {
    BlockPos cell = Cell();
    BlockPos partner = Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, partner, 16));
    Assert.Empty(Meshes(partner).Meshes);

    Assert.Null(FitWheel(player, cell, 16));

    Assert.Single(Meshes(cell).Links);
    Assert.Empty(Meshes(partner).Links);
    Assert.Single(Meshes(partner).Meshes);
  }

  // Fails when the crowbar leaves the mesh standing (mutant: BlockCastIronLineGearShaft.TakeOff skips Unmesh).
  [Fact]
  public void The_crowbar_takes_the_mesh_off_with_the_wheel() {
    BlockPos cell = Cell();
    BlockPos partner = Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, partner, 16));
    Assert.Null(FitWheel(player, cell, 16));
    player.Sneaking = true;
    player.Hold(CrowbarTool.In(_world));

    Assert.Null(TakeOff(player, cell));

    Assert.Empty(Meshes(cell).Meshes);
    Assert.Empty(Meshes(partner).Meshes);
    Assert.Equal("mpenergy-shaft-linegear16-ns", CodeAt(partner));
  }

  // Fails when breaking the wheeled cell leaves the mesh in its partner (mutant: BlockCastIronLineGearShaft.OnBlockBroken skips Unmesh).
  [Fact]
  public void Breaking_a_wheeled_cell_takes_its_mesh_from_the_partner() {
    BlockPos cell = Cell();
    BlockPos partner = Anchored(cell.EastCopy());
    TestPlayer player = Survivor(cell, 6);
    Assert.Null(FitWheel(player, partner, 16));
    Assert.Null(FitWheel(player, cell, 16));

    _world
      .World.BlockAccessor.GetBlock(cell)
      .OnBlockBroken(_world.World, cell, player.Player);

    Assert.Empty(Meshes(partner).Meshes);
  }

  // Fails when a 16 wheel's cell draws a support or an L11's draws none (mutant: ShaftSupports.PickAt answers null for every line gear shaft).
  [Fact]
  public void Only_an_l11_cell_still_stands_on_a_support() {
    BlockPos cell = Cell();
    BlockPos other = Anchored(cell.EastCopy(3));
    TestPlayer player = Survivor(cell, 4);
    Assert.Null(FitWheel(player, cell, 16));
    Assert.Null(FitWheel(player, other, 11));
    _world.Place(
      other.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    _world.Place(
      cell.DownCopy(),
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );

    Assert.Equal(0, ShaftSupports.Points(_world.World.BlockAccessor, cell));
    Assert.True(ShaftSupports.Points(_world.World.BlockAccessor, other) > 0);
  }

  private void Line(BlockPos from, int length) {
    foreach (int dz in new[] { 0, length - 1 })
      _world.Place(
        from.AddCopy(0, -1, dz),
        _world.World.GetBlock(new AssetLocation("game:rock-granite"))
      );
    for (int dz = 0; dz < length; dz++)
      _world.World.BlockAccessor.SetBlock(
        Get(ShaftCode).BlockId,
        from.AddCopy(0, 0, dz)
      );
  }

  private void Tick(BlockPos pos) {
    for (int i = 0; i < 3; i++)
      ((MpShaftNetwork)_world.NetworkAt(pos)!).OnTick(
        _world.Accessor,
        0.2f,
        _world.Networks
      );
  }

  // Two lines along z a cell apart, L16 pairs at z1 and an L11 at z3 of the east line; the L21 at z3 of the west line closes a ring whose tooth counts cannot agree.
  private (TestPlayer Player, BlockPos Closing) UnequalRing() {
    BlockPos origin = shared.Cell(5);
    Line(origin, 5);
    Line(origin.EastCopy(), 5);
    TestPlayer player = Survivor(origin, 8);
    Assert.Null(FitWheel(player, origin.AddCopy(1, 0, 1), 16));
    Assert.Null(FitWheel(player, origin.AddCopy(0, 0, 1), 16));
    Assert.Null(FitWheel(player, origin.AddCopy(1, 0, 3), 11));
    return (player, origin.AddCopy(0, 0, 3));
  }

  // Fails when the ring of unequal tooth counts the fit closes is left turning (mutant: BuildJoints leaves out SetJam; BlockEntityCastIronShaft.StoreJammed keeps nothing).
  [Fact]
  public void A_second_pair_that_closes_a_ring_of_unequal_ratio_fits_and_jams() {
    (TestPlayer player, BlockPos cell) = UnequalRing();

    Assert.Null(FitWheel(player, cell, 21));
    Tick(cell);

    Assert.Equal("mpenergy-shaft-linegear21-ns", CodeAt(cell));
    Assert.True(
      ((BlockEntityCastIronShaft)_world.Accessor.GetBlockEntity(cell)!).Jammed
    );
  }

  // Fails when the jam is not saved with the cell, so a client never shows it (mutant: BlockEntityCastIronShaft.ToTreeAttributes leaves out "jammed").
  [Fact]
  public void A_jammed_cell_names_the_jam_in_the_clients_block_info() {
    (TestPlayer player, BlockPos cell) = UnequalRing();
    Assert.Null(FitWheel(player, cell, 21));
    Tick(cell);

    ClientTwin twin = ClientTwin.Stand(
      _world,
      _world.Accessor.GetBlockEntity(cell)!
    )[0];
    var info = new System.Text.StringBuilder();
    twin.Twin.GetBlockInfo(null!, info);

    Assert.Contains(
      Vintagestory.API.Config.Lang.Get("iiex:shaft-jammed"),
      info.ToString()
    );
  }

  // Fails when a pair that closes no ring jams its run (mutant: MpShaftStore.TryAddEdge checks the ratios of nodes in two groups as of one).
  [Fact]
  public void A_pair_that_closes_no_ring_fits_and_turns_free() {
    BlockPos origin = shared.Cell(5);
    Line(origin, 5);
    Line(origin.EastCopy(), 5);
    TestPlayer player = Survivor(origin, 8);
    Assert.Null(FitWheel(player, origin.AddCopy(1, 0, 1), 16));
    BlockPos cell = origin.AddCopy(0, 0, 1);

    Assert.Null(FitWheel(player, cell, 16));
    Tick(cell);

    Assert.False(
      ((BlockEntityCastIronShaft)_world.Accessor.GetBlockEntity(cell)!).Jammed
    );
  }

  // Fails when a diagonal bare shaft sends the player to fit its L11 first (mutant: LineGearFit.Check leaves a diagonal bare shaft out of the ring check).
  [Fact]
  public void A_bare_shaft_on_a_diagonal_ring_cell_is_a_ring_refusal() {
    BlockPos cell = Cell();
    Anchored(cell.AddCopy(1, 1, 0));
    TestPlayer player = Survivor(cell, 4);

    string? refusal = FitWheel(player, cell, 21);

    Assert.Equal("iiex-linegear-ring", refusal);
  }

  // Fails when a ring or tips or first line has no place for the block's name in a language (mutant: a {0} dropped from one of the nine strings, or a {1} from one of the nine side strings).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_naming_refusals_have_a_place_for_the_block(string language) {
    string json = File.ReadAllText(
      Path.Combine(RepoPaths.Assets("iiex"), "lang", language + ".json")
    );
    var lines =
      Newtonsoft.Json.JsonConvert.DeserializeObject<System.Collections.Generic.Dictionary<
        string,
        string
      >>(json)!;

    foreach (string code in new[] { "ring", "tips", "first" })
      Assert.Contains("{0}", lines["game:placefailure-iiex-linegear-" + code]);
    foreach (
      string code in new[] { "linegear-ring", "linegear-tips", "pulley-ring" }
    )
      Assert.Contains("{1}", lines["game:placefailure-iiex-" + code]);
  }

  #region Strain and parting

  private BEBehaviorLineGear Wheel(BlockPos cell) =>
    _world
      .World.BlockAccessor.GetBlockEntity(cell)
      .GetBehavior<BEBehaviorLineGear>();

  private MpMesh MeshOf(params BlockPos[] cells) =>
    cells
      .SelectMany(c =>
        _world
          .World.BlockAccessor.GetBlockEntity(c)
          .GetBehavior<BEBehaviorMpMesh>()!
          .Meshes
      )
      .First();

  private static ItemStack HeldWheel(TestPlayer player, int wheel) =>
    player
      .Hotbar.Select(s => s.Itemstack)
      .Single(s => s?.Collectible.Code.Path == $"linegear-{wheel}-main")!;

  private void FitStrained(
    TestPlayer player,
    BlockPos cell,
    int wheel,
    float strain
  ) {
    string code = "iiex:linegear-" + wheel + "-main";
    ItemStack held = Stack(code);
    if (strain > 0f)
      held.Attributes.SetFloat("strain", strain);
    player.Hold(held);
    Assert.Null(Fit(player, cell, code));
  }

  // An L11 and an L21 meshed on neighbouring shafts, the L21 fitted second with the given strain.
  private (BlockPos A, BlockPos Mid, TestPlayer Player) Meshed(
    int slot,
    float strain
  ) {
    BlockPos a = Anchored(new BlockPos(2, 14, 2 + 6 * slot));
    BlockPos mid = Anchored(a.EastCopy());
    TestPlayer player = Survivor(a, 8);
    Assert.Null(FitWheel(player, mid, 11));
    FitStrained(player, a, 21, strain);
    return (a, mid, player);
  }

  // A cell of its own above the ground layer, clear of the shared.Cell grid and of Meshed.
  private BlockPos Apart(int slot) =>
    Anchored(new BlockPos(14, 14, 2 + 6 * slot));

  private void TakeOffWheel(TestPlayer player, BlockPos cell) {
    Record(cell).Fixed = true;
    player.Sneaking = true;
    player.Hold(CrowbarTool.In(_world));
    Assert.Null(TakeOff(player, cell));
    player.Sneaking = false;
  }

  // Fails when a fitted wheel forgets its strain, the take-off returns a sound one, or the next wheel on the cell inherits it (mutant: LineGearFit.Fit skips gear.Keep; WheelStack writes no strain; TakeOff skips Keep(0)).
  [Fact]
  public void A_strained_wheel_comes_off_with_its_strain_and_leaves_none() {
    BlockPos cell = Apart(0);
    TestPlayer player = Survivor(cell, 4);
    FitStrained(player, cell, 16, 0.4f);

    TakeOffWheel(player, cell);

    Assert.Equal(0.4f, HeldWheel(player, 16).Attributes.GetFloat("strain"));
    Assert.Equal(0f, Wheel(cell).Strain);
    Assert.Null(FitWheel(player, cell, 11));
    Assert.Equal(0f, Wheel(cell).Strain);
  }

  // Fails when a broken cell's wheel or shaft drops sound, or a parted one gives a shaft (mutant: BlockCastIronLineGearShaft.GetDrops answers the bare shaft's stack as it is).
  [Fact]
  public void A_broken_line_gear_cell_keeps_the_strain_of_both_parts() {
    BlockPos cell = Apart(1);
    TestPlayer player = Survivor(cell, 4);
    FitStrained(player, cell, 16, 0.4f);
    var shaft = (BlockEntityCastIronShaft)
      _world.World.BlockAccessor.GetBlockEntity(cell)!;
    shaft.Strain = 0.2f;
    Block fitted = _world.World.BlockAccessor.GetBlock(cell);

    (string, int, float)[] Drops() =>
      [
        .. fitted
          .GetDrops(_world.World, cell, player.Player)
          .Select(s =>
            (
              s.Collectible.Code.Path,
              s.StackSize,
              s.Attributes.GetFloat("strain")
            )
          )
          .Order(),
      ];

    Assert.Equal(
      [("linegear-16-main", 1, 0.4f), ("mpenergy-shaft-main-ns", 1, 0.2f)],
      Drops()
    );

    shaft.Part();

    Assert.Equal(
      [("linegear-16-main", 1, 0.4f), ("metalbit-castiron", 103, 0f)],
      Drops()
    );
  }

  // Fails when a wheel passes the strain it was brought with to its partner, or keeps less than its mesh has gained since (mutant: BEBehaviorLineGear.Strain answers the higher of the mesh's strain and the wheel's own; Mesh leaves StartStrain at 0).
  [Fact]
  public void A_partner_takes_only_the_strain_the_mesh_gains() {
    var (a, mid, _) = Meshed(0, 0.4f);

    Assert.Equal(0.4f, MeshOf(a, mid).Strain);
    Assert.Equal(0.4f, Wheel(a).Strain);
    Assert.Equal(0f, Wheel(mid).Strain);

    MeshOf(a, mid).Strain = 0.6f;

    Assert.Equal(0.6f, Wheel(a).Strain, 5);
    Assert.Equal(0.2f, Wheel(mid).Strain, 5);
  }

  // Fails when taking one wheel off washes off the strain its partner gained (mutant: BEBehaviorLineGear.Unmesh only disconnects).
  [Fact]
  public void The_standing_wheel_keeps_what_the_mesh_gained() {
    var (a, mid, player) = Meshed(1, 0.4f);
    MeshOf(a, mid).Strain = 0.6f;

    TakeOffWheel(player, a);

    Assert.Equal(0.6f, HeldWheel(player, 21).Attributes.GetFloat("strain"), 5);
    Assert.Equal(0.2f, Wheel(mid).Strain, 5);
  }

  // Fails when a stripped wheel leaves its strain on the cell or on its partner (mutant: BEBehaviorLineGear.Spend releases the failed partner too, or keeps the strain).
  [Fact]
  public void A_stripped_wheel_passes_no_strain_on() {
    var (a, mid, _) = Meshed(2, 0.4f);
    MeshOf(a, mid).Strain = 1f;
    var stripped = (BlockCastIronLineGearShaft)
      _world.World.BlockAccessor.GetBlock(a);

    stripped.Strip(_world.World, a, mid);

    Assert.Equal(0f, Wheel(a).Strain);
    Assert.Equal(0f, Wheel(mid).Strain);
  }

  // Three wheels in a row. With L16 they are fitted west first, so the middle holds the mesh with the west wheel and the
  // east one the mesh with the middle; with an L11 it is fitted before the L21s, which then hold both meshes.
  private (BlockPos West, BlockPos Mid, BlockPos East, TestPlayer Player) Row(
    int slot,
    int ends = 16,
    int middle = 16
  ) {
    BlockPos west = Anchored(new BlockPos(8, 14, 2 + 6 * slot));
    BlockPos mid = Anchored(west.EastCopy());
    BlockPos east = Anchored(mid.EastCopy());
    TestPlayer player = Survivor(mid, 8);
    if (middle == 11)
      Assert.Null(FitWheel(player, mid, middle));
    Assert.Null(FitWheel(player, west, ends));
    if (middle != 11)
      Assert.Null(FitWheel(player, mid, middle));
    Assert.Null(FitWheel(player, east, ends));
    return (west, mid, east, player);
  }

  private MpMesh Held(BlockPos cell) =>
    Meshes(cell).Meshes.Single(m => m.Engaged);

  private void Strains(params (BlockPos Cell, float Strain)[] wheels) {
    foreach ((BlockPos cell, float strain) in wheels)
      Assert.Equal(strain, Wheel(cell).Strain, 5);
  }

  private void SaveAndLoad(params BlockPos[] cells) {
    foreach (BlockPos cell in cells)
      _world.Reload(cell);
  }

  // Fails when a wheel adds up its meshes, a take-off washes or doubles the strain of a wheel left standing, or a load forgets where a mesh started (mutant: BEBehaviorLineGear.Strain sums the gains; Release raises no StartStrain; MpMesh.StartStrain is the holder's at both ends; BEBehaviorMpMesh.ToTreeAttributes skips the start).
  [Fact]
  public void A_wheel_taken_off_a_row_leaves_each_other_its_gain() {
    var (west, mid, east, player) = Row(0);
    Held(mid).Strain = 0.2f;
    Held(east).Strain = 0.3f;
    Strains((west, 0.2f), (mid, 0.3f), (east, 0.3f));
    SaveAndLoad(west, mid, east);

    TakeOffWheel(player, east);
    SaveAndLoad(west, mid);

    Assert.Equal(0.3f, HeldWheel(player, 16).Attributes.GetFloat("strain"), 5);
    Strains((west, 0.2f), (mid, 0.3f));
    Held(mid).Strain = 0.5f;
    Strains((west, 0.5f), (mid, 0.5f));
  }

  // Fails when a strip washes the gain of a mesh that held, or hands on the gain of the one that broke, from the holder's end or the far one (mutant: BEBehaviorLineGear.Spend releases no partner; Spend releases every partner; OnStripped passes the lost cell as the failed one).
  [Theory]
  [InlineData(1, 16, 16)]
  [InlineData(2, 21, 11)]
  public void A_stripped_middle_wheel_leaves_the_gain_of_the_mesh_that_held(
    int slot,
    int ends,
    int middle
  ) {
    var (west, mid, east, _) = Row(slot, ends, middle);
    bool eleven = middle == 11;
    // A mesh that never carried takes its holder's wheel of a like pair, and the L11 of an L21 pair.
    BlockPos broken = eleven ? east : mid;
    BlockPos holds = eleven ? west : east;
    BlockPos failed = eleven ? east : west;
    Held(broken).Strain = 1f;
    Held(holds).Strain = 0.2f;
    SaveAndLoad(west, mid, east);

    Held(broken).Break();
    SaveAndLoad(west, mid, east);

    Assert.Equal("mpenergy-shaft-main-ns", CodeAt(mid));
    Strains((holds, 0.2f), (failed, 0f));
  }

  // Fails when the wheel's strain is left out of the saved tree (mutant: BEBehaviorLineGear.ToTreeAttributes skips the strain).
  [Fact]
  public void A_wheels_strain_survives_a_save_and_load() {
    BlockPos cell = Apart(2);
    TestPlayer player = Survivor(cell, 4);
    FitStrained(player, cell, 16, 0.4f);

    _world.Reload(cell);

    Assert.Equal(0.4f, Wheel(cell).Strain);
  }

  #endregion
}
