using System;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire at work: stock laid and taken at the mouth, coke and the light, the bellows' blast, and the
/// fire that burns the coke and soaks the stock by calendar hours.</summary>
public class HollowFireFireTests {
  internal static readonly (float X, float Y, float Z) WestBack =
      (0f, 22f, 10f),
    EastFront = (20f, 22f, 25f);

  // 2 x 2 x 5: A/V 2, a short piece.
  internal static WorkPiece Bloom => WorkPiece.Fresh(Tests.Stock.Bloom);

  // 2 x 0.5 x 20: a long bar.
  internal static WorkPiece Bar => WorkPiece.Fresh(Tests.Stock.MerchantBar);

  // 20 wide, 2 thick: the plate place.
  internal static WorkPiece Plate => new(Tests.Stock.Pile4, 2f, 0f, "flatwide");

  internal static ItemStack Stock(
    HollowFireBlockTests.Rig rig,
    string code,
    WorkPiece piece,
    float tempC = 20f
  ) {
    Item item =
      rig.World.GetItem(new AssetLocation(code))
      ?? rig.World.RegisterItem(code, 1500f);
    var stack = new ItemStack(item);
    piece.ToStack(stack);
    item.SetTemperature(rig.World.World, stack, tempC);
    return stack;
  }

  internal static ItemStack Coke(HollowFireBlockTests.Rig rig, int count) =>
    new(
      rig.World.GetItem(new AssetLocation("game:coke"))
        ?? rig.World.RegisterItem("game:coke"),
      count
    );

  private static float TempOf(HollowFireBlockTests.Rig rig, Place place) {
    ItemStack stack = rig.Fire.StockIn(place)!;
    return stack.Collectible.GetTemperature(rig.World.World, stack);
  }

