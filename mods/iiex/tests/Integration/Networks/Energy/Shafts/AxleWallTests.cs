using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Recipes.Grid.Networks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The timber through-wall box in the loaded game: its states, its place on the vanilla axle network, the
/// stand an axle beside it leaves out, the room it seals, its placement, its recipe and its lang rows.</summary>
[Collection(ItemViewsCollection.Name)]
public class AxleWallTests : IClassFixture<AxleWallWorld> {
  public AxleWallTests(AxleWallWorld shared) {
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
    return new BlockPos(100 + row * 12, 100, 100);
  }

  private Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private BlockPos Set(string code, BlockPos pos) {
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  private BEBehaviorMPBase Mp(BlockPos pos) =>
    World.GetBlockEntity(pos)!.GetBehavior<BEBehaviorMPBase>();

  private void Run(int seconds) {
    for (int i = 0; i < seconds * 50; i++)
      World.AdvanceBlockEntityTime(20);
  }

  #region States and lang

  // Fails when a skin loses a wall material, a rotation or a state group, or a skin is dropped.
  [Fact]
  public void The_box_defines_one_hundred_thirty_eight_states() {
    int[] perSkin =
    [
      .. BlockAxleWall
        .Definitions("iiex")
        .Select(def => DefinitionCodes.Expand(def).Count()),
    ];

    Assert.Equal(new[] { 27, 60, 51 }, perSkin);
    Assert.Equal(138, perSkin.Sum());
  }

  // Fails when an en, ru or uk row for the box or its refusal is dropped or renamed.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_locale_names_the_box_and_its_refusal(string locale) {
    var rows = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    );

