using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The trowel's click on a lining course: what it lines, what it takes, what it refuses, its
/// preview and its held help.</summary>
[Collection(ItemViewsCollection.Name)]
public class LiningActTests : IClassFixture<LiningActTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() => Current = Load();

    private static TestWorld Load() {
      TestWorld world = ItemViewsCollection.LoadIiex();
      foreach (
        Block block in world.World.Blocks.Where(b =>
          b?.Code?.Path is { } path
          && (path.StartsWith("bandedbrick") || path.StartsWith("hoopedbrick"))
        )
      )
        block.OnLoadedNative(world.Api);
      return world;
    }

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private static TestWorld World => Loaded.Current;

  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Tier2 = "game:refractorybrick-fired-tier2";
  private const string Tier3 = "game:refractorybrick-fired-tier3";
  private const string Mortar = "game:mortar";
  private const string Fire = "game:claybricks-good-fire";
  private const string Full = "game:refractorybricks-good-tier2";
  private const string Lined = "iiex:bandedbrick-lined-fire-";

  private static int _site;

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code))
    ?? throw new InvalidOperationException(code);

  private static void Set(string code, BlockPos at) =>
    World.Accessor.SetBlock(Get(code).BlockId, at);

  private static void Empty(BlockPos at) => World.Accessor.SetBlock(0, at);

  private static string CodeAt(BlockPos at) =>
    World.Accessor.GetBlock(at).Code.ToString();

  private static BlockPos Site(string hearth) {
    BlockPos at = new(
      2000 + System.Threading.Interlocked.Increment(ref _site) * 16,
      100,
      2000
    );
    World.Accessor.SetBlock(
      Get(hearth).BlockId,
      at,
      new ItemStack(Get(hearth))
    );
    return at;
  }

  private static BlockPos Blast() => Site("iiex:furnace-coldblasthearth-n");

  private static BlockPos Cupola(string side = "n") =>
    Site($"iiex:furnace-cupolahearth-{side}");

  private static List<BlockPos> Ring(
    LiningFurnace furnace,
    BlockPos hearth,
    int y
  ) =>
    [
      .. furnace
        .CellsOf(y)
        .Select(c => hearth.AddCopy(c.Pos.X, c.Pos.Y, c.Pos.Z)),
    ];

  private static List<BlockPos> Lay(
    LiningFurnace furnace,
    BlockPos hearth,
    int y,
    string code = Fire
  ) {
    List<BlockPos> cells = Ring(furnace, hearth, y);
    foreach (BlockPos at in cells)
      Set(code, at);
    return cells;
  }

  private static ItemStack Stack(string code, int count) {
    Item item =
      World.World.GetItem(new AssetLocation(code))
      ?? throw new InvalidOperationException(code);
    return new ItemStack(item, count);
  }

  private static TestPlayer WithTrowel() {
    var player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    ItemStack trowel = Stack("iiex:trowel-iron", 1);
    Assert.IsType<ItemTrowel>(trowel.Collectible);
    player.ActiveSlot.Itemstack = trowel;
    return player;
  }

  private static TestPlayer Supplied(int bricks = 64, int mortar = 16) {
    TestPlayer player = WithTrowel();
    player.Hotbar[1].Itemstack = Stack(Tier1, bricks);
    player.Hotbar[2].Itemstack = Stack(Mortar, mortar);
    return player;
  }

  private static InventoryGeneric Backpack(TestPlayer player) {
    var pack = new InventoryGeneric(4, "backpack", "test", World.Api);
    player.Player.InventoryManager.OpenInventory(pack);
    return pack;
  }

  private static int Wear(TestPlayer player) {
    ItemStack trowel = player.ActiveSlot.Itemstack!;
    return trowel.Collectible.GetMaxDurability(trowel)
      - trowel.Collectible.GetRemainingDurability(trowel);
  }

  private static BlockSelection Aimed(BlockPos at, BlockFacing? face = null) =>
    new() {
      Position = at.Copy(),
      Face = face ?? BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

  private static EnumHandHandling Press(
    TestPlayer player,
    BlockPos at,
    bool firstEvent = true,
    BlockFacing? face = null
  ) {
    var handling = EnumHandHandling.NotHandled;
    player.ActiveSlot.Itemstack!.Collectible.OnHeldInteractStart(
      player.ActiveSlot,
      player.Entity,
      Aimed(at, face),
      null,
      firstEvent,
      ref handling
    );
    return handling;
  }

  private static (int Bricks, int Mortar) Held(TestPlayer player) =>
    (player.Hotbar[1].StackSize, player.Hotbar[2].StackSize);

  // Fails when a cell of the course is left bare, the price is not the course's, the trowel does not wear or the
  // sound is not played once (mutant: the DamageItem call removed).
  [Fact]
  public void One_click_lines_a_course_for_its_price() {
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    TestPlayer player = Supplied();
    World.World.ClearReceivedCalls();

    Assert.Equal(EnumHandHandling.PreventDefault, Press(player, cells[0]));

    Assert.Equal(12, cells.Count);
    Assert.All(cells, at => Assert.Contains("bandedbrick-lined", CodeAt(at)));
    Assert.Equal((64 - 18, 16 - 2), Held(player));
    Assert.Equal(1, Wear(player));
    Assert.Single(
      World.World.ReceivedCalls(),
      c => c.GetMethodInfo().Name.StartsWith("PlaySound")
    );
  }

  // Fails when a press that is not the first lines a course (mutant: the firstEvent return removed).
  [Fact]
  public void The_button_kept_down_lines_one_course_only() {
    BlockPos hearth = Blast();
    BlockPos first = Lay(LiningFurnace.Blast, hearth, 3)[0];
    List<BlockPos> next = Lay(LiningFurnace.Blast, hearth, 4);
    TestPlayer player = Supplied();

    Press(player, first);
    Assert.Equal(
      EnumHandHandling.PreventDefault,
      Press(player, next[0], firstEvent: false)
    );

    Assert.All(next, at => Assert.Equal(Fire, CodeAt(at)));
    Assert.Equal((46, 14), Held(player));
  }

  // Fails when a click asks the clicked face, takes a charge for a part of the course, or bills the whole course
  // (mutant: Plan keeps lined cells among the changes).
  [Fact]
  public void A_relaid_brick_clicked_on_its_back_is_billed_alone() {
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3, Lined + "n");
    BlockPos relaid = hearth.AddCopy(0, 3, -2);
    Set(Fire, relaid);
    Set("game:coalpile", relaid.AddCopy(BlockFacing.SOUTH));
    TestPlayer player = Supplied();

    Press(player, relaid, face: BlockFacing.NORTH);

    Assert.Equal(Lined + "n", CodeAt(relaid));
    Assert.Equal("game:coalpile", CodeAt(relaid.AddCopy(BlockFacing.SOUTH)));
    Assert.Equal((62, 15), Held(player));
    Assert.Equal(12, cells.Count);
  }

  // Fails when a full refractory block is paid for or changed (mutant: the IsLining skip removed from Plan).
  [Fact]
  public void Only_the_bare_cells_are_paid() {
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    foreach (BlockPos at in cells.Take(6))
      Set(Full, at);
    TestPlayer player = Supplied();

    Press(player, cells[11]);

    Assert.All(cells.Take(6), at => Assert.Equal(Full, CodeAt(at)));
    Assert.Equal((64 - 9, 15), Held(player));

    BlockPos cupola = Cupola();
    List<BlockPos> four = Lay(LiningFurnace.Cupola, cupola, 3);
    Set(Full, four[0]);
    TestPlayer second = Supplied();

    Press(second, four[1]);

    Assert.Equal((64 - 5, 15), Held(second));
  }

  // Fails when the cupola is billed as the blast, or a corner is lined (mutant: Cupola's bill taken from Blast's
  // cell count).
  [Fact]
  public void A_cupola_course_lines_its_four_middle_bricks() {
    BlockPos hearth = Cupola();
    BlockPos[] corners =
    [
      .. new[] { 3, 4 }.SelectMany(y =>
        new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }.Select(c =>
          hearth.AddCopy(c.Item1, y, c.Item2)
        )
      ),
    ];
    foreach (BlockPos at in corners)
      Set(Fire, at);
    List<BlockPos> lower = Lay(LiningFurnace.Cupola, hearth, 3);
    List<BlockPos> upper = Lay(LiningFurnace.Cupola, hearth, 4);
    TestPlayer player = Supplied();

    Press(player, lower[0]);

    Assert.Equal(4, lower.Count);
    Assert.Equal((58, 15), Held(player));
    Assert.All(upper, at => Assert.Equal(Fire, CodeAt(at)));

    Press(player, upper[0]);

    Assert.Equal((52, 14), Held(player));
    Assert.All(
      lower.Concat(upper),
      at => Assert.Contains("bandedbrick-lined-fire", CodeAt(at))
    );
    Assert.All(corners, at => Assert.Equal(Fire, CodeAt(at)));
  }

  // Mutants: Cupola's takesHooped false, so its hooped face is a gap; cell.Side replaced by the brick's own letter, so
  // a lined block does not name the side away from the charge.
  [Theory]
  [InlineData("n")]
  [InlineData("w")]
  [InlineData("s")]
  [InlineData("e")]
  public void A_lined_brick_carries_the_letter_of_the_side_away_from_the_charge(
    string turn
  ) {
    foreach (
      (string laid, string made) in new[]
      {
        (Fire, "iiex:bandedbrick-lined-fire-"),
        ("iiex:bandedbrick-face-red-s", "iiex:bandedbrick-linedface-red-"),
        ("iiex:hoopedbrick-face-red-s", "iiex:hoopedbrick-linedface-red-"),
      }
    ) {
      BlockPos hearth = Cupola(turn);
      List<BlockPos> cells = Lay(LiningFurnace.Cupola, hearth, 3, laid);

      Press(Supplied(), cells[0]);

      foreach (
        (int x, int z, string away) in new[]
        {
          (0, -1, "n"),
          (0, 1, "s"),
          (1, 0, "e"),
          (-1, 0, "w"),
        }
      )
        Assert.Equal(made + away, CodeAt(hearth.AddCopy(x, 3, z)));
    }
  }

  // Fails when a banded brick on an inner course becomes linedface or one on an outward cell does not (mutant:
  // cell.Outward dropped from LinedOf), or when eight cells of twelve faces are billed by the cell.
  [Fact]
  public void A_banded_brick_keeps_its_band_only_on_an_outward_cell() {
    BlockPos hearth = Blast();
    List<BlockPos> inner = Lay(
      LiningFurnace.Blast,
      hearth,
      3,
      "iiex:bandedbrick-face-red-n"
    );
    List<BlockPos> waist = Lay(LiningFurnace.Blast, hearth, 6);
    BlockPos outward = hearth.AddCopy(0, 6, -2);
    Set("iiex:bandedbrick-face-red-n", outward);
    TestPlayer player = Supplied();

    Press(player, inner[0]);
    Assert.DoesNotContain(inner, at => CodeAt(at).Contains("linedface"));
    Press(player, outward);

    Assert.Equal(8, waist.Count);
    Assert.Equal((64 - 18 - 18, 16 - 4), Held(player));
    Assert.Equal("iiex:bandedbrick-linedface-red-n", CodeAt(outward));
    Assert.All(
      waist.Where(at => !at.Equals(outward)),
      at => Assert.DoesNotContain("linedface", CodeAt(at))
    );
  }

  // Fails when the tiers are paid in slot order, or the highest first (mutant: BrickCodes reversed).
  [Fact]
  public void The_lowest_tier_is_paid_first() {
    BlockPos hearth = Blast();
    BlockPos at = Lay(LiningFurnace.Blast, hearth, 3)[0];
    TestPlayer player = Supplied();
    player.Hotbar[1].Itemstack = Stack(Tier3, 10);
    player.Hotbar[3].Itemstack = Stack(Tier1, 20);

    Press(player, at);

    Assert.Equal(10, player.Hotbar[1].StackSize);
    Assert.Equal(2, player.Hotbar[3].StackSize);

    BlockPos upper = Lay(LiningFurnace.Blast, hearth, 4)[0];
    player.Hotbar[3].Itemstack = Stack(Tier2, 5);
    player.Hotbar[4].Itemstack = Stack(Tier1, 10);

    Press(player, upper);

    Assert.True(player.Hotbar[4].Empty);
    Assert.True(player.Hotbar[3].Empty);
    Assert.Equal(7, player.Hotbar[1].StackSize);
  }

  // Fails when the backpack is not searched, or the off hand is (mutant: the off hand filter removed from Pack).
  [Fact]
  public void Brick_is_taken_from_the_backpack_and_never_from_the_off_hand() {
    BlockPos hearth = Blast();
    BlockPos at = Lay(LiningFurnace.Blast, hearth, 3)[0];
    TestPlayer player = WithTrowel();
    InventoryGeneric pack = Backpack(player);
    player.OffHandSlot.Itemstack = Stack(Tier1, 40);

    Press(player, at);

    Assert.Equal(Fire, CodeAt(at));
    Assert.Equal(40, player.OffHandSlot.StackSize);

    pack[0].Itemstack = Stack(Tier1, 20);
    pack[1].Itemstack = Stack(Mortar, 3);

    Press(player, at);

    Assert.Contains("bandedbrick-lined", CodeAt(at));
    Assert.Equal(40, player.OffHandSlot.StackSize);
    Assert.Equal((2, 1), (pack[0].StackSize, pack[1].StackSize));
  }

  // Fails when creative play is charged or wears the trowel (mutant: the IsFree test removed from TryLine), or
  // asks for brick (mutant: IsFree removed from Affords).
  [Fact]
  public void Creative_pays_nothing() {
    BlockPos hearth = Blast();
    BlockPos at = Lay(LiningFurnace.Blast, hearth, 3)[0];
    TestPlayer player = Supplied(bricks: 1, mortar: 1);
    player.GameMode = EnumGameMode.Creative;

    Press(player, at);

    Assert.Contains("bandedbrick-lined", CodeAt(at));
    Assert.Equal((1, 1), Held(player));
    Assert.Equal(0, Wear(player));
  }

  private sealed record Refused(
    BlockPos Click,
    IReadOnlyList<BlockPos> Cells,
    TestPlayer Player,
    string Code
  );

  private static Refused Case(string name) {
    TestPlayer player = Supplied();
    if (name == "none") {
      BlockPos top = Blast().AddCopy(0, 9, -1);
      Set(Fire, top);
      return new(top, [top], player, LiningAct.NoneCode);
    }
    bool cupola = name == "hooped plain in the cupola";
    LiningFurnace furnace = cupola ? LiningFurnace.Cupola : LiningFurnace.Blast;
    BlockPos hearth = cupola ? Cupola() : Blast();
    List<BlockPos> cells = Lay(furnace, hearth, 3);
    string code = LiningAct.GapCode;
    switch (name) {
      case "empty cell":
        Empty(cells[3]);
        break;
      case "hooped face in the blast":
        Set("iiex:hoopedbrick-face-red-n", cells[3]);
        break;
      case "hooped plain in the cupola":
        Set("iiex:hoopedbrick-plain-red-n", cells[3]);
        break;
      case "lined already":
        Lay(furnace, hearth, 3, Lined + "n");
        code = LiningAct.DoneCode;
        break;
      case "claimed":
        code = "";
        break;
      case "a brick short":
        player = Supplied(bricks: 17);
        code = LiningAct.ShortCode;
        break;
      case "mortar short":
        player = Supplied(mortar: 1);
        code = LiningAct.ShortCode;
        break;
    }
    return new(cells[0], cells, player, code);
  }

  private static void Claim(IWorldAccessor world, BlockPos? denied) =>
    world
      .Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(ci => !ci.ArgAt<BlockPos>(1).Equals(denied));

  private static string State(Refused c) =>
    string.Join(
      ",",
      c.Cells.Select(CodeAt).Append($"{Held(c.Player)} {Wear(c.Player)}")
    );

  public static TheoryData<string> Refusals =>
    [
      "none",
      "empty cell",
      "hooped face in the blast",
      "hooped plain in the cupola",
      "lined already",
      "claimed",
      "a brick short",
      "mortar short",
    ];

  // Fails when a refused click changes a block or takes anything, or answers another refusal (mutants: each test
  // of Refusal removed in turn; Pay moved before Refusal).
  [Theory]
  [MemberData(nameof(Refusals))]
  public void A_refused_course_stays_as_it_was(string name) {
    Refused c = Case(name);
    Claim(World.World, name == "claimed" ? c.Cells[5] : null);
    try {
      string before = State(c);

      bool lined = LiningAct.TryLine(
        World.World,
        c.Player.Player,
        c.Click,
        out string failure
      );
      EnumHandHandling handling = Press(c.Player, c.Click);

      Assert.False(lined);
      Assert.Equal(c.Code, failure);
      Assert.Equal(EnumHandHandling.PreventDefault, handling);
      Assert.Equal(before, State(c));
    } finally {
      Claim(World.World, null);
    }
  }

  private static void OnTheClient(TestPlayer player) {
    player.Entity.World = World.ClientApi.World;
    World.ClientApi.ClearReceivedCalls();
    Claim(World.ClientApi.World, null);
  }

  // Fails when a refusal says nothing or names another code on the client (mutant: the TriggerIngameError call
  // removed), or a land claim is worded a second time.
  [Theory]
  [MemberData(nameof(Refusals))]
  public void The_client_words_the_refusal(string name) {
    Refused c = Case(name);
    OnTheClient(c.Player);
    if (name == "claimed")
      Claim(World.ClientApi.World, c.Cells[5]);

    Press(c.Player, c.Click);

    var said = World
      .ClientApi.ReceivedCalls()
      .Where(x => x.GetMethodInfo().Name == "TriggerIngameError")
      .Select(x => (string)x.GetArguments()[1]!)
      .ToList();
    Assert.Equal(c.Code == "" ? [] : new[] { c.Code }, said);
    Claim(World.ClientApi.World, null);
  }

  // Fails when the short line does not carry the course's bricks and mortar (mutant: Line swaps them).
  [Fact]
  public void The_short_line_names_the_courses_price() {
    using var english = RealLang.Use("en");
    Refused c = Case("a brick short");
    OnTheClient(c.Player);

    Press(c.Player, c.Click);

    World
      .ClientApi.Received()
      .TriggerIngameError(
        c.Player.ActiveSlot.Itemstack!.Collectible,
        LiningAct.ShortCode,
        "It takes 18 refractory bricks and 2 mortar to line this"
      );
  }

  // Fails when the client's click changes the course or takes from the pack (mutant: the side test removed from
  // TryLine and ItemTrowel calls it on both sides).
  [Fact]
  public void The_client_click_changes_nothing() {
    BlockPos hearth = Blast();
    BlockPos at = Lay(LiningFurnace.Blast, hearth, 3)[0];
    TestPlayer player = Supplied();
    OnTheClient(player);

    Assert.Equal(EnumHandHandling.PreventDefault, Press(player, at));
    Assert.False(
      LiningAct.TryLine(World.ClientApi.World, player.Player, at, out _)
    );

    Assert.Equal(Fire, CodeAt(at));
    Assert.Equal((64, 16), Held(player));
  }

  private static string First(string prefix) =>
    World
      .World.Blocks.First(b => b?.Code?.Path.StartsWith(prefix) == true)
      .Code.ToString();

  // Fails when the trowel keeps a click it has no use for (mutants: PreventDefault set before the Plan test; the
  // IsBrick test removed from Plan).
  [Theory]
  [InlineData("the hearth part")]
  [InlineData("a canal")]
  [InlineData("a bedding floor")]
  [InlineData("a house wall of the same brick")]
  [InlineData("a cupola corner")]
  [InlineData("above the cupola's courses")]
  public void A_click_of_no_course_is_left_to_the_block(string what) {
    BlockPos hearth = what.Contains("cupola") ? Cupola() : Blast();
    BlockPos at = what switch {
      "the hearth part" => hearth,
      "a cupola corner" => hearth.AddCopy(1, 3, 1),
      "above the cupola's courses" => hearth.AddCopy(0, 5, -1),
      "a house wall of the same brick" => hearth.AddCopy(6, 3, 6),
      _ => hearth.AddCopy(0, 3, -2),
    };
    if (what == "a canal")
      Set(First("molten-canal-straight"), at);
    else if (what == "a bedding floor")
      Set(First("ore-beddingfloor-"), at);
    else if (what != "the hearth part")
      Set(Fire, at);
    TestPlayer player = Supplied();
    string before = CodeAt(at);

    Assert.Equal(EnumHandHandling.NotHandled, Press(player, at));

    Assert.Equal(before, CodeAt(at));
    Assert.Equal((64, 16), Held(player));
    Assert.Equal(0, Wear(player));
  }

  // Fails when the trowel's act stands between the hearth part and its stage (mutant: ItemTrowel's click run
  // before the block's, keeping every click).
  [Fact]
  public void The_hearth_part_still_takes_the_trowel_for_its_stage() {
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      "iiex:furnace-coldblasthearth-n",
      0
    );
    var furnace = (BlockEntityBlastFurnaceCold)world.GetBlockEntity(pos)!;
    world.World.Side.Returns(EnumAppSide.Server);
    int slot = 1;
    foreach (
      string code in new[] { Tier1, "game:clay-fire", Mortar }.Concat([
        "game:burnedbrick-cream",
      ])
    )
      player.Hotbar[slot++].Itemstack = new ItemStack(
        world.RegisterItem(code),
        64
      );
    var trowel = new ItemTrowel {
      Code = new AssetLocation("iiex:trowel-iron"),
      Durability = 100,
    };
    world.Register(trowel);
    player.ActiveSlot.Itemstack = new ItemStack(trowel);
    var selection = Aimed(pos);

    bool taken = world
      .World.BlockAccessor.GetBlock(pos)
      .OnBlockInteractStart(world.World, player.Player, selection);
    var handling = EnumHandHandling.NotHandled;
    trowel.OnHeldInteractStart(
      player.ActiveSlot,
      player.Entity,
      selection,
      null,
      true,
      ref handling
    );

    Assert.True(taken);
    Assert.Equal(1, furnace.Stage);
    Assert.Equal(EnumHandHandling.NotHandled, handling);
  }

  private static (ItemTrowel Item, TestPlayer Player, int Slot) Previewing() {
    var item = new ItemTrowel {
      Code = new AssetLocation("iiex:trowel-clicktest"),
    };
    item.OnLoadedNative(World.ClientApi);
    TestPlayer player = Supplied();
    player.ActiveSlot.Itemstack = new ItemStack(item);
    World.ClientApi.World.ClearReceivedCalls();
    return (item, player, ExHighlightSlots.Reserve("iiex:lining-preview"));
  }

  private static (List<BlockPos> Cells, List<int> Colors) Tint(int slotId) =>
    World
      .ClientApi.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.HighlightBlocks)
        && (int)c.GetArguments()[1]! == slotId
      )
      .Select(c =>
        (
          (List<BlockPos>)c.GetArguments()[2]!,
          c.GetArguments()[3] as List<int> ?? []
        )
      )
      .Last();

  private static void Idle(ItemTrowel item, TestPlayer player, BlockPos aim) {
    player.Player.CurrentBlockSelection.Returns(Aimed(aim));
    item.OnHeldIdle(player.ActiveSlot, player.Entity);
  }

  // Fails when the preview tints in another colour, or stays after the act or after the pack changes under a
  // standing aim (mutant: the Clear on a changed count removed from OnHeldIdle).
  [Fact]
  public void The_preview_follows_the_pack_and_the_course() {
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    var (item, player, slot) = Previewing();
    player.Hotbar[1].Itemstack = Stack(Tier1, 17);

    Idle(item, player, cells[0]);

    Assert.Equal(cells.ToHashSet(), Tint(slot).Cells.ToHashSet());
    Assert.Equal(
      Enumerable.Repeat(ExCoursePreview.DefaultRefuseColor, 12),
      Tint(slot).Colors
    );

    player.Hotbar[1].Itemstack = Stack(Tier1, 18);
    Idle(item, player, cells[0]);

    Assert.Equal(cells.ToHashSet(), Tint(slot).Cells.ToHashSet());
    Assert.Equal(
      Enumerable.Repeat(ExCoursePreview.DefaultChangeColor, 12),
      Tint(slot).Colors
    );

    Press(player, cells[0]);
    Idle(item, player, cells[0]);

    Assert.Empty(Tint(slot).Cells);
  }

  // Fails when a gap leaves the bare cells green, or leaves the gap untinted (mutant: Preview returns the bare
  // cells as change with a gap).
  [Fact]
  public void A_gap_tints_the_bare_cells_and_the_gap_refused() {
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    Empty(cells[3]);
    Set(Full, cells[4]);
    var (item, player, slot) = Previewing();

    Idle(item, player, cells[0]);

    Assert.Equal(
      cells.Where((_, i) => i != 4).ToHashSet(),
      Tint(slot).Cells.ToHashSet()
    );
    Assert.Equal(
      Enumerable.Repeat(ExCoursePreview.DefaultRefuseColor, 11),
      Tint(slot).Colors
    );
  }

  private const string Cream = "game:brickcourse-four-running-cream";
  private const string PlainCream = "iiex:bandedbrick-plain-cream";

  private static List<BlockPos> CornersAt(
    LiningFurnace furnace,
    BlockPos hearth,
    int y
  ) =>
    [
      .. furnace
        .Corners.Where(c => c.At.Y == y)
        .Select(c => hearth.AddCopy(c.At.X, c.At.Y, c.At.Z)),
    ];

  private static void Access(BlockPos? denied) =>
    World
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(ci =>
        ci.ArgAt<BlockPos>(1).Equals(denied)
          ? EnumWorldAccessResponse.LandClaimed
          : EnumWorldAccessResponse.Granted
      );

  private static HashSet<BlockPos> Green(BlockPos aim) {
    var (item, player, slot) = Previewing();
    Idle(item, player, aim);
    Assert.All(
      Tint(slot).Colors,
      c => Assert.Equal(ExCoursePreview.DefaultChangeColor, c)
    );
    return [.. Tint(slot).Cells];
  }

  // Fails when a corner of the course keeps its vanilla brick, is left out of the preview, is paid for or
  // drops another block (mutants: the swap removed from TryLine; the corners removed from Preview).
  [Theory]
  [InlineData("blast", 3, 12, 4)]
  [InlineData("blast", 6, 8, 8)]
  [InlineData("cupola", 3, 4, 4)]
  public void The_click_closes_the_corners_of_its_course(
    string name,
    int y,
    int bare,
    int closed
  ) {
    Access(null);
    bool blast = name == "blast";
    LiningFurnace furnace = blast ? LiningFurnace.Blast : LiningFurnace.Cupola;
    BlockPos hearth = blast ? Blast() : Cupola();
    List<BlockPos> cells = Lay(furnace, hearth, y);
    List<BlockPos> corners = CornersAt(furnace, hearth, y);
    foreach (BlockPos at in corners)
      Set(Cream, at);
    Assert.Equal(bare, cells.Count);
    Assert.Equal(closed, corners.Count);
    Assert.Equal([.. cells, .. corners], Green(cells[0]));

    TestPlayer player = Supplied();
    Press(player, cells[0]);

    Assert.All(corners, at => Assert.Equal(PlainCream, CodeAt(at)));
    (int bricks, int mortar) = furnace.Bill(furnace.CellsOf(y));
    Assert.Equal((64 - bricks, 16 - mortar), Held(player));
    ItemStack[] drops = World
      .Accessor.GetBlock(corners[0])
      .GetDrops(World.World, corners[0], player.Player);
    Assert.Equal(Cream, Assert.Single(drops).Collectible.Code.ToString());
  }

  // The cells of a level the layout lays in brick: lining, stack and stack fill.
  private static List<BlockPos> Walled(BlockPos hearth, int y) {
    var structure = (JObject)
      ExBlockDef
        .Create("iiex", "layoutprobe")
        .MultiblockLayout(ColdBlastFurnaceLayout.Draw)
        .ToJson()["attributes"]!["multiblockStructure"]!;
    string[] codes = [IiexCodes.Lining, IiexCodes.Stack, IiexCodes.StackFill];
    var numbers = (JObject)structure["blockNumbers"]!;
    HashSet<int> brick =
    [
      .. codes.Select(c => (int)numbers[new AssetLocation(c).ToString()]!),
    ];
    return
    [
      .. structure["offsets"]!
        .Where(o => (int)o["y"]! == y && brick.Contains((int)o["w"]!))
        .Select(o => hearth.AddCopy((int)o["x"]!, y, (int)o["z"]!)),
    ];
  }

  // Fails when a brick touching the lining of a banded course, at a side or a corner, stays vanilla after the
  // click (mutant: the swap removed from TryLine).
  [Fact]
  public void A_banded_course_leaves_no_vanilla_brick_against_its_lining() {
    Access(null);
    var left = new List<string>();
    foreach (int y in LiningFurnace.Blast.Levels) {
      BlockPos hearth = Blast();
      List<BlockPos> walled = Walled(hearth, y);
      foreach (BlockPos at in walled)
        Set(Cream, at);
      var bands = new DummySlot(Stack("iiex:band", 64));
      foreach (BlockPos at in walled)
        if (CodeAt(at) == Cream)
          ItemBand.TryBand(World.World, bands, Aimed(at), true, true, out _);
      Assert.Contains(walled, at => CodeAt(at).Contains("bandedbrick-face"));
      List<BlockPos> lining = Ring(LiningFurnace.Blast, hearth, y);

      Press(Supplied(), lining[0]);

      Assert.All(
        lining,
        at => Assert.Contains("bandedbrick-lined", CodeAt(at))
      );
      left.AddRange(
        walled
          .Where(at =>
            CodeAt(at).StartsWith("game:")
            && lining.Any(l =>
              Math.Abs(l.X - at.X) <= 1 && Math.Abs(l.Z - at.Z) <= 1
            )
          )
          .Select(at => $"{at.X - hearth.X},{y},{at.Z - hearth.Z} {CodeAt(at)}")
      );
    }

    Assert.Empty(left);
  }

  // Fails when a refractory brick, fire brick, an empty cell or a claimed cell is changed or tinted (mutants:
  // the CommonBricks test, the fire test or the claim test removed from LiningAct).
  [Theory]
  [InlineData(Fire, false)]
  [InlineData("game:refractorybricks-good-tier1", false)]
  [InlineData("iiex:bandedbrick-corner-tier1-n", false)]
  [InlineData("iiex:hoopedbrick-corner-tier1-n", false)]
  [InlineData("air", false)]
  [InlineData(Cream, true)]
  public void A_corner_that_keeps_its_brick_is_left(string code, bool claimed) {
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    BlockPos corner = CornersAt(LiningFurnace.Blast, hearth, 3)[0];
    if (code != "air")
      Set(code, corner);
    else
      Empty(corner);
    string was = CodeAt(corner);
    Access(claimed ? corner : null);

    Assert.Equal([.. cells], Green(cells[0]));
    Press(Supplied(), cells[0]);
    Access(null);

    Assert.Equal(was, CodeAt(corner));
    Assert.All(cells, at => Assert.Contains("bandedbrick-lined", CodeAt(at)));
  }

  // Fails when a banded or hooped corner the click closes is not tinted or is exchanged, or one already closed is
  // tinted (mutants: the IsDrawnClosed branch removed; its both-linings-stand test removed).
  [Fact]
  public void A_half_lined_course_tints_the_corners_that_close_by_the_click() {
    Access(null);
    BlockPos hearth = Blast();
    Lay(LiningFurnace.Blast, hearth, 3);
    foreach ((int x, int z) in new[] { (-1, -2), (-2, -1), (1, -2), (2, -1) })
      Set(Lined + "n", hearth.AddCopy(x, 3, z));
    BlockPos ours = hearth.AddCopy(-2, 3, -2);
    BlockPos vanilla = hearth.AddCopy(2, 3, -2);
    BlockPos banded = hearth.AddCopy(-2, 3, 2);
    BlockPos hooped = hearth.AddCopy(2, 3, 2);
    Set("iiex:bandedbrick-corner-red-n", ours);
    Set(Cream, vanilla);
    Set("iiex:bandedbrick-corner-fire-n", banded);
    Set("iiex:hoopedbrick-corner-red-n", hooped);
    List<BlockPos> bare =
    [
      .. Ring(LiningFurnace.Blast, hearth, 3).Where(at => CodeAt(at) == Fire),
    ];

    Assert.Equal(8, bare.Count);
    Assert.Equal([.. bare, vanilla, banded, hooped], Green(bare[0]));

    Press(Supplied(), bare[0]);

    Assert.Equal("iiex:bandedbrick-corner-red-n", CodeAt(ours));
    Assert.Equal("iiex:bandedbrick-corner-fire-n", CodeAt(banded));
    Assert.Equal("iiex:hoopedbrick-corner-red-n", CodeAt(hooped));
    Assert.Equal(PlainCream, CodeAt(vanilla));
  }

  // Fails when a refused course leaves its corners untinted or green, or tints a corner beside a gap (mutants:
  // the corners dropped from a refused preview; either linings-stand-or-change test removed from Corners).
  [Fact]
  public void A_refused_course_tints_its_corners_as_its_cells() {
    Access(null);
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    List<BlockPos> corners = CornersAt(LiningFurnace.Blast, hearth, 3);
    foreach (BlockPos at in corners)
      Set(Cream, at);
    var (item, player, slot) = Previewing();
    player.Hotbar[1].Itemstack = Stack(Tier1, 17);

    Idle(item, player, cells[0]);

    Assert.Equal([.. cells, .. corners], Tint(slot).Cells.ToHashSet());
    Assert.All(
      Tint(slot).Colors,
      c => Assert.Equal(ExCoursePreview.DefaultRefuseColor, c)
    );

    foreach ((int x, int z) in new[] { (-1, -2), (2, 1) }) {
      BlockPos gap = hearth.AddCopy(x, 3, z);
      Empty(gap);
      var (again, other, at) = Previewing();
      Idle(again, other, cells.First(c => !c.Equals(gap)));
      List<BlockPos> beside =
      [
        .. corners.Where(c => c.ManhattenDistance(gap) == 1),
      ];
      Assert.Single(beside);
      Assert.Equal(
        [.. cells, .. corners.Except(beside)],
        Tint(at).Cells.ToHashSet()
      );
      Set(Fire, gap);
    }
  }

  // Fails when a vanilla brick laid beside a standing lining stays, or one beside a single lining is turned
  // (mutants: CloseCorner not called by the banded brick or the hooped one; either IsLining test removed).
  [Theory]
  [InlineData(Lined + "n", Lined + "n", true)]
  [InlineData("iiex:hoopedbrick-linedface-red-n", Full, true)]
  [InlineData(Lined + "n", Fire, false)]
  [InlineData(Fire, Lined + "n", false)]
  public void A_corner_laid_beside_a_lining_closes(
    string north,
    string west,
    bool closes
  ) {
    BlockPos hearth = Cupola();
    LiningCourse.ClaimCorners(World.Api, hearth, LiningFurnace.Cupola);
    BlockPos corner = hearth.AddCopy(-1, 3, -1);
    BlockPos east = corner.AddCopy(BlockFacing.EAST);
    BlockPos south = corner.AddCopy(BlockFacing.SOUTH);
    Set(north, east);
    Set(west, south);
    Set(Cream, corner);

    foreach (BlockPos at in new[] { east, south })
      World
        .Accessor.GetBlock(at)
        .OnNeighbourBlockChange(World.World, at, corner);
    LiningCourse.ReleaseCorners(World.Api, hearth);

    Assert.Equal(closes ? PlainCream : Cream, CodeAt(corner));
  }

  // Fails when the band, the small band on a ring or the hoop passes a plain banded brick by (mutants: VanillaPath
  // out of ItemBand, CourseIroning or BlockHoopedBrick.BrickAt; ItemHoop's `Kind: not Plain` test removed).
  [Theory]
  [InlineData("iiex:band", "bandedbrick-corner-cream")]
  [InlineData("iiex:band-thin", "bandedbrick-step")]
  [InlineData("iiex:hoop", "hoopedbrick-corner-cream")]
  public void The_irons_take_a_plain_banded_brick(string iron, string worn) {
    BlockPos at = Blast().AddCopy(0, 20, 0);
    bool ring = iron == "iiex:band-thin";
    int width = ring ? 3 : 2;
    List<BlockPos> course =
    [
      .. from x in Enumerable.Range(0, width)
      from z in Enumerable.Range(0, width)
      where !ring || x != 1 || z != 1
      select at.AddCopy(x, 0, z),
    ];
    foreach (BlockPos pos in course)
      Set(PlainCream, pos);
    ItemStack held = Stack(iron, 8);
    var slot = new DummySlot(held);

    bool ironed =
      iron == "iiex:hoop"
        ? ItemHoop.TryHoop(
          World.World,
          slot,
          Aimed(at),
          false,
          true,
          true,
          out _
        )
        : ItemBand.TryBand(World.World, slot, Aimed(at), true, true, out _);

    Assert.True(ironed);
    Assert.All(course, pos => Assert.Contains(worn, CodeAt(pos)));
  }

  // Fails when the crowbar pays a band for the plain corners of a course never banded, or leaves the plain
  // corners of a banded one (mutant: Ironed returns its cells).
  [Fact]
  public void The_crowbar_takes_no_band_from_a_lined_corner() {
    Access(null);
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    List<BlockPos> corners = CornersAt(LiningFurnace.Blast, hearth, 3);
    foreach (BlockPos at in corners)
      Set(Cream, at);
    Press(Supplied(), cells[0]);

    Assert.Empty(BrickUnhoop.Cells(World.Accessor, corners[0]));

    BlockPos face = corners[0].AddCopy(BlockFacing.WEST);
    Set("iiex:bandedbrick-face-cream-w", face);

    Assert.Contains(corners[0], BrickUnhoop.Cells(World.Accessor, corners[0]));
  }

  // Fails when a lined brick with no band offers to take off the band of the course it touches (mutant: IsCourseCell
  // takes every course brick).
  [Fact]
  public void A_lined_brick_with_no_band_offers_no_crowbar() {
    Access(null);
    BlockPos hearth = Blast();
    List<BlockPos> cells = Lay(LiningFurnace.Blast, hearth, 3);
    List<BlockPos> corners = CornersAt(LiningFurnace.Blast, hearth, 3);
    foreach (BlockPos at in corners)
      Set(Cream, at);
    Press(Supplied(), cells[0]);
    BlockPos face = corners[0].AddCopy(BlockFacing.WEST);
    Set("iiex:bandedbrick-face-cream-w", face);
    List<BlockPos> bare =
    [
      .. cells.Where(at => CodeAt(at).StartsWith("iiex:bandedbrick-lined-")),
    ];

    Assert.NotEmpty(bare);
    Assert.NotEmpty(BrickUnhoop.Help(World.World, face));
    Assert.All(bare, at => Assert.Empty(BrickUnhoop.Help(World.World, at)));
  }

  // The cells of a course that takes a band: round each furnace, and eight bricks round an open cell with no hearth.
  private static IReadOnlyList<BlockPos> BandedCourse(string furnace) {
    if (furnace == "blast") {
      BlockPos hearth = Blast();
      IReadOnlyList<BlockPos>? drawn = ColdBlastCourse.At(
        World.Accessor,
        hearth.AddCopy(0, 3, -2)
      );
      Assert.NotNull(drawn);
      return drawn;
    }
    BlockPos bore = furnace switch {
      "cupola" => Cupola().UpCopy(3),
      "puddling" => Site("iiex:furnace-puddlinghearth-n").AddCopy(3, 3, -1),
      _ => Site(Fire).UpCopy(8),
    };
    return [.. CourseRing.Round.Select(c => bore.AddCopy(c.X, 0, c.Z))];
  }

  // Fails when the crowbar leaves a plain brick of a banded course (mutants: IsPlain false for a ring's cells; false
  // for a drawn course's), strips the lining of a bare lined one, or gives an iron for a plain one.
  [Theory]
  [InlineData("blast", "face")]
  [InlineData("cupola", "face")]
  [InlineData("puddling", "thin")]
  [InlineData("free", "face")]
  public void The_crowbar_turns_the_plain_bricks_back_with_their_course(
    string furnace,
    string kind
  ) {
    foreach (bool clickPlain in new[] { false, true }) {
      IReadOnlyList<BlockPos> course = BandedCourse(furnace);
      foreach (BlockPos at in course)
        Set($"iiex:bandedbrick-{kind}-cream-n", at);
      Set(PlainCream, course[0]);
      Set(PlainCream, course[^1]);
      Set(Lined + "n", course[2]);
      TestPlayer player = World.Player();
      player.GameMode = EnumGameMode.Survival;
      player.Hold(CrowbarTool.In(World));

      Assert.True(
        BrickUnhoop.TryUnhoop(
          World.World,
          player.Player,
          course[clickPlain ? 0 : 1]
        )
      );

      Assert.All(
        course.Where(at => at != course[2]),
        at => Assert.Equal(Cream, CodeAt(at))
      );
      Assert.Equal(Lined + "n", CodeAt(course[2]));
      ItemStack given = Assert.Single(
        player.Hotbar.Select(s => s.Itemstack).OfType<ItemStack>(),
        stack => stack.Collectible.Tool != EnumTool.Crowbar
      );
      Assert.Equal(
        kind == "thin" ? "iiex:band-thin" : "iiex:band",
        given.Collectible.Code.ToString()
      );
      Assert.Equal(1, given.StackSize);
    }
  }

  private static WorldInteraction[] HelpAt(BlockPos at) {
    var item = new ItemTrowel {
      Code = new AssetLocation("iiex:trowel-helptest"),
    };
    item.OnLoadedNative(World.ClientApi);
    var player = Substitute.For<IClientPlayer>();
    player.CurrentBlockSelection.Returns(Aimed(at));
    World.ClientApi.World.Player.Returns(player);
    return
    [
      .. item.GetHeldInteractionHelp(new DummySlot(new ItemStack(item)))
        .Where(h => h.ActionLangCode.StartsWith("iiex:")),
    ];
  }

  private static string Shown(WorldInteraction help) =>
    $"{help.ActionLangCode} {help.MouseButton} "
    + string.Join(
      " ",
      help.Itemstacks.Select(s => $"{s.StackSize}x{s.Collectible.Code}")
    );

  // Fails when the help's numbers are not the course's (mutant: Mortar and Bricks swapped in LiningHelp), or when
  // it offers a course that cannot be lined (mutant: the Gaps test removed).
  [Fact]
  public void The_held_help_names_the_courses_price() {
    BlockPos blast = Blast();
    List<BlockPos> ring = Lay(LiningFurnace.Blast, blast, 3);
    BlockPos cupola = Cupola();
    BlockPos four = Lay(LiningFurnace.Cupola, cupola, 3)[0];
    foreach (
      (BlockPos at, int bricks, int mortar) in new[]
      {
        (ring[0], 18, 2),
        (four, 6, 1),
      }
    )
      Assert.Equal(
        [
          $"iiex:heldhelp-trowel-line Right {bricks}x{Tier1} "
            + $"{bricks}x{Tier2} {bricks}x{Tier3}",
          $"iiex:heldhelp-trowel-mortar Right {mortar}x{Mortar}",
        ],
        HelpAt(at).Select(Shown)
      );

    Empty(ring[3]);
    Assert.Empty(HelpAt(ring[0]));
    Lay(LiningFurnace.Blast, blast, 3, Lined + "n");
    Assert.Empty(HelpAt(ring[0]));
  }

  // A north puddling hearth with its foot laid: red brick in every cell.
  private static BlockPos PuddlingFoot() {
    BlockPos hearth = Site("iiex:furnace-puddlinghearth-n");
    foreach (StackFoot.Row row in StackFoot.Rows)
      Set(BandedBrick.PlacedCode("red"), FootCell(hearth, row));
    return hearth;
  }

  private static BlockPos FootCell(BlockPos hearth, StackFoot.Row row) =>
    hearth.AddCopy(row.Cell.X, row.Cell.Y, row.Cell.Z);

  // The floor cells first.
  private static List<BlockPos> FootLined(BlockPos hearth) =>
    [.. StackFoot.Rows.Where(r => r.Lines).Select(r => FootCell(hearth, r))];

  // Fails when a foot cell or a face of it does not take the trowel (mutant: asked left null).
  [Fact]
  public void Every_foot_cell_lines_the_foot_from_every_side() {
    BlockPos hearth = PuddlingFoot();
    foreach (StackFoot.Row row in StackFoot.Rows)
      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        foreach (BlockPos lined in FootLined(hearth))
          Set(BandedBrick.PlacedCode("red"), lined);
        TestPlayer player = Supplied();

        Press(player, FootCell(hearth, row), face: face);

        Assert.Equal((64 - 15, 16 - 2), Held(player));
        Assert.All(
          FootLined(hearth)[..2],
          at => Assert.StartsWith("iiex:bandedbrick-linedtop-red-", CodeAt(at))
        );
        Assert.All(
          FootLined(hearth)[2..],
          at => Assert.StartsWith("iiex:bandedbrick-lined-red-", CodeAt(at))
        );
      }
  }

  // Fails when a relaid cell is billed with its neighbours or not at 2 and 1, or a lined cell keeps its brick
  // or its refractory (mutant: the foot's bill asked for all ten sides).
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void A_relaid_foot_cell_is_lined_alone_and_gives_both_back(int cell) {
    BlockPos hearth = PuddlingFoot();
    Press(Supplied(), FootCell(hearth, StackFoot.Rows[0]));
    BlockPos relaid = FootLined(hearth)[cell];
    Set(BandedBrick.PlacedCode("red"), relaid);
    TestPlayer player = Supplied();

    Press(player, relaid);

    Assert.Equal((64 - 2, 16 - 1), Held(player));
    var drops = World
      .Accessor.GetBlock(relaid)
      .GetDrops(World.World, relaid, null!)
      .Select(d => (d.Collectible.Code.ToString(), d.StackSize));
    Assert.Equal([(BandedBrick.PlacedCode("red"), 1), (Tier1, 1)], drops);
  }

  // Fails when rough clinker is lined or accepted by the layout (mutant: Bricks left null on the foot).
  [Fact]
  public void The_foot_takes_no_rough_clinker() {
    BlockPos hearth = PuddlingFoot();
    BlockPos wall = FootLined(hearth)[0];
    string rough = BandedBrick.PlacedCode("clinkerrough");
    Set(rough, wall);
    TestPlayer player = Supplied();

    bool lined = LiningAct.TryLine(
      World.World,
      player.Player,
      wall,
      out string failure
    );

    Assert.False(lined);
    Assert.Equal("iiex-lining-foot-gap", failure);
    Assert.Equal((64, 16), Held(player));
    Assert.Equal(rough, CodeAt(wall));
    Assert.All(
      new[]
      {
        IiexCodes.StackFootBrick,
        IiexCodes.StackFootWall,
        IiexCodes.StackFootFloor,
      },
      pattern =>
        Assert.False(
          WildcardUtil.Match(
            new AssetLocation(pattern),
            new AssetLocation(rough)
          )
        )
    );
  }
}
