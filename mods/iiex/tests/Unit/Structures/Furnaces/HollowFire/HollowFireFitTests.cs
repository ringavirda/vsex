using System;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>What the hollow fire takes of each forge item and how many lie in a place, as pure numbers.</summary>
public class HollowFireFitTests {
  private static ItemStack Stack(string code) =>
    new(new Item { Code = new AssetLocation(code), ItemId = 1 });

  private static int Capacity(Heated heated) =>
    GridOf(KindOf(heated.Length, heated.Width), heated).Capacity;

  // Fails when the end gap is dropped from the grid: two 20 long bars then lie end to end in the 40 long place.
  [Theory]
  [InlineData(Kind.Short, 7f, 3f, 2f, 2, false)]
  [InlineData(Kind.Plate, 9f, 9f, 1f, 12, false)]
  [InlineData(Kind.Long, 16f, 6f, 2f, 4, false)]
  [InlineData(Kind.Long, 20f, 0.5f, 0.5f, 96, false)]
  [InlineData(Kind.Long, 20f, 1f, 1f, 24, false)]
  [InlineData(Kind.Long, 20f, 4f, 0.25f, 24, false)]
  [InlineData(Kind.Short, 5f, 2f, 2f, 8, false)]
  [InlineData(Kind.Short, 4f, 7f, 1f, 7, false)]
  [InlineData(Kind.Long, 20f, 0.25f, 0.25f, 384, false)]
  public void Grid_counts(
    Kind kind,
    float length,
    float width,
    float thickness,
    int capacity,
    bool turned
  ) {
    Grid grid = GridOf(kind, new Heated(length, width, thickness));

    Assert.Equal(capacity, grid.Capacity);
    Assert.Equal(turned, grid.Turned);
  }

  // Fails when a piece over 3 thick takes layers or cells: a 3.5 thick 2 by 2 piece takes the place's grid of 16.
  [Theory]
  [InlineData(3f, 16)]
  [InlineData(3.5f, 1)]
  [InlineData(5f, 1)]
  [InlineData(7f, 1)]
  public void Over_three_thick_is_one_piece(float thickness, int capacity) =>
    Assert.Equal(
      capacity,
      GridOf(Kind.Short, new Heated(2f, 2f, thickness)).Capacity
    );

  // Fails when Alone is ignored: a work item smaller than the place takes more than one cell.
  [Fact]
  public void Alone_is_one_piece_however_small() =>
    Assert.Equal(
      1,
      GridOf(Kind.Short, new Heated(2f, 1f, 1f, Alone: true)).Capacity
    );

  // Fails when a seat reads how many lie: the first seat of a pile lies where it does for a full one.
  [Fact]
  public void Seats_are_centred_on_the_anchor() {
    var ingot = new Heated(7f, 3f, 2f);

    Assert.Equal(new Seat(0, 0f, 0f, 0f, false), SeatOf(Kind.Short, ingot, 0));
    Assert.Equal(new Seat(1, 2f, 0f, 0f, true), SeatOf(Kind.Short, ingot, 1));
    Assert.Equal(
      new Seat(0, 0f, 0f, 0f, false),
      SeatOf(Kind.Short, new Heated(2f, 1f, 1f, Alone: true), 0)
    );
  }

  private static byte[] Voxels(int x0, int x1, int y0, int y1, int z0, int z1) {
    var voxels = new byte[16, 6, 16];
    for (int x = x0; x <= x1; x++)
      for (int y = y0; y <= y1; y++)
        for (int z = z0; z <= z1; z++)
          voxels[x, y, z] = 1;
    return BlockEntityAnvil.serializeVoxels(voxels);
  }

  /// <summary>A work item holding the voxels from (x0, y0, z0) to (x1, y1, z1), inclusive.</summary>
  internal static ItemStack WorkItem(
    string code,
    int x0,
    int x1,
    int y0,
    int y1,
    int z0,
    int z1
  ) {
    ItemStack stack = Stack(code);
    stack.Attributes.SetBytes("voxels", Voxels(x0, x1, y0, y1, z0, z1));
    return stack;
  }

  // Fails when the length and width are not the longer and shorter span or the height is not the y span.
  [Theory]
  [InlineData("game:workitem-iron")]
  [InlineData("iiex:shingleworkitem-iron")]
  public void Work_item_takes_the_box_of_its_voxels(string code) {
    ItemStack item = WorkItem(code, 2, 4, 1, 2, 3, 12);

    Assert.Equal(Refusal.None, Classify(item, out Heated box));

    Assert.Equal(new Heated(10f, 3f, 2f, true), box);
    Assert.Equal(1, Capacity(box));
  }

