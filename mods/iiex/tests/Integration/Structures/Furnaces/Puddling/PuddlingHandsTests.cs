using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling furnace's two hands as placed: each part follows the side and hand of the parts standing, a
/// whole mirrored furnace forms, parts of two hands do not, and either hand gives back the drawn stack.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingHandsTests {
  private const string Hearth = "puddlinghearth";
  private const string Firebox = "puddlingfirebox";
  private const string Roof = "puddlingroof";

  private static readonly BlockPos Origin = new(64, 64, 64);

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  private static readonly string[] Parts = [Hearth, Firebox, Roof];

  // Each part's principal from the hearth's, on the north-facing drawn furnace.
  private static readonly Dictionary<string, Vec3i> Cells = new() {
    [Hearth] = new(0, 0, 0),
    [Firebox] = new(-2, 0, 0),
    [Roof] = new(-1, 2, -1),
  };

  private static TestWorld World() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in (ExBlockDef[])
        [
          ExDefinitions
            .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
            .Single(),
          BlockPuddlingHearth.Definitions("iiex").Single(),
          BlockPuddlingFirebox.Definitions("iiex").Single(),
          BlockPuddlingRoof.Definitions("iiex").Single(),
          BlockPuddlingTop.Definitions("iiex").Single(),
          BlockPuddlingPull.Definitions("iiex").Single(),
          .. PuddlingMirrorDefinitions.Definitions("iiex"),
        ]
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  private static string Code(string part, bool mirrored, string side) =>
    $"iiex:furnace-{part}{(mirrored ? "mirror" : "")}-{side}";

  private static Block Get(TestWorld world, string code) =>
    world.World.GetBlock(new AssetLocation(code));

  private static BlockPos CellOf(
    BlockPos hearth,
    string part,
    bool mirrored,
    string side
  ) {
    Vec3i cell = Cells[part];
    Vec3i off = ExOrientation.RotateOffset(
      mirrored ? -cell.X : cell.X,
      cell.Y,
      cell.Z,
      ExOrientation.AngleFromSide(side)
    );
    return hearth.AddCopy(off.X, off.Y, off.Z);
  }

  private static TestPlayer Builder(TestWorld world) {
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    return player;
  }

  // Places the drawn north stack a player holds, looking `look`, with the stand turned to beforehand if any.
  private static bool TryPlace(
    TestWorld world,
    TestPlayer player,
    string part,
    BlockPos at,
    string look,
    out string failure,
    string? chosen = null
  ) {
    Block held = Get(world, Code(part, false, "n"));
    player.Hold(new ItemStack(held));
    if (chosen != null)
      MegablockStands.Choose(
        world.World,
        player.Player,
        held,
        Get(world, chosen)
      );
    BlockFacing toward = BlockFacing.FromCode(look)!;
    player.Entity.Pos.SetPos(
      at.X + 0.5 - (toward.Normali.X * 5),
      at.Y + 0.5,
      at.Z + 0.5 - (toward.Normali.Z * 5)
    );
    failure = "";
    bool placed = held.TryPlaceBlock(
      world.World,
      player.Player,
      new ItemStack(held),
      new BlockSelection {
        Position = at.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0, 0.5),
        DidOffset = true,
      },
      ref failure
    );
    // The stand turned to is held until another block is in the hand.
    player.Hold(null);
    MegablockStands.Keep(world.World, player.Player);
    return placed;
  }

  private static string CodeAt(TestWorld world, BlockPos at) =>
    world.GetBlock(at).Code.ToString();

  public static IEnumerable<object[]> Stands() =>
    from side in Sides
    from mirrored in new[] { false, true }
    select new object[] { side, mirrored };

  #region Following

  // Fails when one part's StandAllowed answers true, or a part leaves one of the other two out.
  [Theory]
  [MemberData(nameof(Stands))]
  public void Every_part_follows_the_side_and_hand_of_the_first(
    string side,
    bool mirrored
  ) {
    TestWorld world = World();
    TestPlayer player = Builder(world);
    int stood = 0;
    foreach (string look in new[] { "north", "east" })
      foreach (string first in Parts)
        foreach (string second in Parts.Where(p => p != first)) {
          BlockPos hearth = Origin.AddCopy(32 * stood++, 0, 0);
          string third = Parts.Single(p => p != first && p != second);
          foreach (string part in new[] { first, second, third }) {
            string expected = Code(part, mirrored, side);
            BlockPos at = CellOf(hearth, part, mirrored, side);
            Assert.True(
              TryPlace(
                world,
                player,
                part,
                at,
                look,
                out string failure,
                part == first ? expected : null
              ),
              $"{first} {second} {third}, {part}: {failure}"
            );
            Assert.Equal(expected, CodeAt(world, at));
          }
        }
  }

  // Fails when a stand turned to before the seat was aimed at goes down against the furnace.
  [Theory]
  [InlineData(Hearth, Firebox)]
  [InlineData(Firebox, Hearth)]
  [InlineData(Hearth, Roof)]
  public void A_part_turned_to_the_other_hand_is_refused_at_the_seat(
    string standing,
    string part
  ) {
    foreach (bool mirrored in new[] { false, true }) {
      TestWorld world = World();
      TestPlayer player = Builder(world);
      Assert.True(
        TryPlace(
          world,
          player,
          standing,
          CellOf(Origin, standing, mirrored, "n"),
          "north",
          out _,
          Code(standing, mirrored, "n")
        )
      );
      BlockPos at = CellOf(Origin, part, mirrored, "n");

      Assert.False(
        TryPlace(
          world,
          player,
          part,
          at,
          "north",
          out string failure,
          Code(part, !mirrored, "n")
        )
      );
      Assert.Equal("exlib-noorientation", failure);
      Assert.Equal(0, world.GetBlock(at).Id);
    }
  }

  // Fails when the firebox is asked before the hearth.
  [Fact]
  public void The_hearth_counts_before_the_firebox_where_they_disagree() {
    TestWorld world = World();
    TestPlayer player = Builder(world);
    BlockPos seat = Origin.AddCopy(1, 2, -1);
    world.Place(Origin, Get(world, Code(Hearth, true, "n")));
    // The drawn south firebox has the roof at (-1, 2, 1).
    world.Place(seat.AddCopy(1, -2, -1), Get(world, Code(Firebox, false, "s")));

    Assert.True(
      TryPlace(world, player, Roof, seat, "east", out string failure),
      failure
    );
    Assert.Equal(Code(Roof, true, "n"), CodeAt(world, seat));
  }

  // Fails when a standing part binds a cell that is not its seat.
  [Fact]
  public void A_part_beside_the_seat_is_the_drawn_hand_turned_by_the_look() {
    var placed = new HashSet<string>();
    foreach (string look in new[] { "north", "east", "south", "west" }) {
      TestWorld world = World();
      TestPlayer player = Builder(world);
      world.Place(Origin, Get(world, Code(Hearth, true, "n")));
      BlockPos at = Origin.AddCopy(3, 0, 0);

      Assert.True(
        TryPlace(world, player, Firebox, at, look, out string failure),
        failure
      );
      placed.Add(CodeAt(world, at));
    }

    Assert.Equal(
      Sides.Select(s => Code(Firebox, false, s)).ToHashSet(),
      placed
    );
  }

  #endregion

  #region The furnace

  private static (BlockEntityPuddlingFurnace, StructureRig) Built(
    string side,
    bool mirrored
  ) {
    TestLang.Init();
    TestWorld world = World();
    TestPlayer player = Builder(world);
    foreach (string part in Parts) {
      BlockPos at = CellOf(Origin, part, mirrored, side);
      Assert.True(
        TryPlace(
          world,
          player,
          part,
          at,
          "north",
          out string failure,
          part == Hearth ? Code(part, mirrored, side) : null
        ),
        failure
      );
      FurnaceLayoutRig.Finish(world.GetBlockEntity(at)!);
    }
    var furnace = (BlockEntityPuddlingFurnace)world.GetBlockEntity(Origin)!;
    StructureRig rig = StructureRig.Around(
      world,
      furnace,
      BlockPuddlingHearth.Hand("iiex", mirrored),
      ExOrientation.AngleFromSide(side)
    );
    rig.Raise();
    BlockEntityPuddlingTop top = FurnaceLayoutRig.SeatChimney(
      rig,
      Look(side),
      7,
      7,
      mirrored: mirrored
    );
    Assert.NotNull(top);
    return (furnace, rig);
  }

  private static string Look(string side) =>
    side switch {
      "n" => "north",
      "e" => "east",
      "s" => "south",
      _ => "west",
    };

  private static string Lacking(BlockEntityPuddlingFurnace furnace) {
    var cells = new List<BlockEntityMultiblockStructure.MissingCell>();
    furnace.IncompleteBlockCount(cells.Add);
    return string.Join(
      ";",
      cells.Select(c => $"{c.At} {c.Actual?.Code} {c.Wanted} {c.Reason}")
    );
  }

  // Fails when the mirrored layout keeps a drawn cell or code, or the chimney is read on the drawn side.
  [Theory]
  [MemberData(nameof(Stands))]
  public void A_whole_furnace_forms(string side, bool mirrored) {
    var (furnace, rig) = Built(side, mirrored);

    Assert.Equal("", Lacking(furnace));
    rig.Complete();
    Assert.True(furnace.StructureComplete);
    var fire = Assert.IsType<BlockEntityPuddlingFirebox>(
      rig.World.GetBlockEntity(CellOf(Origin, Firebox, mirrored, side))
    );
    Assert.Same(fire, furnace.FirePart);
    Assert.Same(furnace, fire.ResolveOwningAnchor());
  }

  // Fails when the complete line is told before the block's own actions are asked (mutant: TryTellComplete moved to
  // the head of ClickPipeline.Answer).
  [Fact]
  public void The_gesture_on_a_finished_furnaces_door_moves_the_leaf() {
    var (furnace, rig) = Built("n", false);
    rig.Complete();
    Assert.True(furnace.StructureComplete);
    TestPlayer player = rig.World.Player();
    player.ActiveSlot.Itemstack = null;
    player.Entity.Controls.CtrlKey = true;
    player.Entity.Controls.ShiftKey = true;
    bool open = furnace.MainDoorOpen;

    ((IFillerInteractionTarget)furnace.Block).OnFillerInteractStart(
      rig.World.World,
      player.Player,
      new BlockSelection {
        Position = Origin.Copy(),
        SelectionBoxId = BlockPuddlingHearth.MainDoorControl,
      },
      Origin.UpCopy(2)
    );

    Assert.Equal(!open, furnace.MainDoorOpen);
  }

  // Fails when a legend takes the part of either hand.
  [Theory]
  [InlineData(Roof, true)]
  [InlineData(Roof, false)]
  [InlineData(Firebox, true)]
  [InlineData(Firebox, false)]
  public void A_part_of_the_other_hand_leaves_the_furnace_unfinished(
    string part,
    bool mirrored
  ) {
    var (furnace, rig) = Built("n", mirrored);
    BlockPos at = CellOf(Origin, part, mirrored, "n");
    rig.World.Place(at, Get(rig.World, Code(part, !mirrored, "n")));

    var cells = new List<BlockEntityMultiblockStructure.MissingCell>();
    furnace.IncompleteBlockCount(cells.Add);

    Assert.Contains(
      cells,
      c => c.At.Equals(at) && c.Wanted.ToString() == Code(part, mirrored, "n")
    );
  }

  #endregion

  #region A furnace of iiex 0.7.0

  // Stands a drawn part with the entity 0.7.0 saved, its construction at `stage` or as saved when null.
  private static IReadOnlyDictionary<string, string> LoadReleased(
    TestWorld world,
    TestPlayer player,
    BlockEntity entity,
    string part,
    string side,
    int save,
    int? stage
  ) {
    BlockPos at = CellOf(Origin, part, false, side);
    Block block = Get(world, Code(part, false, side));
    block.DoPlaceBlock(
      world.World,
      player.Player,
      new BlockSelection { Position = at.Copy(), Face = BlockFacing.UP },
      new ItemStack(block)
    );
    TreeAttribute tree = AlphaTrees.Build(
      AlphaTrees
        .All.Where(s => s.Class == $"iiex.{entity.GetType().Name}")
        .ElementAt(save)
        .Tree,
      world.World
    );
    tree.SetInt("posx", at.X);
    tree.SetInt("posy", at.Y);
    tree.SetInt("posz", at.Z);
    tree.SetString("blockCode", block.Code.ToString());
    if (stage is { } built)
      tree.SetInt("currentStage", built);
    IReadOnlyDictionary<string, string> held = AlphaTrees.Values(tree);

    world.Place(at, block, entity);
    entity.CreateBehaviors(block, world.World);
    entity.FromTreeAttributes(tree, world.World);
    world.Initialize(entity);
    return held;
  }

  // Fails when a block of 0.7.0 reads as the mirrored hand, or a saved value of its entity is lost.
  [Theory]
  [InlineData("n", true)]
  [InlineData("e", true)]
  [InlineData("s", true)]
  [InlineData("w", true)]
  [InlineData("n", false)]
  [InlineData("e", false)]
  public void A_released_furnace_loads_as_the_drawn_hand(
    string side,
    bool whole
  ) {
    TestLang.Init();
    TestWorld world = World();
    foreach (string fuel in new[] { "game:coke", "game:charcoal" })
      world.RegisterItem(fuel);
    TestPlayer player = Builder(world);
    var fire = new BlockEntityPuddlingFirebox();
    IReadOnlyDictionary<string, string> fireHeld = LoadReleased(
      world,
      player,
      fire,
      Firebox,
      side,
      0,
      whole ? null : 3
    );
    var roof = new BlockEntityPuddlingRoof();
    IReadOnlyDictionary<string, string> roofHeld = LoadReleased(
      world,
      player,
      roof,
      Roof,
      side,
      0,
      whole ? null : 2
    );
    var furnace = new BlockEntityPuddlingFurnace();
    IReadOnlyDictionary<string, string> hearthHeld = LoadReleased(
      world,
      player,
      furnace,
      Hearth,
      side,
      whole ? 1 : 0,
      whole ? null : 5
    );

    foreach (
      (BlockEntity part, IReadOnlyDictionary<string, string> held) in new[]
      {
        ((BlockEntity)fire, fireHeld),
        (roof, roofHeld),
        (furnace, hearthHeld),
      }
    ) {
      var written = new TreeAttribute();
      part.ToTreeAttributes(written);
      Assert.Empty(AlphaTreeTests.Lost(held, AlphaTrees.Values(written)));
    }
    foreach (string part in Parts)
      Assert.Equal(
        Code(part, false, side),
        CodeAt(world, CellOf(Origin, part, false, side))
      );
    Assert.Same(fire, furnace.FirePart);

    var cells = new List<BlockEntityMultiblockStructure.MissingCell>();
    furnace.IncompleteBlockCount(cells.Add);
    BlockPos[] parts = [.. Parts.Select(p => CellOf(Origin, p, false, side))];
    Assert.DoesNotContain(cells, c => c.Wanted.Path.Contains("mirror"));
    Assert.DoesNotContain(
      cells,
      c => c.Actual is BlockStructureFiller || (whole && parts.Contains(c.At))
    );
    if (!whole)
      return;

    StructureRig rig = StructureRig.Around(
      world,
      furnace,
      BlockPuddlingHearth.Hand("iiex", false),
      ExOrientation.AngleFromSide(side)
    );
    rig.Raise();
    FurnaceLayoutRig.SeatChimney(rig, Look(side), 7, 7);
    Assert.Equal("", Lacking(furnace));
  }

  #endregion

  #region The stack given back

  // Fails when the mirrored hand loses ExSideChoice, or the firebox's brick is not on the stack.
  [Theory]
  [MemberData(nameof(Stands))]
  public void Either_hand_picks_and_drops_the_drawn_north_stack(
    string side,
    bool mirrored
  ) {
    string brick = PartBrick.Codes.Last();
    foreach (string part in Parts) {
      TestWorld world = World();
      TestPlayer player = Builder(world);
      Block placed = Get(world, Code(part, mirrored, side));
      var stack = new ItemStack(placed);
      if (part == Firebox)
        stack.Attributes.SetString(PartBrick.Key, brick);
      placed.DoPlaceBlock(
        world.World,
        player.Player,
        new BlockSelection { Position = Origin.Copy(), Face = BlockFacing.UP },
        stack
      );

      ItemStack picked = placed.OnPickBlock(world.World, Origin);
      ItemStack dropped = Assert.Single(
        placed.GetDrops(world.World, Origin, player.Player)
      );

      foreach (ItemStack back in new[] { picked, dropped }) {
        Assert.Equal(Code(part, false, "n"), back.Block.Code.ToString());
        if (part == Firebox)
          Assert.Equal(brick, back.Attributes.GetString(PartBrick.Key));
      }
    }
  }

  #endregion

  #region The definitions

  private static ExBlockDef Hand(string part, bool mirrored) =>
    part switch {
      Hearth => BlockPuddlingHearth.Hand("iiex", mirrored),
      Firebox => BlockPuddlingFirebox.Hand("iiex", mirrored),
      _ => BlockPuddlingRoof.Hand("iiex", mirrored),
    };

  // Fails when a hand gets a stage, a texture or a behaviour the other has not.
  [Theory]
  [InlineData(Hearth)]
  [InlineData(Firebox)]
  [InlineData(Roof)]
  public void The_hands_differ_only_in_drawing_cells_and_listing(string part) {
    JObject Rest(bool mirrored) {
      var json = (JObject)Hand(part, mirrored).ToJson().DeepClone();
      foreach (
        string key in new[]
        {
          "variantgroups",
          "shape",
          "shapebytype",
          "creativeinventory",
          "creativeinventoryStacksByType",
        }
      )
        json.Remove(key);
      var attributes = (JObject)json["attributes"]!;
      foreach (
        string key in attributes
          .Properties()
          .Select(p => p.Name)
          .Where(n =>
            n is "handbook" or "layout" or "fillerOffsets"
            || n.StartsWith("multiblock") && n != "multiblockOutlineVariant"
          )
          .ToArray()
      )
        attributes.Remove(key);
      return json;
    }

    Assert.Equal(Rest(false).ToString(), Rest(true).ToString());
    Assert.Null(Hand(part, true).ToJson()["creativeinventory"]);
    Assert.Null(Hand(part, true).ToJson()["creativeinventoryStacksByType"]);
  }

  // Fails when the footprint of the mirrored hand is the drawn one.
  [Theory]
  [InlineData(Hearth)]
  [InlineData(Firebox)]
  [InlineData(Roof)]
  public void The_mirrored_footprint_is_the_drawn_one_across_x(string part) {
    HashSet<(int, int, int)> Fillers(bool mirrored, int sign) =>
      [
        .. (
          (JArray)Hand(part, mirrored).ToJson()["attributes"]!["fillerOffsets"]!
        ).Select(o => (sign * (int)o["x"]!, (int)o["y"]!, (int)o["z"]!)),
      ];

    Assert.Equal(Fillers(false, -1), Fillers(true, 1));
    Assert.NotEqual(Fillers(false, 1), Fillers(true, 1));
  }

  #endregion
}

