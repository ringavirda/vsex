using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Recipes.Grid.Networks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The main through-wall box: its states and lang, the axis its variant fixes, its connectors, its place in
/// the shaft run, the support it declares, the room it seals, its placement and refusals, its drops and its
/// recipe.</summary>
[Collection(ItemViewsCollection.Name)]
public class ShaftWallBoxTests : IClassFixture<AxleWallWorld> {
  public ShaftWallBoxTests(AxleWallWorld shared) {
    this.shared = shared;
    // RoomRegistry keeps one block accessor per thread, which would read an earlier world's cells.
    ReflectionHelpers.SetStaticField(
      typeof(RoomRegistry),
      "blockAccessor",
      null
    );
  }

  private readonly AxleWallWorld shared;

  private TestWorld World => shared.World;

  private static int _row;

  /// <summary>A cell origin no other test in this class has used, far enough apart that no two builds touch.</summary>
  private static BlockPos Origin() {
    int row = System.Threading.Interlocked.Increment(ref _row);
    return new BlockPos(100 + row * 12, 100, 200);
  }

  private Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private BlockPos Set(string code, BlockPos pos) {
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  private static string Orient(string axis) =>
    axis switch {
      "x" => "we",
      "y" => "ud",
      _ => "ns",
    };

  private static string Code(string skin, string axis) =>
    $"iiex:castiron-wallboxmain-{skin}-{Orient(axis)}";

  private static string Face(EnumAxis axis) =>
    axis switch {
      EnumAxis.X => "x",
      EnumAxis.Y => "y",
      _ => "z",
    };

  #region States and lang

  // Fails when a skin loses a wall material or an axis state, or a skin is dropped.
  [Fact]
  public void The_box_defines_eighty_seven_states() {
    int[] perSkin =
    [
      .. BlockShaftWallBox
        .Definitions("iiex")
        .Select(def => DefinitionCodes.Expand(def).Count()),
    ];

    Assert.Equal(new[] { 27, 60 }, perSkin);
    Assert.Equal(87, perSkin.Sum());
  }

  // Fails when an en, ru or uk row for the box or one of its refusals is dropped or renamed.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_locale_names_the_box_and_its_refusals(string locale) {
    JObject rows = Lang(locale);

    foreach (
      string key in new[]
      {
        "block-castiron-wallboxmain-*",
        "blockdesc-castiron-wallboxmain-*",
        $"game:placefailure-{BlockShaftWallBox.SizeRefusal}",
        $"game:placefailure-{BlockShaftWallBox.VanillaRefusal}",
        $"game:placefailure-{BlockShaftWallBox.BevelRefusal}",
      }
    )
      Assert.False(
        string.IsNullOrWhiteSpace((string?)rows[key]),
        $"{locale} has no row {key}"
      );
  }