  // Fails when a work item with no voxels is heated: an empty box is laid.
  [Fact]
  public void Work_item_without_voxels_is_refused() {
    Assert.Equal(
      Refusal.NotStock,
      Classify(Stack("game:workitem-iron"), out _)
    );
    ItemStack empty = Stack("game:workitem-iron");
    empty.Attributes.SetBytes(
      "voxels",
      BlockEntityAnvil.serializeVoxels(new byte[16, 6, 16])
    );
    Assert.Equal(Refusal.NotStock, Classify(empty, out _));
  }

  private static string Lang(string locale, string key) =>
    (string)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
        )
      )[key]!;

  // Fails when the refusal of a locale leaves out a family the fire takes.
  [Theory]
  [InlineData("iiex:headingrod", "stock", "прокат", "прокат")]
  [InlineData("game:ingot-iron", "ingots", "слитки", "злитки")]
  [InlineData("game:metalplate-iron", "plates", "пластины", "пластини")]
  [InlineData("game:ironbloom", "blooms", "блюмы", "блюми")]
  [InlineData("iiex:puddled-ironball", "balls", "крицы", "криці")]
  [InlineData(
    "game:anvilface-iron",
    "anvil faces",
    "плиты наковальни",
    "ковадлові плити"
  )]
  [InlineData("game:workitem-iron", "work items", "поковки", "поковки")]
  public void The_refusal_names_what_the_fire_takes(
    string code,
    string en,
    string ru,
    string uk
  ) {
    ItemStack item = code.Contains("workitem")
      ? WorkItem(code, 2, 4, 1, 2, 3, 12)
      : Stack(code);
    Assert.Equal(Refusal.None, Classify(item, out _));

    string key = "game:ingameerror-" + ErrorOf(Refusal.NotStock);

    Assert.Contains(en, Lang("en", key));
    Assert.Contains(ru, Lang("ru", key));
    Assert.Contains(uk, Lang("uk", key));
  }

  // Fails when a box in the table drifts from its shape: the counts above no longer follow the item.
  [Theory]
  [InlineData("game:ingot-iron", Kind.Short, 2)]
  [InlineData("game:metalplate-iron", Kind.Plate, 12)]
  [InlineData("iiex:anvilface-iron", Kind.Long, 4)]
  [InlineData("game:ironbloom", Kind.Short, 1)]
  [InlineData("iiex:puddled-ironball", Kind.Short, 4)]
  public void Forge_items_by_the_table(string code, Kind kind, int capacity) {
    Assert.Equal(Refusal.None, Classify(Stack(code), out Heated box));

    Assert.Equal(kind, KindOf(box.Length, box.Width));
    Assert.Equal(capacity, Capacity(box));
    Assert.Equal(Refusal.None, Admit(box));
  }

  // Fails when either item is refused again: a heading rod or a nail plate cannot be heated before the machine.
  [Theory]
  [InlineData("iiex:headingrod", Kind.Long, 20f, 0.25f, 0.25f)]
  [InlineData("iiex:nailplate", Kind.Short, 10f, 4f, 0.25f)]
  public void Bench_stock_is_heated_in_the_fire(
    string code,
    Kind kind,
    float length,
    float width,
    float thickness
  ) {
    Assert.Equal(Refusal.None, Classify(Stack(code), out Heated box));

    Assert.Equal(new Heated(length, width, thickness), box);
    Assert.Equal(kind, KindOf(box.Length, box.Width));
    Assert.Equal(Refusal.None, Admit(box));
  }

  // Fails when the gap is dropped from the grid: 0.25 wide rods fill the 8 wide row with 32 across, not 16.
  [Fact]
  public void Pieces_lie_a_width_apart_across_the_place() {
    var rod = new Heated(20f, 0.25f, 0.25f);

    Grid grid = GridOf(Kind.Long, rod);

    Assert.Equal(16, grid.Rows);
    Assert.Equal(
      0.5f,
      SeatOf(Kind.Long, rod, grid.Cols).Z - SeatOf(Kind.Long, rod, 0).Z
    );
  }

  // Fails when a seat is not fixed by its place and slot, or not turned and shifted at all, or two slots share a pose.
  [Fact]
  public void Hand_laid_pose_is_fixed_and_differs_by_slot() {
    var rod = new Heated(15f, 0.25f, 0.25f);
    int east = GridOf(Kind.Long, rod).Cols - 1;
    int next = east + GridOf(Kind.Long, rod).Cols;
    Seat first = HandLaid(
      Place.LongBack,
      Kind.Long,
      rod,
      east,
      SeatOf(Kind.Long, rod, east)
    );
    Seat again = HandLaid(
      Place.LongBack,
      Kind.Long,
      rod,
      east,
      SeatOf(Kind.Long, rod, east)
    );
    Seat second = HandLaid(
      Place.LongBack,
      Kind.Long,
      rod,
      next,
      SeatOf(Kind.Long, rod, next)
    );
    Seat other = HandLaid(
      Place.LongFront,
      Kind.Long,
      rod,
      east,
      SeatOf(Kind.Long, rod, east)
    );

    Assert.Equal(first, again);
    Assert.NotEqual(0f, first.Yaw);
    Assert.NotEqual(first.Yaw, second.Yaw);
    Assert.NotEqual(first.Yaw, other.Yaw);
    Assert.NotEqual(SeatOf(Kind.Long, rod, east).Z, first.Z);
  }

  // Fails when the turn is not held to the gap: a rod 15 long turned 2 degrees crosses its neighbour 0.5 away; and
  // when it is held too hard: an ingot 7 long is never turned a few degrees.
  [Theory]
  [InlineData(15f, 0.25f, 0.25f, Kind.Long)]
  [InlineData(7f, 3f, 2f, Kind.Short)]
  [InlineData(15f, 4f, 0.25f, Kind.Long)]
  public void Hand_laid_pieces_stay_inside_their_gap(
    float length,
    float width,
    float thickness,
    Kind kind
  ) {
    var heated = new Heated(length, width, thickness);
    Grid grid = GridOf(kind, heated);
    float widest = 0f;
    foreach (
      int i in Enumerable
        .Range(0, grid.Capacity)
        .Where(k => k % grid.Cols == grid.Cols - 1)
        .Take(12)
    ) {
      Seat seat = HandLaid(
        Place.LongBack,
        kind,
        heated,
        i,
        SeatOf(kind, heated, i)
      );
      float yaw = Math.Abs(seat.Yaw) * MathF.PI / 180f;
      float ends =
        length / 2f * MathF.Sin(yaw)
        + Math.Abs(seat.Z - SeatOf(kind, heated, i).Z);
      Assert.True(
        yaw
          <= IronIndustryExpanded.Shared.HandLaid.MaxYawDegrees
            * MathF.PI
            / 180f
            + 1e-4f
      );
      Assert.True(
        ends <= width / 2f,
        $"slot {i} reaches {ends} of {width / 2f}"
      );
      widest = Math.Max(widest, Math.Abs(seat.Yaw));
    }
    Assert.True(widest > 0f);
    if (length == 7f)
      Assert.True(widest > 1f, $"widest {widest}");
  }

  // Fails when anything unknown is heated: a lump of coal is laid on the floor.
  [Fact]
  public void Other_items_are_not_stock() =>
    Assert.Equal(Refusal.NotStock, Classify(Stack("game:charcoal"), out _));
}