/// <summary>The bills of the puddling furnace's two hands.</summary>
[Collection(SharedIiex.Name)]
public class PuddlingHandsBillTests(SharedIiex shared) {
  private string Stages(string type) =>
    shared
      .World.World.GetBlock(new AssetLocation($"iiex:furnace-{type}-n"))
      .BlockEntityBehaviors.Single(b => b.Name == "ExRightClickConstructable")
      .properties.Token["stages"]!.ToString();

  // Fails when a cost row misses the mirrored hand, which then pays the normal bill at the cheap level.
  [Theory]
  [InlineData("puddlinghearth")]
  [InlineData("puddlingfirebox")]
  [InlineData("puddlingroof")]
  public void Both_hands_cost_the_same_at_every_recipe_level(string type) {
    string normal = Stages(type);
    Assert.Equal(normal, Stages(type + "mirror"));

    using var cheap = new CheapLevel(shared.World);

    Assert.NotEqual(normal, Stages(type));
    Assert.Equal(Stages(type), Stages(type + "mirror"));
  }

  // Fails when the irons fitted to the laid walls are registered for the drawn hearth alone.
  [Fact]
  public void Both_hands_take_the_same_casing_irons() {
    HashSet<string> irons =
    [
      .. PuddlingCasingBill.Inputs().Select(i => i.Code),
    ];
    (string, double)[] Irons(string type) =>
      [
        .. Bill.Expand(shared.World.World, $"iiex:furnace-{type}-n", 1)
          .Where(l => irons.Contains(l.Code))
          .Select(l => (l.Code, l.Count))
          .Order(),
      ];

    (string, double)[] drawn = Irons("puddlinghearth");
    Assert.NotEmpty(drawn);
    Assert.Equal(drawn, Irons("puddlinghearthmirror"));
  }
}