    foreach (
      string key in new[]
      {
        "block-woodenaxlewall-*",
        "blockdesc-woodenaxlewall-*",
        $"game:placefailure-{BlockAxleWall.MpEnergyRefusal}",
      }
    )
      Assert.False(
        string.IsNullOrWhiteSpace((string?)rows[key]),
        $"{locale} has no row {key}"
      );
  }

  #endregion

  #region Network

  // Fails when the box's code stops beginning woodenaxlewall, so vanilla judges it by its neighbours and breaks it
  // in the open.
  [Theory]
  [InlineData("ns")]
  [InlineData("we")]
  [InlineData("ud")]
  public void Timber_box_never_drops_for_want_of_support(string rotation) {
    BlockPos pos = Set($"iiex:woodenaxlewall-red-{rotation}", Origin());
    BlockPos bare = Set("game:woodenaxle-ns", Origin());

    foreach (BlockPos at in new[] { pos, bare })
      World.GetBlock(at).OnNeighbourBlockChange(World.World, at, at.UpCopy());

    Assert.Equal($"woodenaxlewall", World.GetBlock(pos).FirstCodePart());
    Assert.NotEqual(0, World.GetBlock(pos).BlockId);
    Assert.Equal(0, World.GetBlock(bare).BlockId);
  }

  // Fails when the box stops presenting a connector on its axis faces, so the axles beside it join no network with it.
  [Fact]
  public void Timber_box_carries_vanilla_axle_torque() {
    BlockPos box = Set("iiex:woodenaxlewall-red-we", Origin());
    BlockPos west = Set("game:woodenaxle-we", box.WestCopy());
    BlockPos east = Set("game:woodenaxle-we", box.EastCopy());
    BlockPos rotor = Set("game:creativerotor-east", east.EastCopy());

    Run(20);

    BEBehaviorMPBase wheel = Mp(rotor);
    Assert.Same(wheel.Network, Mp(east).Network);
    Assert.Same(wheel.Network, Mp(box).Network);
    Assert.Same(wheel.Network, Mp(west).Network);
    Assert.True(wheel.Network.Speed > 0.01f, "the network turns");
    Assert.Equal(0.0005f, Mp(box).GetResistance());
  }

  // Fails when the box's code stops beginning woodenaxlewall, so IsAttachedToBlock judges it by neighbours and the
  // axle beside it draws a stand at that end.
  [Fact]
  public void Axle_beside_the_box_draws_no_stand_at_that_end() {
    BlockPos box = Set("iiex:woodenaxlewall-red-we", Origin());
    BlockPos axle = Set("game:woodenaxle-we", box.WestCopy());
    BlockPos bareBox = Set("game:woodenaxle-we", Origin());
    BlockPos bareAxle = Set("game:woodenaxle-we", bareBox.WestCopy());

    Assert.False(RequiresStand(axle, 1));
    Assert.True(RequiresStand(bareAxle, 1));
    Assert.True(RequiresStand(axle, -1));
  }

  private bool RequiresStand(BlockPos axle, int dx) =>
    (bool)
      ReflectionHelpers.Invoke(
        Mp(axle),
        "RequiresStand",
        World.World,
        axle,
        new Vec3i(dx, 0, 0)
      )!;

  #endregion

  #region Sealing

  // Fails when one face of the box loses sidesolid, so the room's wall leaks there, or when the brick skin takes the
  // wood material, so it keeps heat as planks do.
  [Theory]
  [InlineData("red", -1)]
  [InlineData("granite", -1)]
  [InlineData("oak", 1)]
  public void Timber_box_seals_a_room(string skin, int retention) {
    BlockPos origin = Origin();
    for (int x = 0; x < 3; x++)
      for (int y = 0; y < 3; y++)
        for (int z = 0; z < 3; z++)
          if (x != 1 || y != 1 || z != 1)
            Set($"iiex:woodenaxlewall-{skin}-ns", origin.AddCopy(x, y, z));
    BlockPos inside = origin.AddCopy(1, 1, 1);

    Room room = World
      .Api.ModLoader.GetModSystem<RoomRegistry>()!
      .GetRoomForPosition(inside);

    Assert.Equal(0, room.ExitCount);
    foreach (BlockFacing face in BlockFacing.ALLFACES)
      Assert.Equal(
        retention,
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

  private (string Failure, bool Placed) Place(
    Block box,
    BlockPos pos,
    BlockFacing face,
    Vec3d eye
  ) {
    var player = World.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(eye.X, eye.Y, eye.Z);
    string failure = "";
    bool placed = box.TryPlaceBlock(
      World.World,
      player.Player,
      new ItemStack(box),
      new BlockSelection {
        Position = pos.Copy(),
        Face = face,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      ref failure
    );
    return (failure, placed);
  }

  private static Vec3d Beside(BlockPos pos, double dx, double dy, double dz) =>
    new(pos.X + 0.5 + dx, pos.Y + 0.5 + dy, pos.Z + 0.5 + dz);

  // Fails when the look no longer picks the axis: ud past 45 degrees, else ns or we by the horizontal facing.
  [Theory]
  [InlineData(0.0, 0.0, 3.0, "ns")]
  [InlineData(3.0, 0.0, 0.0, "we")]
  [InlineData(0.5, 3.0, 0.0, "ud")]
  [InlineData(0.0, -3.0, 0.5, "ud")]
  public void The_box_takes_its_axis_from_the_look(
    double dx,
    double dy,
    double dz,
    string axis
  ) {
    BlockPos pos = Origin();

    (string failure, bool placed) = Place(
      Get("iiex:woodenaxlewall-red-ud"),
      pos,
      BlockFacing.UP,
      Beside(pos, dx, dy, dz)
    );

    Assert.True(placed, failure);
    Assert.Equal(
      "iiex:woodenaxlewall-red-" + axis,
      World.GetBlock(pos).Code.ToString()
    );
  }

  // Fails when the placement ignores a vanilla mechanical neighbour presenting a connector, and turns the box by
  // the look instead.
  [Fact]
  public void The_box_takes_its_axis_from_a_vanilla_neighbour() {
    BlockPos pos = Origin();
    Set("game:woodenaxle-we", pos.EastCopy());

    (string failure, bool placed) = Place(
      Get("iiex:woodenaxlewall-red-ud"),
      pos,
      BlockFacing.UP,
      Beside(pos, 0, 0, 3)
    );

    Assert.True(placed, failure);
    Assert.Equal(
      "iiex:woodenaxlewall-red-we",
      World.GetBlock(pos).Code.ToString()
    );
  }

  // Fails when the refusal is dropped, so the box is placed against a cast iron shaft the networks never couple.
  [Fact]
  public void Timber_box_refuses_an_mpshaft_shaft() {
    BlockPos pos = Origin();
    Set("iiex:mpenergy-shaft-main-we", pos.EastCopy());

    (string failure, bool placed) = Place(
      Get("iiex:woodenaxlewall-red-ud"),
      pos,
      BlockFacing.UP,
      Beside(pos, 3, 0, 0)
    );

    Assert.False(placed);
    Assert.Equal(BlockAxleWall.MpEnergyRefusal, failure);
    Assert.Equal(0, World.GetBlock(pos).BlockId);
  }

  // Fails when the refusal judges the box by the look instead of the axis a vanilla neighbour gives it, so a shaft
  // on that axis is met unseen.
  [Fact]
  public void Timber_box_refuses_by_the_axis_a_vanilla_neighbour_gives() {
    BlockPos pos = Origin();
    Set("game:woodenaxle-we", pos.EastCopy());
    Set("iiex:mpenergy-shaft-main-we", pos.WestCopy());

    (string failure, bool placed) = Place(
      Get("iiex:woodenaxlewall-red-ud"),
      pos,
      BlockFacing.UP,
      Beside(pos, 0, 0, 3)
    );

    Assert.False(placed);
    Assert.Equal(BlockAxleWall.MpEnergyRefusal, failure);
  }

  // Fails when the refusal reaches a box whose axis does not meet the shaft's connector.
  [Fact]
  public void Timber_box_beside_a_shaft_off_its_axis_is_placed() {
    BlockPos pos = Origin();
    Set("iiex:mpenergy-shaft-main-we", pos.EastCopy());

    (string failure, bool placed) = Place(
      Get("iiex:woodenaxlewall-red-ud"),
      pos,
      BlockFacing.UP,
      Beside(pos, 0, 0, 3)
    );

    Assert.True(placed, failure);
    Assert.Equal(
      "iiex:woodenaxlewall-red-ns",
      World.GetBlock(pos).Code.ToString()
    );
  }

  // Fails when a turned box drops a form that cannot be placed back as the same wall material.
  [Theory]
  [InlineData("red")]
  [InlineData("granite")]
  [InlineData("oak")]
  public void The_box_drops_its_ud_form(string skin) {
    BlockPos pos = Set($"iiex:woodenaxlewall-{skin}-we", Origin());

    ItemStack[] drops = World
      .GetBlock(pos)
      .GetDrops(World.World, pos, World.Player().Player);

    Assert.Equal(
      new[] { $"iiex:woodenaxlewall-{skin}-ud" },
      drops.Select(d => d.Collectible.Code.ToString())
    );
  }

  #endregion

  #region Recipe

  private static IEnumerable<JToken> Recipes() =>
    EnergyRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Where(r =>
        ((string?)r["name"] ?? "").StartsWith("Timber Through-Wall Box")
      );

  // Fails when a brick route or its count is lost, a fat returns to the bill, or the axle, the planks' count or a wall item is dropped from a recipe, or the output stops
  // being the ud form.
  [Fact]
  public void Timber_box_recipe_pays_the_bill() {
    JToken[] recipes = [.. Recipes()];

    Assert.Equal(7, recipes.Length);
    Assert.Equal(
      [
        ("game:burnedbrick-*", 2),
        ("game:burnedbrick-fire", 2),
        ("game:refractorybrick-fired-*", 2),
        ("iiex:slagbrick", 4),
      ],
      recipes
        .Select(r => r["ingredients"]!["W"]!)
        .Select(w => ((string)w["code"]!, (int?)w["quantity"] ?? 1))
        .Where(w => w.Item1.Contains("brick"))
    );
    foreach (JToken recipe in recipes) {
      var ingredients = (JObject)recipe["ingredients"]!;
      string pattern = (string)recipe["ingredientPattern"]!;
      string[] keys =
      [
        .. pattern.Where(char.IsLetter).Select(c => c.ToString()).Order(),
      ];
      Assert.Equal(
        ingredients.ContainsKey("M")
          ? new[] { "A", "C", "H", "M", "P", "W" }
          : new[] { "A", "C", "H", "P", "W" },
        keys
      );
      Assert.Equal("game:plank-*", (string)ingredients["P"]!["code"]!);
      Assert.Equal(4, (int)ingredients["P"]!["quantity"]!);
      Assert.Equal("game:woodenaxle-ud", (string)ingredients["A"]!["code"]!);
      Assert.EndsWith("-ud", (string)recipe["output"]!["code"]!);
    }
  }

  #endregion
}

/// <summary>The loaded game with the axle, shaft and wall box blocks, mechanical power and rooms started, shared by
/// every test of a class.</summary>
public sealed class AxleWallWorld : IDisposable {
  public TestWorld World { get; }

  public AxleWallWorld() {
    TestWorld world = ItemViewsCollection.LoadIiex();
    foreach (
      Block block in world.World.Blocks.Where(b =>
        b?.Code?.Path.StartsWith("woodenaxle") == true
        || b?.Code?.ToString().StartsWith("iiex:mpenergy-shaft") == true
        || b?.Code?.ToString().StartsWith("iiex:castiron-wallboxmain") == true
      )
    ) {
      foreach (BlockDropItemStack drop in block.Drops ?? [])
        drop.Resolve(world.World, "AxleWallTests", block.Code);
      block.OnLoadedNative(world.Api);
    }
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    world
      .Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>(),
        Arg.Any<double>()
      )
      .Returns(_ => new ClimateCondition { Temperature = 20 });
    var rooms = new RoomRegistry();
    world.Mods.Register(rooms);
    rooms.Start(world.Api);
    World = world;
  }

  public void Dispose() {
    World.Dispose();
    ItemViewsCollection.Reseed();
  }
}