/// <summary>Cast and pig iron ingots, which no forge takes.</summary>
[Collection("MetalRegistry")]
public class HollowFireCastIronTests {
  public HollowFireCastIronTests() => MetalRegistry.Clear();

  private static void Register(string metal) {
    MetalDef? def = JsonConvert.DeserializeObject<MetalDef>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "config",
          "metals",
          $"{metal}.json"
        )
      )
    );
    Assert.NotNull(def);
    MetalRegistry.Register(def!);
  }

  private static ItemStack Ingot(string code) =>
    new(new Item { Code = new AssetLocation(code), ItemId = 1 });

  // Fails when the refusal is dropped (cast and pig iron are laid) or widened (crucible steel, which has an anvil
  // tier, is refused too).
  [Fact]
  public void Cast_and_pig_iron_are_refused_and_steel_is_not() {
    foreach (string metal in new[] { "castiron", "pigiron", "cruciblesteel" })
      Register(metal);

    Assert.Equal(
      Refusal.NotSmithable,
      Classify(Ingot("iiex:ingot-castiron"), out _)
    );
    Assert.Equal(
      Refusal.NotSmithable,
      Classify(Ingot("iiex:ingot-pigiron"), out _)
    );
    Assert.Equal(
      Refusal.None,
      Classify(Ingot("iiex:ingot-cruciblesteel"), out _)
    );
    MetalRegistry.Clear();
  }
}
