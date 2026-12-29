using System;
using System.Linq;
using System.Text;
using ExpandedLib.Storage;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Structures.CastIron.Railings;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The held items with an act of their own, sneak clicked with the behaviours the game gives them: the act
/// comes before the ground pile.</summary>
[Collection(IiexWorldCollection.Name)]
public class SneakActTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _floor = shared.Cell();

  private BlockPos Above => _floor.UpCopy();

  private IBlockAccessor Blocks => _world.World.BlockAccessor;

  private ItemStack Of(string code, int size = 1) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return new ItemStack(item, size);
  }

  private TestPlayer OnFloor(string code = "game:rock-granite") {
    Block storage = _world.World.GetBlock(new AssetLocation("groundstorage"));
    ReflectionHelpers.SetField(storage, "api", _world.Api);
    storage.OnLoaded(_world.Api);
    Block floor = _world.World.GetBlock(new AssetLocation(code));
    floor.SideSolid = new SmallBoolArray(0x3F);
    _world.Accessor.MapSizeY.Returns(256);
    if (
      _world.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>() == null
    )
      _world.StartModSystem<ModSystemBlockReinforcement>();
    _world.Place(_floor, floor);
    TestPlayer player = _world.Player("sneakact", "Player");
    player.Entity.Pos.SetPos(_floor.X + 0.5, _floor.Y + 1, _floor.Z + 2.5);
    player.Hotbar[0].Itemstack = null;
    player.OffHandSlot.Itemstack = null;
    return player;
  }

  private EnumHandHandling SneakClick(
    TestPlayer player,
    ItemStack held,
    bool ctrl = false
  ) {
    player.Hold(held);
    return player.UseHeld(
      _floor,
      null,
      new Vec3d(0.5, 1, 0.5),
      BlockFacing.UP,
      true,
      ctrl,
      0f
    );
  }

  private ItemStack Box(int coke) {
    ItemStack box = Of("iiex:chargingbox");
    if (coke > 0)
      ItemChargingBox.Fill(
        _world.World,
        box,
        new DummySlot(Of("game:coke", coke)),
        out _
      );
    return box;
  }

  private string Info(TestPlayer player) {
    var text = new StringBuilder();
    Blocks.GetBlockEntity(Above).GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  private BlockEntityChargingBoxPlaced Standing(string state) {
    Assert.StartsWith(
      $"chargingbox-placed-{state}-",
      Blocks.GetBlock(Above).Code.Path
    );
    return Assert.IsType<BlockEntityChargingBoxPlaced>(
      Blocks.GetBlockEntity(Above)
    );
  }

  // Fails when the ground pile takes the box (mutant: base.OnHeldInteractStart back ahead of the box's placing).
  [Fact]
  public void A_loaded_box_stands_with_its_load_and_says_what_it_holds() {
    TestPlayer player = OnFloor();
    ItemStack box = Box(5);

    SneakClick(player, box);

    BlockEntityChargingBoxPlaced be = Standing("loaded");
    ItemStack load = ItemChargingBox.LoadOf(_world.World, be.Box!)!;
    Assert.Equal(5, load.StackSize);
    Assert.Contains(
      ItemChargingBox.HoldsLine(_world.World, be.Box!, load),
      Info(player)
    );
    Assert.True(player.ActiveSlot.Empty);
  }

  // Fails when the ground pile takes the box (mutant: base.OnHeldInteractStart back ahead of the box's placing).
  [Fact]
  public void An_empty_box_stands_empty_and_takes_stock_from_the_hand() {
    TestPlayer player = OnFloor();

    SneakClick(player, Box(0));

    BlockEntityChargingBoxPlaced be = Standing("empty");
    Assert.Contains("iiex:chargingbox-placed-empty", Info(player));
    player.Hold(Of("game:coke", 30));
    Assert.True(be.Interact(player.Player));
    Assert.Equal(12, ItemChargingBox.LoadOf(_world.World, be.Box!)!.StackSize);
    Assert.StartsWith(
      "chargingbox-placed-loaded-",
      Blocks.GetBlock(Above).Code.Path
    );
  }

  // Fails when a box already in a ground pile cannot be taken with its load (mutant: IiexStorageRule passes over the
  // chargingbox, so it has no GroundStorable).
  [Fact]
  public void A_box_taken_from_a_ground_pile_keeps_its_load_and_stands() {
    TestPlayer player = OnFloor();
    player.Hold(Box(5));
    var handHandling = EnumHandHandling.NotHandled;
    var handling = EnumHandling.PassThrough;
    player.Entity.Controls.ShiftKey = true;
    player
      .ActiveSlot.Itemstack.Collectible.GetBehavior<CollectibleBehaviorGroundStorable>()!
      .OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        new BlockSelection {
          Position = _floor.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        null,
        true,
        ref handHandling,
        ref handling
      );
    player.Entity.Controls.ShiftKey = false;
    Assert.True(player.ActiveSlot.Empty);
    Assert.IsType<BlockEntityGroundStorage>(Blocks.GetBlockEntity(Above));

    Blocks
      .GetBlock(Above)
      .OnBlockInteractStart(
        _world.World,
        player.Player,
        new BlockSelection {
          Position = Above.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.1, 0.5),
        }
      );

    ItemStack taken = player.Hotbar.First(s => !s.Empty).Itemstack;
    Assert.Equal(5, ItemChargingBox.LoadOf(_world.World, taken)!.StackSize);
    Blocks.SetBlock(0, Above);
    SneakClick(player, taken);
    Assert.Equal(
      5,
      ItemChargingBox.LoadOf(_world.World, Standing("loaded").Box!)!.StackSize
    );
  }

  // Each cell is refused alone. Fails when the box asks no claim of that cell (mutant: that TryAccess dropped).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void A_claim_keeps_the_box_in_the_hand(int up) {
    TestPlayer player = OnFloor();
    BlockPos claimed = _floor.UpCopy(up);
    void Claim(bool open) =>
      _world
        .World.Claims.TryAccess(
          Arg.Any<IPlayer>(),
          Arg.Is<BlockPos>(p => claimed.Equals(p)),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(open);
    Claim(false);
    try {
      EnumHandHandling handling = SneakClick(player, Box(5));

      Assert.Equal(EnumHandHandling.PreventDefault, handling);
      Assert.Equal(0, Blocks.GetBlock(Above).Id);
      Assert.False(player.ActiveSlot.Empty);
    } finally {
      Claim(true);
    }
  }

  // The types that add an act of their own to an item that lays on the ground; each has a test that reaches it here.
  private static readonly string[] Tried =
  [
    nameof(CollectibleBehaviorCasingIron),
    nameof(ItemBand),
    nameof(ItemBelt),
    nameof(ItemCastIronRakingRailing),
    nameof(ItemChargingBox),
    nameof(ItemHoop),
    nameof(ItemRailingPart),
    nameof(ItemScrewPlate),
    nameof(ItemTrowel),
  ];

  private static bool ActsItself(Type type) =>
    type.Assembly == typeof(ItemChargingBox).Assembly
    && !typeof(ExFitsOneBlock).IsAssignableFrom(type)
    && type.GetMethods()
      .Any(m =>
        m.Name == nameof(CollectibleObject.OnHeldInteractStart)
        && m.DeclaringType == type
      );

  // Fails when an item gains an act of its own with no test here (mutant: a row of Tried dropped).
  [Fact]
  public void Every_item_with_an_act_of_its_own_is_tried_here() {
    CasingIrons.Attach(_world.Api);
    var acting = _world
      .World.Items.Where(i =>
        i?.Code?.Domain == "iiex"
        && i.HasBehavior<CollectibleBehaviorGroundStorable>()
      )
      .SelectMany(i =>
        i.CollectibleBehaviors.Select(b => b.GetType()).Append(i.GetType())
      )
      .Where(ActsItself)
      .Select(t => t.Name)
      .Distinct()
      .Order(StringComparer.Ordinal);

    Assert.Equal(Tried, acting);
  }

  // Fails when the class hands the click to its behaviours before acting (mutant: base.OnHeldInteractStart first in
  // the class): the piece lies on the floor.
  [Theory]
  [InlineData("iiex:castiron-railing-straight")]
  [InlineData("iiex:castrailing-raking")]
  public void A_railing_part_is_not_laid_down_by_a_sneak_click(string code) {
    TestPlayer player = OnFloor();
    Item item = _world.World.Items.First(i =>
      i?.Code?.Domain == "iiex" && i.Code.ToString().StartsWith(code)
    );

    SneakClick(player, Of(item.Code.ToString(), 2));

    Assert.IsNotType<BlockEntityGroundStorage>(Blocks.GetBlockEntity(Above));
  }

  // Ctrl is held and a wall stands behind the cell: the plate's ground storage asks for both. Fails when the screw plate hands the click to its behaviours
  // first (mutant: base.OnHeldInteractStart first).
  [Fact]
  public void A_screw_plate_over_a_blank_starts_to_thread() {
    TestPlayer player = OnFloor();
    _world.Place(Above.NorthCopy(), Blocks.GetBlock(_floor));
    player.OffHandSlot.Itemstack = Of("iiex:boltblank", 2);
    Item plate = _world.World.Items.First(i =>
      i?.Code?.Domain == "iiex" && i is ItemScrewPlate
    );

    EnumHandHandling handling = SneakClick(
      player,
      Of(plate.Code.ToString()),
      ctrl: true
    );

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.IsNotType<BlockEntityGroundStorage>(Blocks.GetBlockEntity(Above));
    Assert.False(player.ActiveSlot.Empty);
  }

  // Ctrl is held and a wall stands behind the cell, as the trowel's ground storage asks. Fails when the trowel hands the
  // click to its behaviours before acting (mutant: base.OnHeldInteractStart first in ItemTrowel): it stands on the brick.
  [Fact]
  public void A_trowel_on_a_lining_course_is_not_laid_down() {
    TestPlayer player = OnFloor("game:claybricks-good-fire");
    BlockPos cell = LiningFurnace.Blast.CellsOf(3).First().Pos;
    _world.Place(
      _floor.AddCopy(-cell.X, -cell.Y, -cell.Z),
      _world.World.GetBlock(
        new AssetLocation("iiex:furnace-coldblasthearth-n")
      )!
    );
    foreach (BlockFacing side in BlockFacing.HORIZONTALS)
      _world.Place(Above.AddCopy(side), Blocks.GetBlock(_floor));

    EnumHandHandling handling = SneakClick(
      player,
      Of("iiex:trowel-iron"),
      ctrl: true
    );

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.IsNotType<BlockEntityGroundStorage>(Blocks.GetBlockEntity(Above));
    Assert.False(player.ActiveSlot.Empty);
  }

  // Fails when the iron hands the click to its behaviours before acting (mutant: base.OnHeldInteractStart first in
  // ItemBand or ItemHoop): it lies on the brick instead of refusing.
  [Theory]
  [InlineData("iiex:band")]
  [InlineData("iiex:hoop")]
  public void A_band_or_hoop_on_a_brick_is_not_laid_down(string code) {
    TestPlayer player = OnFloor("game:refractorybricks-good-tier2");
    player.OffHandSlot.Itemstack = Of("game:hammer-copper");

    EnumHandHandling handling = SneakClick(player, Of(code, 16));

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.IsNotType<BlockEntityGroundStorage>(Blocks.GetBlockEntity(Above));
  }

  // Stands where ground storage does in the chain and takes every click that reaches it.
  private sealed class Takes(CollectibleObject collObj)
    : CollectibleBehavior(collObj) {
    public override void OnHeldInteractStart(
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel,
      bool firstEvent,
      ref EnumHandHandling handHandling,
      ref EnumHandling handling
    ) {
      handHandling = EnumHandHandling.PreventDefault;
      handling = EnumHandling.PreventSubsequent;
      slot.TakeOutWhole();
    }
  }

  // Fails when the belt hands the click to its behaviours first (mutant: base.OnHeldInteractStart first): the belt
  // is gone from the hand and holds no end.
  [Fact]
  public void A_belt_takes_a_pulley_end_on_a_sneak_click() {
    var rig = new ItemBeltTests.Rig();
    var at = new BlockPos(10, 10, 10);
    rig.Place(at, 1);
    rig.Item.CollectibleBehaviors = [new Takes(rig.Item)];

    rig.Click(at, rig.Stack(), sneak: true);

    Assert.NotNull(ItemBelt.ReadFirst(rig.Player.ActiveSlot.Itemstack!));
  }

  // Fails when a casing iron is attached behind its ground storage (mutant: the behaviour appended in
  // CasingIrons.Attach): the plate lies on the casing and no course is fitted.
  [Fact]
  public void A_casing_plate_is_fitted_from_the_top_of_a_cased_cell() {
    CasingRig rig = CasingRig.Stand();
    TestWorld world = rig.World;
    Item real = Of("iiex:castplate-casing").Item;
    rig.Plates.CollectibleBehaviors =
    [
      real.GetBehavior<CollectibleBehaviorGroundStorable>()!,
    ];
    CasingIrons.Attach(world.Api);
    var storage = TestBlocks.Configure(
      new BlockGroundStorage(),
      "game:groundstorage",
      9100
    );
    world.Register(storage);
    ReflectionHelpers.SetField(storage, "api", world.Api);
    storage.OnLoaded(world.Api);
    world.Accessor.MapSizeY.Returns(256);
    world.StartModSystem<ModSystemBlockReinforcement>();
    IBlockAccessor blocks = world.World.BlockAccessor;
    BlockPos cell = PuddlingCasingLayout
      .Rows.Where(r => r.Part != PuddlingCasingLayout.FirePart)
      .Select(r => rig.Furnace.CellPos(r))
      .First(c =>
        blocks.GetBlockEntity(c) is BlockEntityStructureFiller
        && blocks.GetBlock(c.UpCopy()).Id == 0
      );
    ((BlockEntityStructureFiller)blocks.GetBlockEntity(cell)).AttachFaces = "u";
    var plates = new ItemStack(rig.Plates, 8);

    rig.Player.Hold(plates);
    rig.Player.UseHeld(cell, null, null, BlockFacing.UP, true, false, 0f);

    Assert.True(plates.StackSize < 8);
    Assert.Equal(0, blocks.GetBlock(cell.UpCopy()).Id);
  }
}