  private static JObject Lang(string locale) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    );

  #endregion

  #region Axis and connectors

  // Fails when the orientation comes from anywhere but the axis variant.
  [Theory]
  [InlineData("x", "we")]
  [InlineData("y", "ud")]
  [InlineData("z", "ns")]
  public void Axis_fixes_the_orientation(string axis, string orientation) {
    BlockPos pos = Set(Code("red", axis), Origin());
    Set("iiex:mpenergy-shaft-main-ns", pos.EastCopy());
    Set("iiex:mpenergy-shaft-main-we", pos.NorthCopy());
    var box = (BlockShaftWallBox)World.GetBlock(pos);

    box.OnNeighbourBlockChange(World.World, pos, pos.EastCopy());

    Assert.Equal(orientation, box.Orientation);
    Assert.Same(box, World.GetBlock(pos));
  }

  // Fails when the neighbour change is left to the network node, which breaks a box that has no network neighbour on
  // its axis and no surface to hold it.
  [Theory]
  [InlineData("x")]
  [InlineData("y")]
  [InlineData("z")]
  public void Box_never_drops_for_want_of_support(string axis) {
    BlockPos pos = Set(Code("granite", axis), Origin());

    World.GetBlock(pos).OnNeighbourBlockChange(World.World, pos, pos.UpCopy());

    Assert.NotEqual(0, World.GetBlock(pos).BlockId);
  }

  // Fails when a connector stands on a face across the axis.
  [Theory]
  [InlineData("x")]
  [InlineData("y")]
  [InlineData("z")]
  public void Connectors_on_the_axis_faces_only(string axis) {
    var box = (BlockShaftWallBox)Get(Code("red", axis));

    foreach (BlockFacing face in BlockFacing.ALLFACES)
      Assert.Equal(Face(face.Axis) == axis, box.HasConnectorAt(face));
    Assert.Equal(2, box.GetConnectorFaces()!.Length);
  }

  // Fails when the wrench can turn the box.
  [Fact]
  public void Wrench_does_nothing_on_the_box() {
    BlockPos pos = Set(Code("red", "z"), Origin());
    Block box = World.GetBlock(pos);

    bool can = (bool)
      ReflectionHelpers.Invoke(box, "CanWrenchRotate", World.World, pos)!;

    Assert.False(can);
  }

  #endregion

  #region Run

  private static BlockShaftWallBox Box(string orientation) {
    var box = TestBlocks.Configure(
      new BlockShaftWallBox(),
      $"iiex:castiron-wallboxmain-red-{orientation}",
      300,
      ("type", "red"),
      ("orientation", orientation)
    );
    box.ApplyOrientationForTest(orientation);
    return box;
  }

  private static BlockCastIronShaft Shaft() {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      "iiex:mpenergy-shaft-main-ns",
      200,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest("ns");
    return block;
  }

  // Fails when the box adds no inertia, or rates the cell below the main shaft's figures.
  [Fact]
  public void Run_through_the_box_carries_torque_and_counts_a_shaft_cell() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    BlockPos[] cells = [new(0, 0, 0), new(0, 0, 1), new(0, 0, 2)];
    world.Place(cells[0], Shaft(), new BlockEntityCastIronShaft());
    world.Place(cells[1], Box("ns"), new BlockEntityShaftWallBox());
    world.Place(cells[2], Shaft(), new BlockEntityCastIronShaft());
    foreach (BlockPos cell in cells)
      world.AddNode(cell, "mpshaft");

    var run = Assert.IsType<MpShaftNetwork>(world.NetworkAt(cells[1]));
    var be = (BlockEntityShaftWallBox)world.GetBlockEntity(cells[1])!;

    Assert.Same(run, world.NetworkAt(cells[0]));
    Assert.Same(run, world.NetworkAt(cells[2]));
    Assert.Equal(MpShaftSize.Main, be.Size);
    Assert.Equal(IiexValues.ShaftInertia, be.Inertia);
    Assert.True(be.Inertia > 0f);
    Assert.Equal(17000f, be.RatingNm);
    Assert.Equal(32.5f, be.StandingNm);
  }

  // Fails when the block entity takes its orientation from anywhere but the box's axis, or turns the shaft about the
  // wrong shape axis or in the wrong sense.
  [Theory]
  [InlineData("x", "we", EnumAxis.Z, 1)]
  [InlineData("y", "ud", EnumAxis.Y, -1)]
  [InlineData("z", "ns", EnumAxis.Z, 1)]
  public void The_block_entity_turns_the_shaft_about_the_axis(
    string axis,
    string orientation,
    EnumAxis turns,
    int sign
  ) {
    BlockPos pos = Set(
      $"iiex:castiron-wallboxmain-red-{orientation}",
      Origin()
    );
    var be = (BlockEntityShaftWallBox)World.GetBlockEntity(pos)!;
    be.RefreshEnds();
    BEBehaviorTurningParts turning = ClientTwin
      .Stand(World, be)[0]
      .Twin.GetBehavior<BEBehaviorTurningParts>()!;

    Assert.Equal(orientation, be.Orientation);
    TurningPart part = Assert.Single(turning.Parts);
    Assert.All(part.Elements, path => Assert.StartsWith("Shaft1/", path));
    Assert.Contains("Shaft1/Core", part.Elements);
    Assert.Equal(turns, part.Axis);
    Assert.Equal(sign, part.Sign);
  }

  #endregion

  #region Sealing

  // Fails when one face of the box loses sidesolid, so the room's wall leaks there, or when the box takes the iron
  // material, so it keeps no cooling wall.
  [Theory]
  [InlineData("red")]
  [InlineData("granite")]
  public void Main_box_seals_a_room_and_a_cellar_keeps_cooling_walls(
    string skin
  ) {
    BlockPos origin = Origin();
    for (int x = 0; x < 3; x++)
      for (int y = 0; y < 3; y++)
        for (int z = 0; z < 3; z++)
          if (x != 1 || y != 1 || z != 1)
            Set(Code(skin, "z"), origin.AddCopy(x, y, z));
    BlockPos inside = origin.AddCopy(1, 1, 1);

    Room room = World
      .Api.ModLoader.GetModSystem<RoomRegistry>()!
      .GetRoomForPosition(inside);

    Assert.Equal(0, room.ExitCount);
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      Assert.Equal(
        -1,
        World
          .GetBlock(inside.AddCopy(face))
          .GetRetention(
            inside.AddCopy(face),
            face.Opposite,
            EnumRetentionType.Heat
          )
      );
  }

  #endregion

  #region Placement

  private sealed class LineShaftEntity : BlockEntity, IMpEnergySegment {
    public MpShaftSize Size => MpShaftSize.Line;

    public float RatingNm => 3400f;

    public float StandingNm => 4.3f;

    public float StiffnessNmPerRad => 1f;

    public float Strain { get; set; }
  }

  // The failure code the box's candidate check gives the box in its own orientation at pos; null when it allows it.
  private string? Refusal(Block box, BlockPos pos) =>
    ((IHandAssemblyPart)box).Allows(World.World, pos, box, out string? failure)
      ? null
      : failure;

  // Fails when the size check is dropped, so a line shaft is met on the box's axis with no reducing coupling
  // (mutant: Allows returns true).
  [Fact]
  public void A_wall_box_against_a_line_shaft_has_no_candidate() {
    BlockPos pos = Origin();
    World.Place(
      pos.EastCopy(),
      Get("iiex:mpenergy-shaft-main-we"),
      new LineShaftEntity()
    );

    Assert.Equal(
      BlockShaftWallBox.SizeRefusal,
      Refusal(Get(Code("red", "x")), pos)
    );
  }

  // Fails when the size check refuses a main shaft on the axis.
  [Fact]
  public void Main_shaft_against_main_box_is_allowed() {
    BlockPos pos = Origin();
    Set("iiex:mpenergy-shaft-main-we", pos.EastCopy());

    Assert.Null(Refusal(Get(Code("red", "x")), pos));
  }

  // Fails when the network check is dropped, so a vanilla axle or a timber box is met on the box's axis.
  [Theory]
  [InlineData("game:woodenaxle-we")]
  [InlineData("iiex:woodenaxlewall-red-we")]
  public void Vanilla_axle_against_main_box_is_refused(string neighbour) {
    BlockPos pos = Origin();
    Set(neighbour, pos.EastCopy());

    Assert.Equal(
      BlockShaftWallBox.VanillaRefusal,
      Refusal(Get(Code("red", "x")), pos)
    );
  }

  // Fails when the network check reaches a neighbour whose connector is not on the box's axis.
  [Fact]
  public void Vanilla_axle_off_the_axis_is_no_refusal() {
    BlockPos pos = Origin();
    Set("game:woodenaxle-we", pos.EastCopy());

    Assert.Null(Refusal(Get(Code("red", "z")), pos));
  }

  // Fails when a bevel gear used on the box turns it into a bevel junction or is taken, or when the refusal does not
  // reach the player.
  [Fact]
  public void Bevel_gear_on_the_box_is_refused() {
    BlockPos pos = Set(Code("red", "z"), Origin());
    TestPlayer player = World.Player();
    player.Hold(
      new ItemStack(
        World.World.GetItem(new AssetLocation(BlockCastIronBevel.GearItemCode))
      )
    );

    bool handled = World
      .GetBlock(pos)
      .OnBlockInteractStart(
        World.World,
        player.Player,
        new BlockSelection { Position = pos }
      );

    Assert.True(handled);
    Assert.Equal(Code("red", "z"), World.GetBlock(pos).Code.ToString());
    Assert.Equal(1, player.ActiveSlot.StackSize);
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        BlockShaftWallBox.BevelRefusal,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when a turned box drops a form that cannot be placed back as the same wall material.
  [Theory]
  [InlineData("red", "x")]
  [InlineData("granite", "y")]
  [InlineData("slag", "z")]
  public void The_box_drops_and_picks_its_z_form(string skin, string axis) {
    BlockPos pos = Set(Code(skin, axis), Origin());
    Block box = World.GetBlock(pos);

    ItemStack[] drops = box.GetDrops(World.World, pos, World.Player().Player);

    Assert.Equal(
      new[] { Code(skin, "z") },
      drops.Select(d => d.Collectible.Code.ToString())
    );
    Assert.Equal(
      Code(skin, "z"),
      box.OnPickBlock(World.World, pos).Collectible.Code.ToString()
    );
    Assert.Equal(
      new ItemStack(box).GetName(),
      box.GetPlacedBlockName(World.World, pos)
    );
  }

  private static string WallOf(string skin) =>
    skin switch {
      "fire" => "game:claybricks-good-fire",
      "slag" => "iiex:slag-bricks",
      _ when BlockAxleWall.Rocks.Contains(skin) => $"game:cobblestone-{skin}",
      _ => $"game:brickcourse-four-running-{skin}",
    };

  // The block, registered when the world holds none under the code.
  private void Known(string code, ref int id) {
    if (Get(code) == null)
      World.Register(TestBlocks.Configure(new Block(), code, id++));
  }

  // Fails when a parted box gives back a box, or other than the wall its recipe took, its casting, a plain bearing
  // and the shaft's bits (mutant: the sheared branch of BlockShaftWallBox.GetDrops dropped).
  [Fact]
  public void A_parted_box_of_every_wall_gives_its_parts() {
    int id = 30_000;
    foreach (
      string code in new[]
      {
        "cast-wallbox-main",
        "bearing-plain",
        "metalbit-castiron",
      }
    )
      if (World.World.GetItem(new AssetLocation($"iiex:{code}")) == null)
        World.RegisterItem($"iiex:{code}");
    var wrong = new List<string>();
    string[] skins = [.. BlockAxleWall.Bricks, .. BlockAxleWall.Rocks];

    foreach (string skin in skins) {
      Known(WallOf(skin), ref id);
      BlockPos pos = Set(Code(skin, "x"), Origin());
      var shaft = (BlockEntityCastIronShaft)World.Accessor.GetBlockEntity(pos);
      shaft.Strain = 1f;
      shaft.Part();

      string[] got =
      [
        .. World
          .GetBlock(pos)
          .GetDrops(World.World, pos, null)
          .Select(d => $"{d.StackSize} {d.Collectible.Code}"),
      ];

      string[] due =
      [
        $"1 {WallOf(skin)}",
        "1 iiex:cast-wallbox-main",
        "1 iiex:bearing-plain",
        "103 iiex:metalbit-castiron",
      ];
      if (!got.SequenceEqual(due))
        wrong.Add($"{skin}: {string.Join(", ", got)}");
    }

    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  #endregion

  #region Recipe

  private static IEnumerable<JToken> Recipes() =>
    EnergyRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Where(r =>
        ((string?)r["name"] ?? "").StartsWith("Main Through-Wall Box")
      );

  // Fails when a tool, the wall block, the casting, the bearing or the shaft is dropped from a recipe, or the output
  // stops being the z form.
  [Fact]
  public void Main_box_recipe_pays_the_bill() {
    JToken[] recipes = [.. Recipes()];

    Assert.Equal(4, recipes.Length);
    foreach (JToken recipe in recipes) {
      var ingredients = (JObject)recipe["ingredients"]!;
      string[] keys =
      [
        .. ((string)recipe["ingredientPattern"]!)
          .Where(char.IsLetter)
          .Select(c => c.ToString())
          .Order(),
      ];
      Assert.Equal(new[] { "B", "C", "E", "H", "S", "W" }, keys);
      Assert.Equal(
        "iiex:cast-wallbox-main",
        (string)ingredients["E"]!["code"]!
      );
      Assert.Equal(1, (int)ingredients["E"]!["quantity"]!);
      Assert.Equal(
        "iiex:mpenergy-shaft-main-ns",
        (string)ingredients["S"]!["code"]!
      );
      Assert.Equal(1, (int)ingredients["S"]!["quantity"]!);
      Assert.Equal(1, (int)ingredients["B"]!["quantity"]!);
      Assert.EndsWith("-ns", (string)recipe["output"]!["code"]!);
    }
  }

  // Fails when the seat takes the plain bearing only, so a ball bearing no longer pays it.
  [Fact]
  public void Plain_or_ball_bearing_takes_the_seat() {
    foreach (JToken recipe in Recipes()) {
      string code = (string)recipe["ingredients"]!["B"]!["code"]!;

      Assert.True(WildcardUtil.Match(code, "iiex:bearing-plain"));
      Assert.True(WildcardUtil.Match(code, "iiex:bearing-ball"));
    }
  }

  #endregion

  #region Textures

  // Fails when a texture code a placed shape uses is missing from the block's texture map, or maps to a file other
  // than the one the shape and the held casting give it, so the turning shaft is meshed from the wrong atlas entry.
  [Fact]
  public void Every_code_the_placed_shapes_use_resolves_as_the_held_casting_does() {
    JObject held = Shape("castiron/item/cast-wallbox-main");
    string castIron = (string)held["textures"]!["cast-iron1"]!;
    int checkedCodes = 0;

    foreach (ExBlockDef def in BlockShaftWallBox.Definitions("iiex")) {
      JObject json = def.ToJson();
      var map = ((JObject)json["textures"]!)
        .Properties()
        .Concat(((JObject?)json["texturesByType"]?["*"])?.Properties() ?? [])
        .ToDictionary(p => p.Name, p => (string)p.Value["base"]!);
      foreach (
        string shapeName in json["shapebytype"]!
          .Values<JProperty>()
          .Select(p => ((string)p.Value["base"]!).Split(':')[1])
          .Distinct()
      ) {
        JObject shape = Shape(shapeName);
        foreach (string code in Codes(shape["elements"]!)) {
          Assert.True(
            map.TryGetValue(code, out string? file),
            $"{json["code"]}: {shapeName} uses #{code}, the block's textures have no such code"
          );
          string expected =
            code == "cast-iron1" ? castIron
            : code == "wall" ? file!
            : (string)shape["textures"]![code]!;
          Assert.Equal(expected, file);
          checkedCodes++;
        }
      }
    }

    Assert.True(checkedCodes > 0, "no texture code was checked");
  }

  private static JObject Shape(string name) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", name + ".json")
      )
    );

  private static IEnumerable<string> Codes(JToken elements) =>
    elements
      .SelectMany(e =>
        ((JObject?)e["faces"])
          ?.Properties()
          .Select(f => (string)f.Value["texture"]!)
        ?? []
      )
      .Concat(elements.SelectMany(e => Codes(e["children"] ?? new JArray())))
      .Select(t => t.TrimStart('#'))
      .Distinct();

  #endregion
}