  // A click at a point of the hollow, in principal voxels, through the filler's entry as the engine makes it.
  internal static bool Mouth(
    HollowFireBlockTests.Rig rig,
    ItemStack? held,
    (float X, float Y, float Z) at
  ) {
    rig.Player.ActiveSlot.Itemstack = held;
    int cx = (int)MathF.Floor(at.X / 16f),
      cy = (int)MathF.Floor(at.Y / 16f),
      cz = (int)MathF.Floor(at.Z / 16f);
    return ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection {
        Position = HollowFireBlockTests.Origin.Copy(),
        HitPosition = new Vec3d(
          at.X / 16f - cx,
          at.Y / 16f - cy,
          at.Z / 16f - cz
        ),
      },
      HollowFireBlockTests.Origin.AddCopy(cx, cy, cz)
    );
  }

  // The player's looked-at selection: the box of control `box` in the principal cell, or none.
  private static void Aim(HollowFireBlockTests.Rig rig, string? box) {
    rig.Player.Player.CurrentBlockSelection.Returns(
      box == null
        ? null
        : new BlockSelection {
          Position = HollowFireBlockTests.Origin.Copy(),
          SelectionBoxId = box,
        }
    );
  }

  // A click on the coke heap's box in the middle cell, through the filler's entry as the engine makes it.
  internal static bool Fuel(HollowFireBlockTests.Rig rig, ItemStack? held) {
    rig.Player.ActiveSlot.Itemstack = held;
    return ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection {
        Position = HollowFireBlockTests.Origin.Copy(),
        SelectionBoxId = "fuel",
      },
      HollowFireBlockTests.Origin.AddCopy(0, 0, 1)
    );
  }

  internal static string[] Errors(HollowFireBlockTests.Rig rig) =>
    [
      .. rig
        .Player.ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!),
    ];

  private static bool InHotbar(HollowFireBlockTests.Rig rig, ItemStack stack) =>
    Enumerable
      .Range(0, TestPlayer.HotbarSlots)
      .Any(i =>
        rig.Player.StackInSlot(i)?.Collectible.Code == stack.Collectible.Code
      );

  // Game hours one fire tick spans at the test calendar: 0.5 s at 30 game seconds a second.
  private const double TickHours = 0.5 * 30.0 / 3600.0;

  // Passes the hours as fire ticks of one tick's span each, so no tick reads as a reload.
  internal static void Pass(HollowFireBlockTests.Rig rig, double hours) {
    int ticks = Math.Max(1, (int)Math.Ceiling(hours / TickHours - 1e-9));
    for (int i = 0; i < ticks; i++) {
      rig.World.AdvanceDays(hours / ticks / 24.0);
      ReflectionHelpers.Invoke(rig.Fire, "OnServerTick", 0.5f);
    }
  }

  // The west leaf stands lifted while the fire is charged and lit, then drops: the stock soaks behind a shut leaf.
  internal static void Charge(
    HollowFireBlockTests.Rig rig,
    Place place,
    WorkPiece piece,
    int coke = 8,
    float blast = MaxBlast
  ) {
    Pass(rig, 0);
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    Assert.Equal(
      Refusal.None,
      rig.Fire.TryLay(
        new DummySlot(Stock(rig, "iiex:stock-test", piece)),
        place is Place.WestBack ? 0f : 20f,
        10f
      )
    );
    var heap = new DummySlot(Coke(rig, coke));
    for (int i = 0; i < coke; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    rig.Fire.MainBlast = blast;
  }

  // Fails when Pick is fed a fixed point: both pieces land on the first free short place.
  [Fact]
  public void Lays_on_the_place_under_the_cursor() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    ItemStack east = Stock(rig, "iiex:stock-a", Bloom);
    ItemStack west = Stock(rig, "iiex:stock-b", Bloom);

    Assert.True(Mouth(rig, east, EastFront));
    Assert.Equal(
      east.Collectible.Code,
      rig.Fire.StockIn(Place.EastFront)!.Collectible.Code
    );
    Assert.Null(rig.Fire.StockIn(Place.WestBack));
    Assert.True(Mouth(rig, west, WestBack));
    Assert.Equal(
      west.Collectible.Code,
      rig.Fire.StockIn(Place.WestBack)!.Collectible.Code
    );
    Assert.Empty(Errors(rig));
  }

  // Fails when the hollow test is dropped: a click below the mouth lays the piece.
  [Fact]
  public void A_click_below_the_hollow_lays_nothing() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack piece = Stock(rig, "iiex:stock-a", Bloom);

    Assert.False(Mouth(rig, piece, (0f, 5f, 10f)));
    Assert.Null(rig.Fire.StockIn(Place.WestBack));
    Assert.Same(piece, rig.Player.ActiveSlot.Itemstack);
  }

  private static string[] HelpAt(
    HollowFireBlockTests.Rig rig,
    (float X, float Y, float Z) at
  ) {
    int cx = (int)MathF.Floor(at.X / 16f),
      cy = (int)MathF.Floor(at.Y / 16f),
      cz = (int)MathF.Floor(at.Z / 16f);
    return
    [
      .. rig
        .Block.GetFillerInteractionHelp(
          rig.World.World,
          new BlockSelection
          {
            Position = HollowFireBlockTests.Origin.Copy(),
            HitPosition = new Vec3d(
              at.X / 16f - cx,
              at.Y / 16f - cy,
              at.Z / 16f - cz
            ),
          },
          rig.Player.Player,
          HollowFireBlockTests.Origin.AddCopy(cx, cy, cz)
        )
        .Select(i => i.ActionLangCode),
    ];
  }

  // Fails when the mouth arm is dropped from the placed help: a cell of the hollow lists no lay line. Fails when
  // coke or the light is listed on the mouth.
  [Fact]
  public void A_cell_of_the_hollow_shows_the_mouths_help() {
    var rig = HollowFireBlockTests.Stand();

    Assert.Equal(["iiex:blockhelp-hollowfire-lay"], HelpAt(rig, WestBack));
  }

  private static string[] FuelHelp(HollowFireBlockTests.Rig rig) =>
    [
      .. rig
        .Block.GetFillerInteractionHelp(
          rig.World.World,
          new BlockSelection
          {
            Position = HollowFireBlockTests.Origin.Copy(),
            SelectionBoxId = "fuel",
          },
          rig.Player.Player,
          HollowFireBlockTests.Origin.AddCopy(0, 0, 1)
        )
        .Select(i => i.ActionLangCode),
    ];

  // Fails when a fuel row stands where its click is refused: light on an empty or a burning heap, rake on an empty one,
  // coke on a full one, any behind shut leaves. Fails when the light line names no sneak.
  [Fact]
  public void The_coke_heap_shows_only_the_rows_that_apply() {
    const string coke = "iiex:blockhelp-hollowfire-coke",
      light = "iiex:blockhelp-hollowfire-light",
      rake = "iiex:blockhelp-hollowfire-rake";
    var rig = HollowFireBlockTests.Stand();
    Assert.Empty(FuelHelp(rig));
    rig.Fire.ToggleWest();
    Assert.Equal([coke], FuelHelp(rig));

    var heap = new DummySlot(Coke(rig, CokeCapacity));
    rig.Fire.TryAddFuel(heap);
    Assert.Equal([coke, light, rake], FuelHelp(rig));
    Assert.Equal(
      "shift",
      rig.Block.GetFillerInteractionHelp(
          rig.World.World,
          new BlockSelection {
            Position = HollowFireBlockTests.Origin.Copy(),
            SelectionBoxId = "fuel",
          },
          rig.Player.Player,
          HollowFireBlockTests.Origin.AddCopy(0, 0, 1)
        )
        .Single(i => i.ActionLangCode == light)
        .HotKeyCode
    );
    while (heap.Itemstack is { StackSize: > 0 })
      rig.Fire.TryAddFuel(heap);
    Assert.Equal([light, rake], FuelHelp(rig));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    Assert.Equal([rake], FuelHelp(rig));
  }

  private static int Sounded(
    HollowFireBlockTests.Rig rig,
    AssetLocation sound
  ) =>
    rig
      .World.World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "PlaySoundAt"
        && sound.Equals(c.GetArguments()[0])
      );

  // Fails when a piece laid or taken is silent, or a refused one sounds.
  [Fact]
  public void A_piece_laid_or_taken_sounds_and_a_refused_one_does_not() {
    var rig = HollowFireBlockTests.Stand();
    ItemStack bloom = Stock(rig, "iiex:stock-a", Bloom);
    Mouth(rig, bloom, WestBack);
    Assert.Equal(0, Sounded(rig, ExSounds.Ingot));

    rig.Fire.ToggleWest();
    Mouth(rig, bloom, WestBack);
    Assert.Equal(1, Sounded(rig, ExSounds.Ingot));
    Mouth(rig, null, WestBack);
    Assert.Equal(2, Sounded(rig, ExSounds.Ingot));
    Mouth(rig, null, WestBack);
    Assert.Equal(2, Sounded(rig, ExSounds.Ingot));
  }

  // Fails when coke goes in silent, or coke refused at a shut leaf sounds.
  [Fact]
  public void Coke_added_sounds_and_coke_refused_does_not() {
    var rig = HollowFireBlockTests.Stand();
    Fuel(rig, Coke(rig, 3));
    Assert.Equal(0, Sounded(rig, IiexSounds.CharcoalPile));

    rig.Fire.ToggleWest();
    Fuel(rig, Coke(rig, 3));
    Assert.Equal(1, Sounded(rig, IiexSounds.CharcoalPile));
  }

  private static byte MouthLight(HollowFireBlockTests.Rig rig, int x = 0) =>
    ((IFillerLightSource)rig.Block).GetFillerLightHsv(
      rig.World.Accessor,
      HollowFireBlockTests.Origin,
      HollowFireBlockTests.Origin.AddCopy(x, 1, 1),
      null
    )[2];

  // Fails when the fire is dark, lights an end cell, lights unlit, or keeps one level at every heat.
  [Fact]
  public void A_lit_fire_lights_the_mouth_by_its_heat() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)));
    Assert.Equal(0, MouthLight(rig));

    rig.Fire.TryLight();
    Assert.Equal(12, MouthLight(rig));
    Assert.Equal(0, MouthLight(rig, -1));
    rig.Fire.MainBlast = MaxBlast;
    rig.Fire.Advance(0.001);
    Assert.Equal(24, MouthLight(rig));
  }

  // Fails when shut leaves do not darken the fire, or the fall is not held for a tenth of a game hour.
  [Fact]
  public void Shut_leaves_darken_the_mouth_once_the_fall_is_held() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)));
    rig.Fire.TryLight();
    rig.Fire.ToggleWest();
    Assert.Equal(12, MouthLight(rig));

    Pass(rig, 0.11);

    Assert.Equal(0, MouthLight(rig));
  }

  private static int Redraws(HollowFireBlockTests.Rig rig) =>
    rig
      .World.Accessor.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "MarkBlockDirty");

  // Fails when the stroke, a leaf or the valve asks for a redraw (mutant: Changed calls MarkDirty(true)), which relights
  // the cell and blinks the coke heap.
  [Fact]
  public void A_stroke_a_leaf_and_the_cock_sync_without_a_redraw() {
    var rig = HollowFireBlockTests.Stand();
    Seat(rig, Seated);
    rig.World.Accessor.ClearReceivedCalls();

    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    rig.Fire.ToggleCock();
    Stroke(rig, Inner, BlockFacing.WEST);

    Assert.Equal(StrokeBlast, rig.Fire.Stroke, 3);
    Assert.Equal(0, Redraws(rig));
    rig.World.Accessor.Received(4).MarkBlockEntityDirty(rig.Fire.Pos);
  }

  // Fails when a 20-long bar shuts its row: the bloom is refused full, as with bars in both back places.
  [Fact]
  public void A_bloom_goes_in_beside_a_bar_of_20() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    LayAll(rig, Bar, (0f, 25f));
    ItemStack bloom = Stock(rig, "iiex:stock-b", Bloom);

    Assert.True(Mouth(rig, bloom, EastFront));

    Assert.Empty(Errors(rig));
    Assert.NotNull(rig.Fire.StockIn(Place.EastFront));
    Assert.True(Mouth(rig, null, EastFront));
    Assert.Null(rig.Fire.StockIn(Place.EastFront));
    Assert.NotNull(rig.Fire.StockIn(Place.LongFront));
  }

  // Fails when the seat is not saved with its piece: the reloaded bar is drawn on the bloom's row, in seat 0.
  [Fact]
  public void A_bar_seated_past_a_bloom_stays_there_after_a_reload() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    LayAll(rig, Bloom, (0f, 25f));
    LayAll(rig, Bar, (0f, 25f));
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);
    var loaded = new BlockEntityHollowFire {
      Pos = HollowFireBlockTests.Origin,
      Block = rig.Block,
    };
    rig.World.Attach(loaded);
    loaded.FromTreeAttributes(tree, rig.World.World);

    var drawn = (System.Collections.Generic.List<HollowFireMesh.Laid>)
      ReflectionHelpers.Invoke(loaded, "Laid")!;

    Assert.Equal(
      2f,
      drawn.Single(p => p.Place == Place.LongFront).Seat!.Value.Z,
      0
    );
  }

  // Fails when the take line is offered with no piece lying: an empty fire lists it, or a laid piece does not.
  [Fact]
  public void The_take_line_stands_only_while_a_piece_lies() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    Assert.DoesNotContain(
      "iiex:blockhelp-hollowfire-take",
      HelpAt(rig, WestBack)
    );

    Assert.Equal(
      Refusal.None,
      rig.Fire.TryLay(new DummySlot(Stock(rig, "iiex:stock-a", Bloom)), 0f, 10f)
    );

    Assert.Contains("iiex:blockhelp-hollowfire-take", HelpAt(rig, WestBack));
  }

  // Fails when the arm is shown below the hollow, where a click does nothing.
  [Fact]
  public void A_point_below_the_hollow_shows_no_mouth_help() {
    var rig = HollowFireBlockTests.Stand();

    Assert.DoesNotContain(
      "iiex:blockhelp-hollowfire-lay",
      HelpAt(rig, (0f, 5f, 10f))
    );
  }

  // Fails when the leaf check is removed: the piece is laid behind a shut leaf.
  [Fact]
  public void Shut_leaf_refuses_the_piece() {
    var rig = HollowFireBlockTests.Stand();
    ItemStack piece = Stock(rig, "iiex:stock-a", Bloom);

    Assert.True(Mouth(rig, piece, WestBack));
    Assert.Null(rig.Fire.StockIn(Place.WestBack));
    Assert.Same(piece, rig.Player.ActiveSlot.Itemstack);
    Assert.Equal(["iiex-hollowfire-westleafshut"], Errors(rig));

    rig.Fire.ToggleEast();
    Assert.True(Mouth(rig, piece, WestBack));
    Assert.Null(rig.Fire.StockIn(Place.WestBack));
    Assert.Equal(2, Errors(rig).Length);
  }

  // Fails when a bar asks for the leaves of its place and not of its floor: the 20 long bar then wants both, the one
  // across the joint only one.
  [Fact]
  public void A_bar_needs_the_leaves_its_floor_lies_behind() {
    var rig = HollowFireBlockTests.Stand();
    ItemStack bar = Stock(rig, "iiex:stock-a", Bar);
    ItemStack across = Stock(
      rig,
      "iiex:stock-b",
      new WorkPiece(Tests.Stock.Pile4, 1.5f, 0f, "grooved")
    );

    rig.Fire.ToggleEast();
    Assert.Equal(
      Refusal.WestLeafShut,
      rig.Fire.TryLay(new DummySlot(bar), 0f, 10f)
    );
    rig.Fire.ToggleEast();
    rig.Fire.ToggleWest();
    Assert.Equal(Refusal.None, rig.Fire.TryLay(new DummySlot(bar), 0f, 10f));
    Assert.Equal(
      Refusal.EastLeafShut,
      rig.Fire.TryLay(new DummySlot(across), 0f, 25f)
    );
    rig.Fire.ToggleWest();
    Assert.Equal(
      Refusal.BothLeavesShut,
      rig.Fire.TryLay(new DummySlot(across), 0f, 25f)
    );
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    Assert.Equal(Refusal.None, rig.Fire.TryLay(new DummySlot(across), 0f, 25f));
    Assert.Equal(
      bar.Collectible.Code,
      rig.Fire.StockIn(Place.LongBack)!.Collectible.Code
    );
  }

  // Fails when an empty hand takes at a fixed point: the east pile stays and the west one comes out.
  [Fact]
  public void Empty_hand_takes_the_piece_under_the_cursor() {
    var rig = TwoPiles(out ItemStack west, out ItemStack east);

    Assert.True(Mouth(rig, null, EastFront));
    Assert.True(InHotbar(rig, east));
    Assert.Null(rig.Fire.StockIn(Place.EastBack));
    Assert.Equal(
      west.Collectible.Code,
      rig.Fire.StockIn(Place.WestBack)!.Collectible.Code
    );

    Assert.True(Mouth(rig, null, WestBack));
    Assert.Equal(
      west.Collectible.Code,
      rig.Fire.StockIn(Place.WestBack)!.Collectible.Code
    );
    Assert.Equal(["iiex-hollowfire-westleafshut"], Errors(rig));
  }

  private static HollowFireBlockTests.Rig TwoPiles(
    out ItemStack west,
    out ItemStack east
  ) {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    west = Stock(rig, "iiex:stock-a", Bloom);
    east = Stock(rig, "iiex:stock-b", Bloom);
    Assert.Equal(Refusal.None, rig.Fire.TryLay(new DummySlot(west), 0f, 10f));
    Assert.Equal(Refusal.None, rig.Fire.TryLay(new DummySlot(east), 20f, 10f));
    rig.Fire.ToggleWest();
    return rig;
  }

  // Fails when a non-stock item is let through unnamed: nothing is sent to the player.
  [Fact]
  public void An_item_that_is_not_stock_is_refused_by_name() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();

    Assert.True(
      Mouth(
        rig,
        new ItemStack(rig.World.RegisterItem("game:stick"), 1),
        WestBack
      )
    );
    Assert.Equal(["iiex-hollowfire-notstock"], Errors(rig));
  }

  // Fails when the plate place takes a different item on the first: a second plate of another item is laid.
  [Fact]
  public void A_second_plate_of_another_item_is_mixed() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();

    Assert.True(Mouth(rig, Stock(rig, "iiex:stock-a", Plate), WestBack));
    Assert.NotNull(rig.Fire.StockIn(Place.Plate));
    Assert.True(Mouth(rig, Stock(rig, "iiex:stock-b", Plate), WestBack));
    Assert.Equal(["iiex-hollowfire-mixedpile"], Errors(rig));
  }

  // Fails when a feedstock is laid as it is: the rod stays a rod and the fire cannot soak it as stock.
  [Fact]
  public void A_rod_enters_as_stock() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.World.RegisterItem("iiex:stock-pile2", 1500f).Attributes =
      new JsonObject(JToken.Parse("{ \"stockForm\": \"pile2\" }"));
    var rod = new ItemStack(rig.World.RegisterItem("game:rod-iron", 1500f), 1);

    Assert.True(Mouth(rig, rod, WestBack));

    ItemStack laid = rig.Fire.StockIn(Place.WestBack)!;
    Assert.Equal("iiex:stock-pile2", laid.Collectible.Code.ToString());
    Assert.NotNull(WorkPiece.FromStack(laid));
  }

  // Fails when both leaves are required: coke is refused past one lifted leaf.
  [Fact]
  public void Coke_goes_in_past_either_leaf() {
    var rig = HollowFireBlockTests.Stand();
    var heap = new DummySlot(Coke(rig, 3));

    Assert.Equal(Refusal.DoorShut, rig.Fire.TryAddFuel(heap));
    Assert.Equal(0f, rig.Fire.Coke);
    rig.Fire.ToggleWest();
    Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(2f, rig.Fire.Coke);
    Assert.Equal(1, heap.StackSize);
  }

  // Fails when the heap's cap is 9: the ninth coke goes in.
  [Fact]
  public void Coke_full_at_8() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    var heap = new DummySlot(Coke(rig, 9));

    for (int i = 0; i < 8; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.CokeFull, rig.Fire.TryAddFuel(heap));
    Assert.Equal(8f, rig.Fire.Coke);
    Assert.Equal(1, heap.StackSize);
  }

  // Fails when a leaf dropped under the held torch is not told (mutant: Say behind secondsIgniting <= 0 in
  // OnTryIgniteBlock), told at every step (mutant: FlameRefusal.Mark answers true) or the torch is spent.
  [Fact]
  public void A_leaf_dropped_under_the_held_torch_is_told_once_and_the_torch_kept() {
    var rig = HollowFireBlockTests.Stand();
    ItemStack torch = BlowInRig.LitTorch(rig.World);
    rig.Player.ActiveSlot.Itemstack = torch;
    Aim(rig, "fuel");
    rig.Fire.ToggleWest();
    Assert.Equal(
      EnumIgniteState.Ignitable,
      rig.Block.OnTryIgniteBlock(
        rig.Player.Entity,
        HollowFireBlockTests.Origin,
        0f
      )
    );

    rig.Fire.ToggleWest();
    foreach (float seconds in new[] { 1f, 1.5f, 2f })
      Assert.Equal(
        EnumIgniteState.NotIgnitablePreventDefault,
        rig.Block.OnTryIgniteBlock(
          rig.Player.Entity,
          HollowFireBlockTests.Origin,
          seconds
        )
      );

    Assert.Equal(["iiex-hollowfire-doorshut"], Errors(rig));
    Assert.Same(torch, rig.Player.ActiveSlot.Itemstack);
  }

  // Fails when the nocoke check is removed: a flame lights an empty heap. Fails when the hold is under vanilla's
  // firepit 3 s (mutant: IgniteHoldSeconds 1.5): 2.9 s answers IgniteNow.
  [Fact]
  public void Lit_only_on_coke() {
    var rig = HollowFireBlockTests.Stand();
    EntityAgent flame = rig.Player.Entity;
    var handling = EnumHandling.PassThrough;
    Aim(rig, "fuel");

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      rig.Block.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 2f)
    );

    rig.Fire.ToggleWest();
    Assert.Equal(
      EnumIgniteState.Ignitable,
      rig.Block.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 2.9f)
    );
    Assert.Equal(
      EnumIgniteState.IgniteNow,
      rig.Block.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 3f)
    );
    rig.Block.OnTryIgniteBlockOver(
      flame,
      HollowFireBlockTests.Origin,
      3f,
      ref handling
    );
    Assert.False(rig.Fire.Lit);
    Assert.Equal(
      ["iiex-hollowfire-doorshut", "iiex-hollowfire-nocoke"],
      Errors(rig)
    );

    Assert.Equal(
      Refusal.None,
      rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)))
    );
    rig.Block.OnTryIgniteBlockOver(
      flame,
      HollowFireBlockTests.Origin,
      2.9f,
      ref handling
    );
    Assert.False(rig.Fire.Lit);
    rig.Block.OnTryIgniteBlockOver(
      flame,
      HollowFireBlockTests.Origin,
      3f,
      ref handling
    );
    Assert.True(rig.Fire.Lit);
    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      rig.Block.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 2f)
    );
  }

  // Fails when an empty hand on an empty fire is refused: a leaf-shut error is sent for nothing.
  [Fact]
  public void Empty_hand_on_an_empty_fire_does_nothing() {
    var rig = HollowFireBlockTests.Stand();

    Assert.True(Mouth(rig, null, WestBack));
    Assert.Empty(Errors(rig));
  }

  // Fails when the piece is not dropped at the fire: a hand that cannot take it loses it.
  [Fact]
  public void A_piece_the_hand_cannot_take_drops_at_the_fire() {
    var rig = TwoPiles(out ItemStack west, out _);
    rig.Fire.ToggleWest();
    rig.Player.Player.InventoryManager.TryGiveItemstack(
        Arg.Any<ItemStack>(),
        Arg.Any<bool>()
      )
      .Returns(false);

    Assert.True(Mouth(rig, null, WestBack));

    Assert.Null(rig.Fire.StockIn(Place.WestBack));
    Assert.Contains(
      rig.World.Spawns,
      s => s.Stack.Collectible.Code == west.Collectible.Code
    );
  }

  // Fails when the fuel route is sent back to the mouth: a click on the heap's box adds nothing.
  [Fact]
  public void Coke_on_the_coke_heap_adds_one_to_the_bed() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack coke = Coke(rig, 3);

    Assert.True(Fuel(rig, coke));

    Assert.Equal(1f, rig.Fire.Coke);
    Assert.Equal(2, coke.StackSize);
    Assert.Empty(Errors(rig));
  }

  // Fails when the mouth takes coke again: the bed gains one, or the refusal is not sent.
  [Fact]
  public void Coke_on_the_mouth_does_nothing() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack coke = Coke(rig, 3);

    Assert.True(Mouth(rig, coke, WestBack));

    Assert.Equal(0f, rig.Fire.Coke);
    Assert.Equal(3, coke.StackSize);
    Assert.Equal(["iiex-hollowfire-notstock"], Errors(rig));
  }

  // Fails when the heap takes a piece of stock: a bar on the heap is laid, or refused with anything but the
  // firebox's not-fuel error.
  [Fact]
  public void A_piece_on_the_coke_heap_does_nothing() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();

    Assert.True(Fuel(rig, Stock(rig, "iiex:stock-a", Bloom)));

    Assert.Null(rig.Fire.StockIn(Place.WestBack));
    Assert.Equal(["iiex-firebox-notfuel"], Errors(rig));
  }

  // Fails when a flame on the heap is taken as a click: the firestarter is not left to the flame.
  [Fact]
  public void A_firestarter_on_the_coke_heap_is_left_to_the_flame() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();

    Assert.False(
      Fuel(rig, new ItemStack(rig.World.RegisterItem("game:firestarter"), 1))
    );
    Assert.Empty(Errors(rig));
  }

  // Fails when a flame lights the coke from any box but the heap's: the leaf, the valve, the mouth or no aim answers
  // as the heap does.
  [Fact]
  public void A_flame_lights_at_the_coke_heap_only() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    EntityAgent flame = rig.Player.Entity;

    foreach (string? box in new string?[] { null, "mouth", "doorW", "cock" }) {
      Aim(rig, box);
      Assert.Equal(
        EnumIgniteState.NotIgnitablePreventDefault,
        rig.Block.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 3f)
      );
    }

    Aim(rig, "fuel");
    Assert.Equal(
      EnumIgniteState.IgniteNow,
      rig.Block.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 3f)
    );
  }

  // Fails when the aim is read from the looked-at selection alone: a hold begun on the heap stops lighting once the
  // look drifts, and one begun off it lights once the look drifts on. Reached through the block's IIgnitable.
  [Fact]
  public void The_hold_started_on_the_heap_keeps_the_light() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    EntityAgent flame = rig.Player.Entity;
    IIgnitable? found = rig.Block.GetInterface<IIgnitable>(
      rig.World.World,
      HollowFireBlockTests.Origin
    );
    Assert.NotNull(found);
    IIgnitable ignitable = found!;

    rig.Player.Entity.Controls.HandUse = EnumHandInteract.BlockInteract;
    rig.Player.Entity.Controls.HandUsingBlockSel = new BlockSelection {
      Position = HollowFireBlockTests.Origin.Copy(),
      SelectionBoxId = "fuel",
    };
    foreach (string? box in new string?[] { null, "mouth" }) {
      Aim(rig, box);
      Assert.Equal(
        EnumIgniteState.IgniteNow,
        ignitable.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 3f)
      );
    }

    rig.Player.Entity.Controls.HandUsingBlockSel = new BlockSelection {
      Position = HollowFireBlockTests.Origin.Copy(),
      SelectionBoxId = "mouth",
    };
    Aim(rig, "fuel");
    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      ignitable.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 3f)
    );
  }

  // Fails when a stored selection is read while the hand is not in a block interaction: a stale mouth latch answers
  // for the heap the player now aims at.
  [Fact]
  public void A_stale_latch_outside_a_block_interaction_does_not_decide_the_aim() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    EntityAgent flame = rig.Player.Entity;

    rig.Player.Entity.Controls.HandUse = EnumHandInteract.HeldItemInteract;
    rig.Player.Entity.Controls.HandUsingBlockSel = new BlockSelection {
      Position = HollowFireBlockTests.Origin.Copy(),
      SelectionBoxId = "mouth",
    };
    Aim(rig, "fuel");
    Assert.Equal(
      EnumIgniteState.IgniteNow,
      rig.Block.OnTryIgniteBlock(flame, HollowFireBlockTests.Origin, 3f)
    );
  }

  // Fails when a firestarter is not left to the flame: the click is taken and refused as not stock.
  [Fact]
  public void A_firestarter_at_the_mouth_is_left_to_the_flame() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();

    Assert.False(
      Mouth(
        rig,
        new ItemStack(rig.World.RegisterItem("game:firestarter"), 1),
        WestBack
      )
    );
    Assert.Empty(Errors(rig));
  }

  // Fails when the client takes a flame at the mouth that the server leaves to the flame (mutant: Mouth answers the
  // client before it looks for a lighter).
  [Fact]
  public void The_client_leaves_a_flame_at_the_mouth_to_the_flame() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack flame = new(rig.World.RegisterItem("game:firestarter"), 1);
    ItemStack coke = Coke(rig, 3);
    rig.World.World.Side.Returns(EnumAppSide.Client);

    Assert.False(Mouth(rig, flame, WestBack));
    Assert.True(Mouth(rig, coke, WestBack));
    Assert.True(Mouth(rig, null, WestBack));
  }

  // Fails when the client takes a flame on the heap that the server leaves to the flame (mutant: Fuel answers the
  // client before it looks for a lighter).
  [Fact]
  public void The_client_leaves_a_flame_on_the_coke_heap_to_the_flame() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack flame = new(rig.World.RegisterItem("game:firestarter"), 1);
    ItemStack coke = Coke(rig, 3);
    ItemStack stock = Stock(rig, "iiex:stock-a", Bloom);
    rig.World.World.Side.Returns(EnumAppSide.Client);

    Assert.False(Fuel(rig, flame));
    Assert.True(Fuel(rig, coke));
    Assert.True(Fuel(rig, stock));
    Assert.True(Fuel(rig, null));
  }

  // Fails when the light ignores a shut leaf: the coke lights behind both.
  [Fact]
  public void Light_needs_a_lifted_leaf() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    Assert.Equal(
      Refusal.None,
      rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)))
    );
    rig.Fire.ToggleWest();

    Assert.Equal(Refusal.DoorShut, rig.Fire.TryLight());
    Assert.False(rig.Fire.Lit);
  }

  // Fails when a cold fire lights a torch: the unlit fire answers Ignitable.
  [Fact]
  public void A_lit_fire_lights_a_torch() {
    var rig = HollowFireBlockTests.Stand();
    EntityAgent flame = rig.Player.Entity;
    ItemSlot torch = new DummySlot();
    Assert.Equal(
      EnumIgniteState.NotIgnitable,
      rig.Block.OnTryIgniteStack(flame, HollowFireBlockTests.Origin, torch, 3f)
    );

    Charge(rig, Place.WestBack, Bloom);

    Assert.Equal(
      EnumIgniteState.Ignitable,
      rig.Block.OnTryIgniteStack(flame, HollowFireBlockTests.Origin, torch, 1f)
    );
    Assert.Equal(
      EnumIgniteState.IgniteNow,
      rig.Block.OnTryIgniteStack(
        flame,
        HollowFireBlockTests.Origin,
        torch,
        2.5f
      )
    );
  }

  private static void Seat(
    HollowFireBlockTests.Rig rig,
    BlockPos at,
    string side = "west"
  ) =>
    rig.World.Place(
      at,
      TestBlocks.Configure(
        new Block(),
        "game:bellows-" + side,
        3000,
        ("side", side)
      )
    );

  private static readonly BlockPos Inner = HollowFireBlockTests.Origin.AddCopy(
    1,
    0,
    1
  );

  private static readonly BlockPos Seated = HollowFireBlockTests.Origin.AddCopy(
    2,
    0,
    1
  );

  private static void Stroke(
    HollowFireBlockTests.Rig rig,
    BlockPos at,
    BlockFacing direction
  ) =>
    rig
      .World.Accessor.GetBlock(at)
      .GetInterface<IBellowsAirReceiver>(rig.World.World, at)!
      .BlowAirInto(rig.World.World, at, 0.2f, direction);

  // Fails when a stroke adds 0.1: the blast reads 0.1 and 0.2.
  [Fact]
  public void Bellows_stroke_adds_0_2() {
    var rig = HollowFireBlockTests.Stand();
    Seat(rig, Seated);

    Stroke(rig, Inner, BlockFacing.WEST);
    Assert.Equal(0.2f, rig.Fire.Stroke, 4);
    Assert.Equal(0.2f, rig.Fire.Blast, 4);
    Stroke(rig, Inner, BlockFacing.WEST);
    Assert.Equal(0.4f, rig.Fire.Stroke, 4);
  }

  // Fails when the seat check is removed: each of the three strokes is taken.
  [Fact]
  public void Bellows_off_its_seat_blows_nothing() {
    var rig = HollowFireBlockTests.Stand();

    // Nothing stands at the seat.
    Stroke(rig, Inner, BlockFacing.WEST);
    Assert.Equal(0f, rig.Fire.Stroke);

    Seat(rig, Seated);
    // A bellows at the seat blowing the wrong way.
    Stroke(rig, Inner, BlockFacing.EAST);
    Assert.Equal(0f, rig.Fire.Stroke);
    // A bellows at the seat blowing into a cell that is not the seat's.
    Stroke(rig, HollowFireBlockTests.Origin.AddCopy(0, 0, 1), BlockFacing.WEST);
    Assert.Equal(0f, rig.Fire.Stroke);

    Stroke(rig, Inner, BlockFacing.WEST);
    Assert.Equal(0.2f, rig.Fire.Stroke, 4);
  }

  // Fails when the valve gates the stroke: a shut valve takes none of it.
  [Fact]
  public void Bellows_blows_with_the_cock_shut() {
    var rig = HollowFireBlockTests.Stand();
    Seat(rig, Seated);
    Assert.False(rig.Fire.CockOpen);

    Stroke(rig, Inner, BlockFacing.WEST);

    Assert.Equal(0.2f, rig.Fire.Blast, 4);
  }

  // Fails when A/V is ignored: the 2 x 2 piece takes 0.47 h, not 0.237 h, to reach rolling heat.
  [Fact]
  public void Soak_bloom_28s_at_full_blast() {
    double law =
      Math.Log(
        (FireTempC(MaxBlast, false) - 20f)
          / (FireTempC(MaxBlast, false) - IiexValues.RollingTempC)
      ) / (IiexValues.ReheatRateKPerHour * RollingPass.AreaOverVolume(2f, 2f));
    Assert.InRange(law * 120.0, 28.0, 29.0);

    var over = HollowFireBlockTests.Stand();
    Charge(over, Place.WestBack, Bloom);
    Pass(over, law * 1.05);
    Assert.True(TempOf(over, Place.WestBack) >= IiexValues.RollingTempC);

    var under = HollowFireBlockTests.Stand();
    Charge(under, Place.WestBack, Bloom);
    Pass(under, law * 0.95);
    Assert.True(TempOf(under, Place.WestBack) < IiexValues.RollingTempC);
  }

  // Fails when the tick counts its own real seconds: a frame's 16 ms leaves the piece cold after 0.3 game hours.
  [Fact]
  public void Soak_counts_calendar_hours() {
    var rig = HollowFireBlockTests.Stand();
    Charge(rig, Place.WestBack, Bloom);

    for (int i = 0; i < 72; i++) {
      rig.World.AdvanceDays(0.3 / 72 / 24.0);
      ReflectionHelpers.Invoke(rig.Fire, "OnServerTick", 0.016f);
    }

    Assert.True(TempOf(rig, Place.WestBack) >= IiexValues.RollingTempC);
  }

  // Fails when a span of many ticks burns at the saved main blast: the hour burns at full blast, not at none.
  [Fact]
  public void A_reload_span_burns_at_no_main_blast() {
    var rig = HollowFireBlockTests.Stand();
    Pass(rig, 0);
    rig.Fire.ToggleWest();
    var heap = new DummySlot(Coke(rig, CokeCapacity));
    for (int i = 0; i < CokeCapacity; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    rig.Fire.MainBlast = MaxBlast;

    rig.World.AdvanceDays(1.0 / 24.0);
    ReflectionHelpers.Invoke(rig.Fire, "OnServerTick", 0.5f);

    Assert.Equal(0f, rig.Fire.MainBlast);
    Assert.Equal(
      CokeCapacity - CokeBurnPerHour(0f, false),
      rig.Fire.Coke,
      0.01f
    );
  }

  // Fails when a tongue is spawned at its old large size (mutant: PlumeQuads.Cap dropped from the tongue spawn in
  // BlockEntityHollowFire.Spawn) or the smoke is (mutant: the Cap dropped from Smoke).
  [Fact]
  public void A_blown_fires_tongues_and_smoke_are_small_quads() {
    var rig = HollowFireBlockTests.Stand();
    Pass(rig, 0);
    rig.Fire.ToggleWest();
    var heap = new DummySlot(Coke(rig, CokeCapacity));
    for (int i = 0; i < CokeCapacity; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    rig.Fire.MainBlast = MaxBlast;

    rig.World.World.ClearReceivedCalls();
    ReflectionHelpers.Invoke(rig.Fire, "EmitPuffs");

    var spawned = rig
      .World.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<SimpleParticleProperties>()
      .ToList();
    var tongues = spawned.Where(p => p.Color == ExParticles.GlowSpark).ToList();
    var smoke = spawned.Where(p => p.Color == ExParticles.CoalSmoke).ToList();
    Assert.NotEmpty(tongues);
    Assert.NotEmpty(smoke);
    Assert.All(
      tongues,
      p => Assert.True(p.MaxSize <= ExParticles.MaxPlumeQuadSize)
    );
    Assert.All(
      smoke,
      p => Assert.True(p.MaxSize <= ExParticles.MaxPlumeQuadSize)
    );
  }

  // Fails when the puffs ignore the blast (mutant: Air held at 0): a blown fire throws the forge's sparks, not the still pile's.
  [Fact]
  public void A_blown_fire_throws_more_sparks_than_a_still_one() {
    var rig = HollowFireBlockTests.Stand();
    Pass(rig, 0);
    rig.Fire.ToggleWest();
    var heap = new DummySlot(Coke(rig, CokeCapacity));
    for (int i = 0; i < CokeCapacity; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());

    float still = SparkQuantity(rig, 0f);
    float blown = SparkQuantity(rig, MaxBlast);

    Assert.Equal(1f, rig.Fire.Air, 3);
    Assert.True(blown > still, $"{blown} vs {still}");
  }

  private static float SparkQuantity(HollowFireBlockTests.Rig rig, float blast) {
    rig.Fire.MainBlast = blast;
    rig.World.World.ClearReceivedCalls();
    ReflectionHelpers.Invoke(rig.Fire, "EmitPuffs");
    return rig
      .World.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<SimpleParticleProperties>()
      .Where(p => p.Color == ExParticles.Ember)
      .Sum(p => p.MinQuantity + p.AddQuantity);
  }

  private static HollowFireBlockTests.Rig LitBlown(bool west, bool east) {
    var rig = HollowFireBlockTests.Stand();
    Pass(rig, 0);
    rig.Fire.ToggleWest();
    var heap = new DummySlot(Coke(rig, CokeCapacity));
    for (int i = 0; i < CokeCapacity; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    if (!west)
      rig.Fire.ToggleWest();
    if (east)
      rig.Fire.ToggleEast();
    rig.Fire.MainBlast = MaxBlast;
    return rig;
  }

  internal static System.Collections.Generic.List<SimpleParticleProperties> Puffed(
    HollowFireBlockTests.Rig rig
  ) {
    rig.World.World.ClearReceivedCalls();
    ReflectionHelpers.Invoke(rig.Fire, "EmitPuffs");
    return rig
      .World.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<SimpleParticleProperties>()
      .ToList();
  }

  // Fails when the small sparks come back at every anchor (mutant: FireSparks called in Spawn), or when leaves shut still throw them.
  [Fact]
  public void Small_sparks_rise_once_over_the_fuel_surface_and_only_at_a_lifted_leaf() {
    var shut = Puffed(LitBlown(false, false));
    Assert.DoesNotContain(shut, p => p.Color == ExParticles.Ember);

    var rig = LitBlown(true, true);
    var sparks = Puffed(rig).Where(p => p.Color == ExParticles.Ember).ToList();

    SimpleParticleProperties one = Assert.Single(sparks);
    Vec3d low = HollowFireMesh.WorldAt(
      rig.Fire.Pos,
      HollowFireMesh.SparkLow,
      0
    );
    Vec3d high = HollowFireMesh.WorldAt(
      rig.Fire.Pos,
      HollowFireMesh.SparkHigh,
      0
    );
    Assert.Equal(low.Y, one.MinPos.Y, 3);
    Assert.Equal(high.Y, one.MinPos.Y + one.AddPos.Y, 3);
    Assert.Equal(Math.Min(low.X, high.X), one.MinPos.X, 3);
  }

  // Fails when the burst starts at the leaf's face again (mutant: the door Puff's At is FlameWest) or ignores its opening
  // (mutant: Vel(out0 ...) in the door burst).
  [Fact]
  public void A_lifted_leafs_flame_starts_over_the_fire_and_travels_to_its_opening() {
    var rig = LitBlown(true, false);

    var tongues = Puffed(rig)
      .Where(p => p.Color == ExParticles.GlowSpark)
      .ToList();

    SimpleParticleProperties burst = tongues.First(p => p.MinVelocity.X < 0f);
    Vec3d centre = HollowFireMesh.WorldAt(
      rig.Fire.Pos,
      HollowFireMesh.FireCentre,
      0
    );
    Assert.InRange(burst.MinPos.X, centre.X - 0.3, centre.X + 0.3);
    Assert.InRange(burst.MinPos.Z, centre.Z - 0.3, centre.Z + 0.3);
    Assert.True(burst.MinVelocity.Z > 0f, "toward the face");
    Assert.True(burst.MinVelocity.X < 0f, "toward the west leaf");
  }

  // Fails when a plume quad collides with terrain (mutant: WithTerrainCollision dropped from PlumeQuads.Spawn or from Smoke).
  [Fact]
  public void The_flame_and_smoke_quads_pass_through_terrain() {
    var puffs = Puffed(LitBlown(true, false));

    var quads = puffs
      .Where(p =>
        p.Color is var c
        && (c == ExParticles.GlowSpark || c == ExParticles.CoalSmoke)
      )
      .ToList();
    Assert.Contains(quads, p => p.Color == ExParticles.GlowSpark);
    Assert.Contains(quads, p => p.Color == ExParticles.CoalSmoke);
    Assert.All(quads, p => Assert.False(p.WithTerrainCollision));
  }

  // Fails when the main's blast is left out of the tree: the client reads 0 where the server has it.
  [Fact]
  public void Main_blast_reaches_the_client() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.MainBlast = 0.4f;
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);

    var client = new BlockEntityHollowFire {
      Pos = new BlockPos(0, 0, 0),
      Block = rig.Block,
    };
    rig.World.Attach(client);
    client.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(0.4f, client.MainBlast, 3);
    Assert.Equal(0.4f, client.Blast, 3);
  }

  // Fails when a change of the main's blast does not mark the entity dirty: the client is never sent it.
  [Fact]
  public void A_change_of_main_blast_marks_the_entity_dirty() {
    var rig = HollowFireBlockTests.Stand();
    rig.World.Accessor.ClearReceivedCalls();

    rig.Fire.MainBlast = 0.4f;
    rig.World.Accessor.Received(1).MarkBlockEntityDirty(rig.Fire.Pos);

    rig.Fire.MainBlast = 0.4f;
    rig.World.Accessor.Received(1).MarkBlockEntityDirty(rig.Fire.Pos);
  }

  // Fails when the lit check is removed: coke in the heap soaks the piece and burns.
  [Fact]
  public void Unlit_fire_soaks_nothing() {
    var rig = HollowFireBlockTests.Stand();
    Pass(rig, 0);
    rig.Fire.ToggleWest();
    Assert.Equal(
      Refusal.None,
      rig.Fire.TryLay(new DummySlot(Stock(rig, "iiex:stock-a", Bloom)), 0f, 10f)
    );
    Assert.Equal(
      Refusal.None,
      rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)))
    );
    rig.Fire.MainBlast = MaxBlast;

    Pass(rig, 1.0);

    Assert.True(TempOf(rig, Place.WestBack) < 21f);
    Assert.Equal(1f, rig.Fire.Coke);
  }

  // Fails when SoakFactor is not applied: the lifted leaf soaks at full rate and the bloom is hot at 0.25 h.
  [Fact]
  public void Lifted_leaf_soaks_at_half() {
    double law =
      Math.Log(
        (FireTempC(MaxBlast, false) - 20f)
          / (FireTempC(MaxBlast, false) - IiexValues.RollingTempC)
      ) / (IiexValues.ReheatRateKPerHour * RollingPass.AreaOverVolume(2f, 2f));

    HollowFireBlockTests.Rig Lifted(double hours) {
      var rig = HollowFireBlockTests.Stand();
      Charge(rig, Place.WestBack, Bloom);
      rig.Fire.ToggleWest();
      Pass(rig, hours);
      return rig;
    }

    Assert.True(
      TempOf(Lifted(law * 1.05), Place.WestBack) < IiexValues.RollingTempC
    );
    Assert.True(
      TempOf(Lifted(law * 2.1), Place.WestBack) >= IiexValues.RollingTempC
    );
  }

  // Fails when the fire is not put out at no coke: it stays lit with an empty heap.
  [Fact]
  public void Coke_runs_out_mid_soak() {
    var rig = HollowFireBlockTests.Stand();
    Charge(rig, Place.WestBack, Bloom, coke: 1, blast: 0f);
    rig.Fire.ToggleEast();

    Pass(rig, 2.05);

    Assert.False(rig.Fire.Lit);
    Assert.Equal(0f, rig.Fire.Coke);
    Assert.True(TempOf(rig, Place.WestBack) > 700f);
  }

  // Fails when the stroke is not stepped down: a long span burns the coke at the full stroke's rate.
  [Fact]
  public void A_stroke_dies_away_over_the_span() {
    var rig = HollowFireBlockTests.Stand();
    Seat(rig, Seated);
    Charge(rig, Place.WestBack, Bloom, coke: 4, blast: 0f);
    rig.Fire.ToggleEast();
    for (int i = 0; i < 3; i++)
      Stroke(rig, Inner, BlockFacing.WEST);

    Pass(rig, 1.0);

    Assert.Equal(0f, rig.Fire.Stroke);
    Assert.InRange(rig.Fire.Coke, 3.4f, 3.6f);
  }

  // Fails when the way back is skipped on the take: a rod laid as a rod comes out as the stock item.
  [Fact]
  public void An_unrolled_rod_is_taken_as_the_rod_it_was_laid_as() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.World.RegisterItem("iiex:stock-pile2", 1500f).Attributes =
      new JsonObject(JToken.Parse("{ \"stockForm\": \"pile2\" }"));
    Item rodItem = rig.World.RegisterItem("game:rod-iron", 1500f);
    var rod = new ItemStack(rodItem, 1);
    rodItem.SetTemperature(rig.World.World, rod, 800f);
    Assert.True(Mouth(rig, rod, WestBack));
    Assert.Equal(
      "iiex:stock-pile2",
      rig.Fire.StockIn(Place.WestBack)!.Collectible.Code.ToString()
    );

    Assert.Equal(
      Refusal.None,
      rig.Fire.TryTake(WestBack.X, WestBack.Z, out ItemStack? taken)
    );

    Assert.Same(rodItem, taken!.Collectible);
    Assert.Equal(
      800f,
      taken.Collectible.GetTemperature(rig.World.World, taken),
      0
    );
  }

  // Fails when the way back is skipped on the drop: a rod laid and never rolled falls as the rod, not as the stock item.
  [Fact]
  public void Breaking_drops_an_unrolled_rod_as_the_rod() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.World.RegisterItem("iiex:stock-pile2", 1500f).Attributes =
      new JsonObject(JToken.Parse("{ \"stockForm\": \"pile2\" }"));
    Item rodItem = rig.World.RegisterItem("game:rod-iron", 1500f);
    Assert.True(Mouth(rig, new ItemStack(rodItem, 1), WestBack));
    foreach (string code in HollowFireBuildTests.PaidCodes())
      _ =
        rig.World.GetItem(new AssetLocation(code))
        ?? rig.World.RegisterItem(code);

    rig.Fire.OnBlockBroken();

    Assert.DoesNotContain(
      rig.World.Spawns,
      s => s.Stack.Collectible.Code.ToString() == "iiex:stock-pile2"
    );
  }

  // Fails when the coke is not dropped: only the piece comes out.
  [Fact]
  public void Breaking_drops_pieces_and_coke() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack piece = Stock(rig, "iiex:stock-a", Bloom, 700f);
    Assert.Equal(Refusal.None, rig.Fire.TryLay(new DummySlot(piece), 0f, 10f));
    var heap = new DummySlot(Coke(rig, 3));
    for (int i = 0; i < 3; i++)
      rig.Fire.TryAddFuel(heap);
    foreach (string code in HollowFireBuildTests.PaidCodes())
      _ =
        rig.World.GetItem(new AssetLocation(code))
        ?? rig.World.RegisterItem(code);

    rig.Fire.OnBlockBroken();

    Assert.Contains(
      rig.World.Spawns,
      s => s.Stack.Collectible.Code == piece.Collectible.Code
    );
    Assert.Equal(
      3,
      rig.World.Spawns.Single(s =>
        s.Stack.Collectible.Code.Path == "coke"
      ).Stack.StackSize
    );
    Assert.Equal(
      700f,
      piece.Collectible.GetTemperature(rig.World.World, piece),
      0
    );
  }

  // Fails when the coke key loses its [Persist]: a reloaded fire has an empty heap.
  [Fact]
  public void Fire_state_persists() {
    var rig = HollowFireBlockTests.Stand();
    Charge(rig, Place.WestBack, Bloom, coke: 5, blast: 0f);
    rig.Fire.ToggleEast();
    Assert.Equal(
      Refusal.None,
      rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)))
    );
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);

    var loaded = new BlockEntityHollowFire {
      Pos = HollowFireBlockTests.Origin,
      Block = rig.Block,
    };
    rig.World.Attach(loaded);
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(6f, loaded.Coke);
    Assert.True(loaded.Lit);
    Assert.NotNull(loaded.StockIn(Place.WestBack));
  }

  // Fails when the info drops the piece lines or the lit line.
  [Fact]
  public void Info_names_the_fire_and_its_pieces() {
    var rig = HollowFireBlockTests.Stand();
    Charge(rig, Place.WestBack, Bloom, coke: 2, blast: 0f);
    var info = new StringBuilder();

    rig.Fire.GetBlockInfo(rig.Player.Player, info);

    string text = info.ToString();
    Assert.Contains("hollowfire-lit", text);
    Assert.Contains("hollowfire-source-none", text);
    Assert.Contains("hollowfire-piece", text);
  }

  // Fails when the lit line shows the blast raw instead of as a percent of full blast.
  [Theory]
  [InlineData(0.5f, 50)]
  [InlineData(1f, 100)]
  public void The_lit_line_gives_the_blast_as_a_percent_of_full(
    float share,
    int percent
  ) {
    var rig = HollowFireBlockTests.Stand();
    Charge(rig, Place.WestBack, Bloom, coke: 2, blast: share * MaxBlast);
    TestLang.Service.ClearReceivedCalls();

    rig.Fire.GetBlockInfo(rig.Player.Player, new StringBuilder());

    TestLang
      .Service.Received()
      .Get(
        "iiex:hollowfire-lit",
        Arg.Is<object[]>(a => a.Length == 5 && (int)a[1] == percent)
      );
  }

  // Fails when a piece at rolling heat gets a line of its own, or the fire lists the stock it takes.
  [Fact]
  public void A_hot_piece_reads_as_any_piece_and_no_line_lists_what_the_fire_takes() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    Assert.Equal(
      Refusal.None,
      rig.Fire.TryLay(
        new DummySlot(Stock(rig, "iiex:stock-hot", Bloom, tempC: 1000f)),
        0f,
        10f
      )
    );
    TestLang.Service.ClearReceivedCalls();

    rig.Fire.GetBlockInfo(rig.Player.Player, new StringBuilder());

    TestLang
      .Service.Received(1)
      .Get("iiex:hollowfire-piece", Arg.Any<object[]>());
    foreach (
      string key in new[] { "hollowfire-piece-ready", "hollowfire-takes" }
    )
      TestLang.Service.DidNotReceive().Get("iiex:" + key, Arg.Any<object[]>());
  }

  private static bool LayLine(HollowFireBlockTests.Rig rig, WorkPiece? held) {
    rig.Player.ActiveSlot.Itemstack = held is null
      ? null
      : Stock(rig, "iiex:stock-held", held);
    return HelpAt(rig, WestBack).Contains("iiex:blockhelp-hollowfire-lay");
  }

  private static void LayAll(
    HollowFireBlockTests.Rig rig,
    WorkPiece piece,
    params (float X, float Z)[] at
  ) {
    foreach ((float x, float z) in at)
      Assert.Equal(
        Refusal.None,
        rig.Fire.TryLay(new DummySlot(Stock(rig, "iiex:stock-a", piece)), x, z)
      );
  }

  // Fails when the lay line follows only the short places or ignores the held item: a bar needs a long place with
  // a seat clear of the stove pieces, a bloom a short place, and with nothing held any stove place with room.
  [Fact]
  public void The_lay_line_stands_only_while_a_free_place_takes_the_held_item() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleEast();
    Assert.True(LayLine(rig, Bloom));
    Assert.True(LayLine(rig, Bar));
    Assert.True(LayLine(rig, Plate));
    Assert.True(LayLine(rig, null));

    LayAll(rig, Bloom, (0f, 10f), (0f, 25f));
    Assert.True(LayLine(rig, Bloom));
    Assert.True(LayLine(rig, Bar));
    Assert.True(LayLine(rig, null));

    LayAll(rig, Bloom, (20f, 10f), (20f, 25f));
    Assert.False(LayLine(rig, Bloom));
    Assert.False(LayLine(rig, null));
    Assert.True(LayLine(rig, Bar));

    var bars = HollowFireBlockTests.Stand();
    bars.Fire.ToggleWest();
    bars.Fire.ToggleEast();
    LayAll(bars, Bar, (10f, 10f));
    Assert.True(LayLine(bars, Bloom));
    Assert.True(LayLine(bars, Bar));

    LayAll(bars, Bar, (10f, 25f));
    Assert.True(LayLine(bars, Bloom));
    Assert.False(LayLine(bars, Bar));
    Assert.True(LayLine(bars, null));
  }

  // Fails when a leaf and the valve share one answer: the west leaf reads as the valve.
  [Theory]
  [InlineData("doorW", "hollowfire-leaf-shut")]
  [InlineData("cock", "hollowfire-cock-shut")]
  public void Info_on_a_leaf_or_the_cock_says_open_or_shut(
    string box,
    string expected
  ) {
    var rig = HollowFireBlockTests.Stand();
    rig.Player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = HollowFireBlockTests.Origin.Copy(),
        SelectionBoxId = box,
      }
    );
    var info = new StringBuilder();

    rig.Fire.GetBlockInfo(rig.Player.Player, info);

    Assert.Contains(expected, info.ToString());
    Assert.DoesNotContain("hollowfire-unlit", info.ToString());
  }

  private static ItemStack Fuel(
    HollowFireBlockTests.Rig rig,
    string code,
    int count
  ) =>
    new(
      rig.World.GetItem(new AssetLocation(code))
        ?? rig.World.RegisterItem(code),
      count
    );

  // Fails when the fuel click takes coke only (mutant: the TakesAsFuel gate in BlockHollowFire.Fuel back to
  // `held != "game:coke"`): the coal stays in the hand and the heap stays empty.
  [Theory]
  [InlineData("game:ore-bituminouscoal")]
  [InlineData("game:ore-anthracite")]
  [InlineData("game:charcoal")]
  public void A_click_on_the_heap_takes_any_fuel_the_fireboxes_take_one_at_a_time(
    string code
  ) {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack held = Fuel(rig, code, 3);

    Assert.True(Fuel(rig, held));

    Assert.Equal(2, held.StackSize);
    Assert.Equal(1f, rig.Fire.Coke);
    Assert.Equal(code, rig.Fire.FuelCode);
    Assert.Empty(Errors(rig));
  }

  // Fails when a fuel the firebox refuses is taken or refused in silence (mutant: the refusal call in
  // BlockHollowFire.Fuel removed, or TakesAsFuel dropping its lignite rule).
  [Theory]
  [InlineData("game:ore-lignite", "iiex-firebox-refused")]
  [InlineData("game:stick", "iiex-firebox-notfuel")]
  public void An_item_the_fireboxes_refuse_gets_the_firebox_message(
    string code,
    string error
  ) {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack held = Fuel(rig, code, 3);

    Assert.True(Fuel(rig, held));

    Assert.Equal(3, held.StackSize);
    Assert.Equal(0f, rig.Fire.Coke);
    Assert.Equal([error], Errors(rig));
  }

  // Fails when a second kind is laid on the heap (mutant: the WrongFuel guard in TryAddFuel removed): the coal
  // takes the coke's place and the heap burns as one kind it is not.
  [Fact]
  public void The_heap_holds_one_kind_until_it_is_empty() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    ItemStack coal = Fuel(rig, "game:ore-bituminouscoal", 3);
    Assert.True(Fuel(rig, Coke(rig, 2)));

    Assert.True(Fuel(rig, coal));

    Assert.Equal(3, coal.StackSize);
    Assert.Equal(1f, rig.Fire.Coke);
    Assert.Equal("game:coke", rig.Fire.FuelCode);
    Assert.Equal(["iiex-hollowfire-wrongfuel"], Errors(rig));
  }

  // Fails when an emptied heap keeps refusing the other kind (mutant: the guard tests the kind without the
  // `Coke > 0` clause): coal after the last coke burned is refused.
  [Fact]
  public void An_empty_heap_takes_a_new_kind() {
    var rig = HollowFireBlockTests.Stand();
    Charge(rig, Place.WestBack, Bloom, coke: 1, blast: 0f);
    rig.Fire.ToggleWest();
    Pass(rig, 3.0);
    Assert.Equal(0f, rig.Fire.Coke);

    Assert.Equal(
      Refusal.None,
      rig.Fire.TryAddFuel(new DummySlot(Fuel(rig, "game:ore-anthracite", 1)))
    );

    Assert.Equal("game:ore-anthracite", rig.Fire.FuelCode);
  }

  private static BlockEntityHollowFire Burning(
    HollowFireBlockTests.Rig rig,
    string code,
    int count,
    float blast = 0f
  ) {
    Pass(rig, 0);
    rig.Fire.ToggleWest();
    var heap = new DummySlot(Fuel(rig, code, count));
    for (int i = 0; i < count; i++)
      Assert.Equal(Refusal.None, rig.Fire.TryAddFuel(heap));
    Assert.Equal(Refusal.None, rig.Fire.TryLight());
    rig.Fire.MainBlast = blast;
    return rig.Fire;
  }

  // Fails when the fire's heat ignores the fuel (mutant: BlockEntityHollowFire.FireC and Advance's soak use coke's
  // burn temperature): bituminous coal's 1200 C gives 800 x 1200 / 1340 C unblown.
  [Theory]
  [InlineData("game:coke", 1340f)]
  [InlineData("game:ore-bituminouscoal", 1200f)]
  [InlineData("game:charcoal", 1300f)]
  public void The_fires_heat_follows_the_fuels_burn_temperature(
    string code,
    float burnTempC
  ) {
    var rig = HollowFireBlockTests.Stand();
    BlockEntityHollowFire fire = Burning(rig, code, 4);

    Assert.Equal(800f * burnTempC / 1340f, fire.FireC, 1);
    Assert.Equal(
      800f * burnTempC / 1340f * (1f + MaxBlast),
      FireTempC(MaxBlast, false, burnTempC),
      1
    );
  }

  // Fails when a piece is soaked toward coke's heat whatever burns (mutant: Advance passes FireTempC(x) without the
  // fuel's burn temperature): a bloom behind a lifted leaf climbs to what coke gives, above bituminous coal's cap.
  [Fact]
  public void The_stock_soaks_toward_the_heat_of_the_fuel_burning() {
    float OnFuel(string code) {
      var rig = HollowFireBlockTests.Stand();
      Pass(rig, 0);
      rig.Fire.ToggleWest();
      Assert.Equal(
        Refusal.None,
        rig.Fire.TryLay(
          new DummySlot(Stock(rig, "iiex:stock-test", Bloom)),
          0f,
          10f
        )
      );
      var heap = new DummySlot(Fuel(rig, code, 8));
      for (int i = 0; i < 8; i++)
        rig.Fire.TryAddFuel(heap);
      Assert.Equal(Refusal.None, rig.Fire.TryLight());
      rig.Fire.ToggleWest();
      Pass(rig, 3.0);
      return TempOf(rig, Place.WestBack);
    }

    float coke = OnFuel("game:coke");
    float coal = OnFuel("game:ore-bituminouscoal");

    Assert.True(coal < coke, $"coal {coal} C against coke {coke} C");
    Assert.InRange(coal, 20f, 800f * 1200f / 1340f + 1f);
  }

  // Fails when the rate ignores the fuel's own burn time (mutant: Advance passes no burnS to CokeBurnPerHour): an
  // hour of anthracite (196 s a unit) burns 0.5 x 40 / 196 of a unit, not half.
  [Theory]
  [InlineData("game:coke", 40f)]
  [InlineData("game:ore-bituminouscoal", 84f)]
  [InlineData("game:ore-anthracite", 196f)]
  public void The_burn_rate_follows_the_fuels_burn_time(
    string code,
    float burnS
  ) {
    var rig = HollowFireBlockTests.Stand();
    BlockEntityHollowFire fire = Burning(rig, code, CokeCapacity);

    rig.World.AdvanceDays(1.0 / 24.0);
    ReflectionHelpers.Invoke(fire, "OnServerTick", 0.5f);

    Assert.Equal(CokeCapacity - 0.5f * 40f / burnS, fire.Coke, 0.01f);
  }

  // Fails when the kind is not saved (mutant: the [Persist("fuel")] key dropped): a reloaded fire of anthracite
  // is coke.
  [Fact]
  public void The_kind_in_the_heap_is_saved() {
    var rig = HollowFireBlockTests.Stand();
    Burning(rig, "game:ore-anthracite", 5);
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);
    var loaded = new BlockEntityHollowFire {
      Pos = HollowFireBlockTests.Origin,
      Block = rig.Block,
    };
    rig.World.Attach(loaded);

    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(5f, loaded.Coke);
    Assert.Equal("game:ore-anthracite", loaded.FuelCode);
  }

  // Fails when a heap saved before the kind was recorded loses its coke (mutant: FuelCode answers empty or another
  // kind without a saved key).
  [Fact]
  public void A_world_saved_with_coke_and_no_kind_keeps_coke() {
    var rig = HollowFireBlockTests.Stand();
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);
    tree.SetFloat("coke", 6f);
    tree.RemoveAttribute("fuel");
    var loaded = new BlockEntityHollowFire {
      Pos = HollowFireBlockTests.Origin,
      Block = rig.Block,
    };
    rig.World.Attach(loaded);

    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(6f, loaded.Coke);
    Assert.Equal("game:coke", loaded.FuelCode);
    Assert.Equal(1340f, loaded.FuelBurnTempC);
  }

  // Fails when the broken fire drops coke whatever it held (mutant: OnBlockBroken looks up game:coke).
  [Fact]
  public void Breaking_drops_the_fuel_as_itself() {
    var rig = HollowFireBlockTests.Stand();
    Burning(rig, "game:ore-bituminouscoal", 3);
    foreach (string code in HollowFireBuildTests.PaidCodes())
      _ =
        rig.World.GetItem(new AssetLocation(code))
        ?? rig.World.RegisterItem(code);

    rig.Fire.OnBlockBroken();

    Assert.Equal(
      3,
      rig.World.Spawns.Single(s =>
        s.Stack.Collectible.Code.Path == "ore-bituminouscoal"
      ).Stack.StackSize
    );
    Assert.DoesNotContain(
      rig.World.Spawns,
      s => s.Stack.Collectible.Code.Path == "coke"
    );
  }

  // Fails when the info gives no heat for a fuel under the welding heat (mutant: the unlit line drops the heat
  // arguments): the unlit line names the heat unblown and at full blast on the held fuel.
  [Fact]
  public void The_unlit_line_gives_the_heat_the_fuel_gives() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    Assert.True(Fuel(rig, Fuel(rig, "game:ore-bituminouscoal", 2)));
    TestLang.Service.ClearReceivedCalls();

    rig.Fire.GetBlockInfo(rig.Player.Player, new StringBuilder());

    TestLang
      .Service.Received()
      .Get(
        "iiex:hollowfire-unlit",
        Arg.Is<object[]>(a =>
          a.Length == 5
          && Math.Abs((float)a[3] - 800f * 1200f / 1340f) < 0.5f
          && Math.Abs((float)a[4] - 800f * 1200f / 1340f * (1f + MaxBlast))
            < 0.5f
        )
      );
  }

  // Fails when the help lists coke alone as the fuel to add (mutant: FuelHelp lists the coke row only): coal is on
  // the row too.
  [Fact]
  public void The_fuel_row_lists_the_coals_too() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    foreach (string code in new[] { "game:coke", "game:ore-bituminouscoal" })
      rig.World.RegisterItem(code);

    WorldInteraction[]? rows = rig.Block.GetFillerInteractionHelp(
      rig.World.World,
      new BlockSelection {
        Position = HollowFireBlockTests.Origin.Copy(),
        SelectionBoxId = "fuel",
      },
      rig.Player.Player,
      HollowFireBlockTests.Origin.AddCopy(0, 0, 1)
    );

    Assert.Contains(
      rows!.Single().Itemstacks!,
      s => s.Collectible.Code.Path == "ore-bituminouscoal"
    );
  }

  // Fails when a broken fire leaves the mouth lit (mutant: the GlowRelight.Clear call of
  // BlockEntityHollowFire.OnBlockRemoved removed).
  [Fact]
  public void A_broken_lit_fire_takes_its_light_out_of_the_mouth() {
    var rig = HollowFireBlockTests.Stand();
    rig.Fire.ToggleWest();
    rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)));
    rig.Fire.TryLight();
    Assert.Equal(12, MouthLight(rig));
    rig.World.Accessor.ClearReceivedCalls();

    rig.Fire.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(
      rig.World.Accessor,
      12,
      HollowFireBlockTests.Origin.AddCopy(0, 1, 1)
    );
    Assert.Equal(0, rig.Fire.LitGlow);
  }

  // Fails when a lit fire loads no burning loop or plays one unlit, or when the loop goes on once the fire is out or
  // gone (mutants: the Update call dropped; Update given true; either Dispose dropped).
  [Theory]
  [InlineData("out")]
  [InlineData("removed")]
  [InlineData("unloaded")]
  public void A_lit_fire_sounds_until_it_is_out_or_gone(string end) {
    var rig = HollowFireBlockTests.Stand();
    var loaded = SoundRig.Wire(
      rig.World,
      HollowFireBlockTests.Origin.ToVec3d()
    );
    ClientTwin twin = ClientTwin.Stand(rig.World, rig.Fire)[0];
    SoundRig.Frames(rig.World, twin, 10);
    Assert.Empty(loaded);

    rig.Fire.ToggleWest();
    rig.Fire.TryAddFuel(new DummySlot(Coke(rig, 1)));
    Assert.Equal(HollowFireLayout.Refusal.None, rig.Fire.TryLight());
    Assert.True(twin.Sync());
    SoundRig.Frames(rig.World, twin, 10);

    var (made, sound) = Assert.Single(loaded);
    Assert.Equal(ExSounds.Fire, made.Location);
    Assert.True(made.ShouldLoop);
    Assert.Equal(0.5f, made.Volume, 3);
    Assert.True(sound.IsPlaying);

    var mine = (BlockEntityHollowFire)twin.Twin;
    if (end == "removed")
      mine.OnBlockRemoved();
    else if (end == "unloaded")
      mine.OnBlockUnloaded();
    else {
      rig.Fire.Advance(1000);
      Assert.False(rig.Fire.Lit);
      Assert.True(twin.Sync());
      SoundRig.Frames(rig.World, twin, 10);
    }

    Assert.False(sound.IsPlaying);
  }
}
