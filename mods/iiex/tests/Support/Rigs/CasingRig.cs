using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A puddling furnace and its fire end standing on a hearth block at (0, 16, 0), a filler in every other
/// cased cell naming its part, and a player carrying bolts with a wrench in the off hand.</summary>
internal sealed class CasingRig {
  private static readonly BlockPos Origin = new(0, 16, 0);

  private CasingRig(
    TestWorld world,
    BlockEntityPuddlingFurnace furnace,
    BlockEntity fire,
    TestPlayer player,
    string side
  ) {
    Side = side;
    World = world;
    Furnace = furnace;
    Fire = fire;
    Player = player;
  }

  public string Side { get; }
  public TestWorld World { get; }
  public BlockEntityPuddlingFurnace Furnace { get; }

  /// <summary>The fire end part: the real firebox, or a stand-in whose construction is unfinished.</summary>
  public BlockEntity Fire { get; }

  public ICasingPart FirePart => (ICasingPart)Fire;
  public TestPlayer Player { get; }
  public Item Plates { get; private set; } = null!;
  public Item Stay { get; private set; } = null!;
  public Item Band { get; private set; } = null!;
  public Item Bolt { get; private set; } = null!;
  public Item Wrench { get; private set; } = null!;

  /// <summary>Stands the rig turned to <paramref name="side"/>, the player carrying <paramref name="bolts"/> bolts and
  /// holding the wrench off hand; <paramref name="fireBuilt"/> false stands the fire end with its construction unfinished.</summary>
  public static CasingRig Stand(
    string side = "north",
    int bolts = 200,
    bool fireBuilt = true
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    BlockEntityPuddlingFurnace furnace = PuddlingBed.Furnace(world, side);
    furnace.Block.Attributes = new JsonObject(
      (JObject)
        BlockPuddlingHearth.Definitions("iiex").Single().ToJson()["attributes"]!
    );

    BlockEntity fire;
    BlockPos firePos = ExOrientation.GlobalPos(
      Origin,
      PuddlingCasingLayout.FirePrincipal.X,
      PuddlingCasingLayout.FirePrincipal.Y,
      PuddlingCasingLayout.FirePrincipal.Z,
      ExOrientation.AngleFromSide(side)
    );
    if (fireBuilt) {
      var part = new BlockEntityPuddlingFirebox { Pos = firePos };
      part.Block = TestBlocks.Configure(
        new BlockPuddlingFirebox(),
        $"iiex:furnace-puddlingfirebox-{side[0]}",
        2,
        ("type", "puddlingfirebox"),
        ("side", side)
      );
      fire = part;
    } else
      fire = new UnbuiltFire(side) { Pos = firePos, Block = new Block() };
    world.Place(firePos, fire.Block, fire);
    world.Attach(fire);

    foreach (PuddlingCasingLayout.Row row in PuddlingCasingLayout.Rows) {
      ICasingPart part =
        row.Part == PuddlingCasingLayout.FirePart ? (ICasingPart)fire : furnace;
      BlockPos cell = part.CellPos(row);
      if (cell.Equals(firePos) || cell.Equals(Origin))
        continue;
      BlockPos principal =
        row.Part == PuddlingCasingLayout.FirePart ? firePos : Origin;
      world.Place(
        cell,
        world.Filler,
        new BlockEntityStructureFiller { Principal = principal.Copy() }
      );
    }

    SeatFoot(world, furnace, false);
    TestPlayer player = world.Player();
    var rig = new CasingRig(world, furnace, fire, player, side) {
      Plates = Iron(world, "iiex:castplate-casing"),
      Stay = Iron(world, "iiex:castbuckstay"),
      Band = Iron(world, "iiex:band"),
      Bolt = Iron(world, CasingFit.BoltCode),
      Wrench = world.RegisterItem("game:wrench-iron"),
    };
    rig.Wrench.Durability = 100;
    rig.Wrench.StorageFlags =
      EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(rig.Wrench));
    player.Hotbar[1].Itemstack = new ItemStack(rig.Bolt, bolts);
    return rig;
  }

  private static Item Iron(TestWorld world, string code) {
    Item item = world.RegisterItem(code);
    item.MaxStackSize = 64;
    return item;
  }

  private static readonly ConcurrentDictionary<string, int> FootIds = new();
  private static int _footId = 7000;

  private static Block FootBlock<T>(
    string code,
    params (string, string)[] variants
  )
    where T : Block, new() =>
    TestBlocks.Configure(
      new T(),
      code,
      FootIds.GetOrAdd(
        code,
        _ => System.Threading.Interlocked.Increment(ref _footId)
      ),
      variants
    );

  /// <summary>Registers every block of the stack foot family and the two laid bricks in
  /// <paramref name="world"/> and places each foot cell of <paramref name="furnace"/>: its laid brick, or
  /// the block of its kind at its last fit state when <paramref name="fitted"/>.</summary>
  public static void SeatFoot(
    TestWorld world,
    BlockEntityPuddlingFurnace furnace,
    bool fitted
  ) {
    foreach (string brick in StackFoot.Bricks)
      world.Register(FootBlock<Block>(BandedBrick.PlacedCode(brick)));
    foreach (FurnaceCasing.Kind kind in StackFoot.Kinds)
      foreach (string side in BandedBrick.Sides)
        foreach (string fit in kind.ReachableFits)
          foreach (string brick in StackFoot.Bricks)
            if (StackFoot.Turns(kind.Code, brick))
              world.Register(
                FootBlock<BlockStackFoot>(
                  StackFoot.CodeFor(kind.Code, side, fit, brick)
                )
              );
    foreach (StackFoot.Row row in StackFoot.Rows)
      world.Place(
        furnace.FootCellPos(row),
        world.World.GetBlock(
          new AssetLocation(
            fitted
              ? StackFoot.CodeFor(
                furnace.FootKind(row),
                furnace.FootSide(row),
                StackFoot.KindOf(row.Kind).LastFit,
                Least(row)
              )
              : BandedBrick.PlacedCode(Least(row))
          )
        )
      );
  }

  /// <summary>The brick a foot cell is seated in: tier 1 refractory in a wall or floor cell, which needs no lining,
  /// fire brick elsewhere.</summary>
  public static string Least(StackFoot.Row row) => row.Lines ? "tier1" : "fire";

  /// <summary>Fits every cell of both parts and of the stack foot to its kind's last state and lines both parts, without paying.</summary>
  public static void Complete(
    TestWorld world,
    BlockEntityPuddlingFurnace furnace,
    ICasingPart? fire
  ) {
    SeatFoot(world, furnace, true);
    FitParts(furnace, fire);
  }

  /// <summary>Lines every course of both parts, without paying.</summary>
  public static void Line(BlockEntityPuddlingFurnace furnace, ICasingPart? fire) {
    foreach (ILinedPart part in new[] { furnace, fire }.OfType<ILinedPart>())
      foreach (int course in part.Lining.Levels)
        part.Line(course);
  }

  /// <summary>Fits every cell of both parts to its kind's last state and lines both, without paying; the stack foot is left as it stands.</summary>
  public static void FitParts(
    BlockEntityPuddlingFurnace furnace,
    ICasingPart? fire
  ) {
    foreach (ICasingPart part in new[] { furnace, fire }.OfType<ICasingPart>())
      foreach (PuddlingCasingLayout.Row row in part.Casing.Rows)
        part.Casing.Set(row, FurnaceCasing.KindOf(row.Kind).LastFit);
    Line(furnace, fire);
  }

  /// <summary>Puts <paramref name="count"/> of <paramref name="iron"/> in the active slot and clicks the cell at
  /// <paramref name="cell"/>, an offset in the furnace's north frame.</summary>
  /// <returns>Whether a cell was fitted; <paramref name="failure"/> is the refusal code.</returns>
  public bool Click(Item iron, int count, Vec3i cell, out string failure) =>
    Click(iron, count, cell, out failure, out _);

  /// <summary>As <see cref="Click(Item, int, Vec3i, out string)"/>, also returning the refusal's placeholder values.</summary>
  public bool Click(
    Item iron,
    int count,
    Vec3i cell,
    out string failure,
    out object[] args
  ) {
    ItemSlot slot = Player.ActiveSlot;
    slot.Itemstack = new ItemStack(iron, count);
    return CasingFit.TryFit(
      World.World,
      slot,
      Player.Player,
      new BlockSelection { Position = At(cell) },
      false,
      out failure,
      out args
    );
  }

  /// <summary>The world position of <paramref name="cell"/>, an offset in the furnace's north frame.</summary>
  public BlockPos At(Vec3i cell) =>
    ExOrientation.GlobalPos(
      Origin,
      cell.X,
      cell.Y,
      cell.Z,
      ExOrientation.AngleFromSide(Side)
    );

  /// <summary>The preview of a free fit of <paramref name="iron"/> aimed at <paramref name="cell"/>, an offset in the furnace's north frame.</summary>
  public (
    IReadOnlyList<BlockPos> Change,
    IReadOnlyList<BlockPos> Refuse
  ) Preview(CasingIron iron, Vec3i cell) =>
    CasingFit.Preview(
      World.World,
      At(cell),
      iron,
      int.MaxValue,
      int.MaxValue,
      true
    );

  /// <summary>Asserts that the preview of <see cref="Click(Item, int, Vec3i, out string)"/>, with what the player
  /// carries, tints cells to fit exactly when the click fits.</summary>
  /// <param name="tinted">Whether a refused click tints the cells it is refused for.</param>
  /// <returns>The refusal code, empty when the click fits.</returns>
  public string Agree(Item iron, int count, Vec3i cell, bool tinted = true) {
    var (change, refuse) = CasingFit.Preview(
      World.World,
      At(cell),
      CasingFit.IronOf(new ItemStack(iron, count))!.Value,
      count,
      CasingFit.Carried(Player.Player, CasingFit.BoltCode),
      CasingFit.HoldsWrench(Player.Player)
    );
    bool fits = Click(iron, count, cell, out string failure);
    Assert.True(fits == (change.Count > 0), $"{failure}: {change.Count} green");
    if (!fits)
      Assert.Equal(tinted, refuse.Count > 0);
    return failure;
  }

  /// <summary>The rows of both parts fitted to any state.</summary>
  public int Fitted =>
    new[] { (ICasingPart)Furnace, FirePart }.Sum(p =>
      p.Casing.Rows.Count(r => p.Casing.FitOf(r) != "")
    );

  /// <summary>The count of <paramref name="item"/> the player holds across the hotbar and the active slot.</summary>
  public int Count(Item item) =>
    Player
      .Hotbar.Where(s => s.Itemstack?.Collectible == item)
      .Sum(s => s.StackSize);

  private sealed class UnbuiltFire(string side) : BlockEntity, ICasingPart {
    public PartCasing Casing { get; } = new(PuddlingCasingLayout.FirePart);
    public bool IsConstructed => false;

    public BlockPos CellPos(PuddlingCasingLayout.Row row) {
      Vec3i local = PuddlingCasingLayout.LocalOf(row);
      return ExOrientation.GlobalPos(
        Pos,
        local.X,
        local.Y,
        local.Z,
        ExOrientation.AngleFromSide(side)
      );
    }

    public string FaceOf(PuddlingCasingLayout.Row row) =>
      ExOrientation.RotateSideWord(row.Side, ExOrientation.AngleFromSide(side));

    public void CasingChanged() { }
  }
}
