using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Aiming a diagram at a dug pit: the form the pit's extent and depth pick, the refusal that names
/// the nearest form and its red cells, and the click that pays the first course of sand.</summary>
[Collection("RccSettings")]
public class FlaskPitTests {
  private static readonly BlockPos Origin = SandBedBoxesTests.Origin;

  internal const string FloorDiagram = "iiex:diagram-molten-smallflask";
  private const string BedDiagram = "iiex:diagram-molten-sandbed";
  private const string FloorName = "iiex:flaskpit-form-floorflask";

  internal static (TestWorld World, TestPlayer Player) Stand() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    foreach (
      DefinitionCodes.Registered variant in DefinitionCodes.Expand(
        BlockSandCastingFloorFlask.Definitions("iiex").Single()
      )
    )
      world.DefineBlock(
        BlockSandCastingFloorFlask.Definitions("iiex").Single(),
        variant
      );
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    IndustryModule.RegisterNetworkTypes(world.Networks);
    foreach (
      ExBlockDef def in BlockMoltenCanal
        .Definitions("iiex")
        .Concat(BlockSandCastingLongFlask.Definitions("iiex"))
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (
          variant.Code.Contains("-red-", System.StringComparison.Ordinal)
          || variant.Code.Contains(
            "-longflask-fire-",
            System.StringComparison.Ordinal
          )
        )
          world.DefineBlock(def, variant);
    Block sand = TestBlocks.Configure(
      new Block(),
      "game:sand-andesite",
      9091,
      ("rock", "andesite")
    );
    sand.StorageFlags |= EnumItemStorageFlags.Offhand;
    world.Register(sand);
    Block granite = TestBlocks.Configure(
      new Block(),
      "game:sand-granite",
      9092,
      ("rock", "granite")
    );
    granite.StorageFlags |= EnumItemStorageFlags.Offhand;
    world.Register(granite);
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(Origin.X + 0.5, Origin.Y + 0.5, Origin.Z - 3.5);
    return (world, player);
  }

  /// <summary>Stone over a 17 by 17 square, <paramref name="depth"/> layers above the floor layer's
  /// support, with a rectangle of air dug from the origin.</summary>
  private static void Dig(
    TestWorld world,
    int across,
    int along,
    int depth = 1,
    params (int X, int Z)[] left
  ) {
    Block stone = SandBedPit.Solid(world, "game:rock-granite", 9090);
    for (int x = -8; x <= 8; x++)
      for (int z = -8; z <= 8; z++)
        for (int y = -1; y < depth; y++)
          world.Place(Origin.AddCopy(x, y, z), stone);
    for (int x = 0; x < across; x++)
      for (int z = 0; z < along; z++)
        for (int y = 0; y < depth; y++)
          if (!left.Contains((x, z)))
            world.Place(Origin.AddCopy(x, y, z), world.Air);
  }

  private static BlockSelection Aim() =>
    new() {
      Position = Origin.DownCopy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

  private static void Sand(
    TestPlayer player,
    int count,
    string rock = "andesite"
  ) =>
    player.HoldOffHand(
      new ItemStack(
        player.Player.Entity.World.GetBlock(
          new AssetLocation("game:sand-" + rock)
        ),
        count
      )
    );

  private static PitForm Row3x2(PitForm like) =>
    like with {
      Name = "floorflask3x2",
      Width = 2,
      Length = 3,
      Cells =
      [
        .. new[] { 0, 1, 2 }.SelectMany(x =>
          new[] { 0, 1 }.Select(z => new Vec3i(-x, 0, z))
        ),
      ],
    };

  // Fails when a form's diagram or member is swapped or the pit's extent is not read (the floor flask's pit is not what its
  // diagram places), and when the pit flask's depth is not compared (the 2 by 2 pit three deep reads as the floor flask).
  [Theory]
  [InlineData(FloorDiagram, 2, 2, 1, "iiex:casting-floorflask-floor-")]
  [InlineData(FloorDiagram, 2, 2, 3, "iiex:casting-floorflask-pit-")]
  [InlineData(BedDiagram, 4, 6, 1, "iiex:casting-sandbed-")]
  [InlineData(FloorDiagram, 2, 5, 1, "iiex:casting-longflask-fire-")]
  public void Each_form_is_picked_by_its_diagram_and_its_pit(
    string diagram,
    int across,
    int along,
    int depth,
    string member
  ) {
    var (world, player) = Stand();
    Dig(world, across, along, depth);
    Sand(player, 30);

    PitVerdict verdict = ItemDiagram.Read(
      world.World,
      player.Player,
      diagram,
      Aim()
    )!;

    Assert.True(verdict.Fits);
    Assert.StartsWith(member, verdict.Match!.Form.Member.Replace("{side}", ""));
    Assert.Equal(across * along, verdict.Shape.Floor.Count);
    Assert.True(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        diagram,
        Aim(),
        out string failure,
        out _
      ),
      failure
    );
    Assert.StartsWith(
      member,
      world.GetBlock(verdict.Match.Origin).Code.ToString()
    );
  }

  // Fails when the bed's pit is read against the floor flask's diagram, or the other way: a 4 by 6 pit is
  // red at the floor flask's diagram.
  [Fact]
  public void A_pit_of_the_other_forms_extent_is_refused_at_this_diagram() {
    var (world, player) = Stand();
    Dig(world, 4, 6);
    Sand(player, 30);

    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      )
    );
    Assert.Equal(ItemDiagram.MisfitCode, failure);
    Assert.Equal(0, world.GetBlock(Origin).Id);
  }

  private static Block Canal(TestWorld world) {
    Block canal = TestBlocks.Configure(
      new Block(),
      "iiex:molten-canal-stub-we",
      9092
    );
    canal.SideSolid = new SmallBoolArray(0);
    world.Register(canal);
    return canal;
  }

  // Fails when a canal beside the footprint is accepted on a face the station does not declare.
  [Fact]
  public void A_canal_beside_the_pit_is_accepted_only_on_a_declared_face() {
    var (world, _) = Stand();
    Dig(world, 1, 1);
    world.Place(Origin.NorthCopy(), Canal(world));
    IReadOnlyCollection<Vec3i> cells = [new Vec3i(0, 0, 0)];
    LaunderFace north = new(new Vec3i(0, 0, 0), BlockFacing.NORTH);
    LaunderFace south = new(new Vec3i(0, 0, 0), BlockFacing.SOUTH);
    LaunderFace northFromAnotherCell = new(
      new Vec3i(0, 0, 1),
      BlockFacing.NORTH
    );

    Assert.True(
      PitCheck.Fits(world.World.BlockAccessor, Origin, cells, 0, false, [north])
    );
    Assert.True(
      PitCheck.Fits(world.World.BlockAccessor, Origin, cells, 0, false)
    );
    Assert.False(
      PitCheck.Fits(world.World.BlockAccessor, Origin, cells, 0, false, [south])
    );
    Assert.False(
      PitCheck.Fits(
        world.World.BlockAccessor,
        Origin,
        cells,
        0,
        false,
        [northFromAnotherCell]
      )
    );
  }

  // Fails when the floor flask's pit is read without its flask's launder faces: the verdict then stays on the first
  // turn and the canal's wall is on none of that turn's faces.
  [Fact]
  public void A_canal_beside_a_dug_floor_flask_pit_is_green_by_turning_the_flask_to_it() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    Sand(player, 30);
    Block canal = Canal(world);
    PitVerdict plain = ItemDiagram.Read(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    )!;
    PitMatch match = plain.Match!;
    BlockFacing runner = BlockEntitySandStation
      .LaunderFacesOf(
        world.World.GetBlock(
          new AssetLocation($"iiex:casting-floorflask-floor-{match.Side}")
        )
      )[0]
      .Facing;
    BlockFacing other = BlockFacing.HORIZONTALS.First(f =>
      f != runner && !plain.Shape.Floor.Contains(match.Origin.AddCopy(f))
    );

    world.Place(match.Origin.AddCopy(runner), canal);
    Assert.True(
      ItemDiagram.Read(world.World, player.Player, FloorDiagram, Aim())!.Fits
    );

    world.Place(
      match.Origin.AddCopy(runner),
      SandBedPit.Solid(world, "game:rock-granite", 9090)
    );
    BlockPos wall = match.Origin.AddCopy(other);
    world.Place(wall, canal);
    PitVerdict turned = ItemDiagram.Read(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    )!;
    Assert.True(turned.Fits);
    Assert.Contains(
      wall,
      BlockEntitySandStation
        .LaunderFacesOf(
          world.World.GetBlock(
            new AssetLocation(
              $"iiex:casting-floorflask-floor-{turned.Match!.Side}"
            )
          )
        )
        .Select(f =>
          turned
            .Match.Origin.AddCopy(f.Offset.X, f.Offset.Y, f.Offset.Z)
            .AddCopy(f.Facing)
        )
    );
  }

  private static IEnumerable<BlockPos> OuterWalls(PitVerdict plain) =>
    plain
      .Shape.Floor.SelectMany(c =>
        BlockFacing.HORIZONTALS.Select(f => c.AddCopy(f))
      )
      .Where(c => !plain.Shape.Floor.Contains(c))
      .Distinct();

  // Fails when a turn's launder face loses either of its two cells: a canal on that cell's wall is red in every turn, so
  // fewer than the eight outer cells fit. Fails when the floor flask takes a face on a third wall again.
  [Fact]
  public void A_canal_on_a_dug_floor_flask_pit_fits_at_each_of_its_eight_outer_cells() {
    var (first, firstPlayer) = Stand();
    Dig(first, 2, 2);
    Sand(firstPlayer, 5);
    BlockPos[] walls =
    [
      .. OuterWalls(
        ItemDiagram.Read(first.World, firstPlayer.Player, FloorDiagram, Aim())!
      ),
    ];
    Assert.Equal(8, walls.Length);

    int fitting = 0;
    foreach (BlockPos wall in walls) {
      var (world, player) = Stand();
      Dig(world, 2, 2);
      Sand(player, 30);
      world.Place(wall, Canal(world));
      if (
        ItemDiagram.Read(world.World, player.Player, FloorDiagram, Aim())!.Fits
      )
        fitting++;
    }

    Assert.Equal(8, fitting);
  }

  // Fails when Judge returns the first side that fits the footprint though it is red: a canal on the wall of
  // another turn's launder face keeps the preview red while that turn fits.
  [Fact]
  public void A_canal_on_the_runner_wall_of_another_turn_is_green_in_that_turn() {
    var (first, firstPlayer) = Stand();
    Dig(first, 2, 2);
    Sand(firstPlayer, 5);
    PitVerdict plain = ItemDiagram.Read(
      first.World,
      firstPlayer.Player,
      FloorDiagram,
      Aim()
    )!;
    List<BlockPos> walls =
    [
      .. plain
        .Shape.Floor.SelectMany(c =>
          BlockFacing.HORIZONTALS.Select(f => c.AddCopy(f))
        )
        .Where(c => !plain.Shape.Floor.Contains(c))
        .Distinct(),
    ];

    List<PitVerdict> verdicts = [];
    foreach (BlockPos wall in walls) {
      var (world, player) = Stand();
      Dig(world, 2, 2);
      Sand(player, 30);
      world.Place(wall, Canal(world));
      verdicts.Add(
        ItemDiagram.Read(world.World, player.Player, FloorDiagram, Aim())!
      );
    }

    Assert.Contains(
      verdicts,
      v => v.Fits && v.Match!.Side != plain.Match!.Side
    );
  }

  // Fails when the table is not read through the forms argument: a 3 by 2 pit stays red once a row of its
  // size is added. Fails when the pit's depth is not compared: a 2 by 2 pit two deep is green.
  [Fact]
  public void A_pit_size_absent_from_the_table_is_red_until_a_row_is_added() {
    var (world, player) = Stand();
    Dig(world, 3, 2);
    PitForm floor = FlaskPits.Of(world.World).Single(f => f.Name == FloorName);

    PitVerdict without = ItemDiagram.Read(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    )!;
    PitVerdict with = ItemDiagram.Read(
      world.World,
      player.Player,
      FloorDiagram,
      Aim(),
      [.. FlaskPits.Of(world.World), Row3x2(floor)]
    )!;

    Assert.False(without.Fits);
    Assert.Null(without.Match);
    Assert.Equal(2, without.Red.Count);
    Assert.True(with.Fits);
    Assert.Equal("floorflask3x2", with.Match!.Form.Name);
  }

  private static Block PitBlock(
    TestWorld world,
    string code,
    int id,
    JObject attributes
  ) {
    Block block = TestBlocks.Configure(new Block(), code, id);
    block.Attributes = new JsonObject(attributes);
    world.Register(block);
    return block;
  }

  private static JObject Pit(string diagram) =>
    new() { ["diagram"] = diagram, ["sand"] = 1 };

  // Fails when a pit is read from a list and not from the loaded blocks: another mod's flask is no form.
  [Fact]
  public void A_block_that_names_a_pit_is_a_form_of_its_diagram() {
    var (world, player) = Stand();
    ExBlockDef theirs = BlockSandCastingFloorFlask
      .Definitions("other")
      .Single();
    foreach (
      DefinitionCodes.Registered variant in DefinitionCodes.Expand(theirs)
    )
      world.DefineBlock(theirs, variant);
    Dig(world, 2, 2);

    PitVerdict? verdict = ItemDiagram.Read(
      world.World,
      player.Player,
      "other:diagram-molten-smallflask",
      Aim()
    );

    Assert.NotNull(verdict);
    Assert.True(verdict.Fits);
    Assert.StartsWith(
      "other:casting-floorflask-floor-",
      verdict.Match!.Form.Member
    );
  }

  // Fails when AssetsFinalize does not read the pits, when a second block of one pit is kept, or when the order the
  // blocks are registered in decides which stands.
  [Fact]
  public void Two_blocks_naming_one_pit_warn_at_load_and_the_first_by_code_stands() {
    var world = new TestWorld();
    PitBlock(
      world,
      "test:crate-b",
      9093,
      new() { ["pit"] = Pit("test:diagram-crate") }
    );
    PitBlock(
      world,
      "test:crate-a",
      9094,
      new() { ["pit"] = Pit("test:diagram-crate") }
    );
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "pitprobe" }
    );
    var system = new IronIndustryExpandedModSystem();
    ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);
    world.Log.Expect(EnumLogType.Warning, "name the same pit");

    system.AssetsFinalize(world.Api);

    string warning = Assert.Single(
      world.Log.Warnings,
      w => w.Contains("name the same pit")
    );
    Assert.Contains("test:crate-a and test:crate-b", warning);
    Assert.Equal(
      "test:crate-a",
      Assert.Single(FlaskPits.Of(world.World)).Member
    );
  }

  // Fails when a pit that lacks its diagram or its sand is loaded as a form, or the warning does not name the
  // block and the key.
  [Theory]
  [InlineData("diagram", "diagam")]
  [InlineData("sand", "snad")]
  public void A_pit_that_lacks_a_key_is_left_out_and_named(
    string key,
    string misspelt
  ) {
    var world = new TestWorld();
    JObject pit = Pit("test:diagram-crate");
    pit[misspelt] = pit[key];
    pit.Remove(key);
    PitBlock(world, "test:crate", 9093, new() { ["pit"] = pit });
    world.Log.Expect(EnumLogType.Warning, "names a pit without");

    Assert.Empty(FlaskPits.Of(world.World));

    Assert.Contains(
      $"test:crate names a pit without {key};",
      Assert.Single(world.Log.Warnings)
    );
  }

  // Fails when a pit without a name does not take its station kind's (the first row), or one with no station kind
  // does not take its block's (the second).
  [Theory]
  [InlineData("floorflask", "iiex:castingstation-floorflask")]
  [InlineData(null, "test:block-crate")]
  public void A_pit_without_a_name_is_named_by_its_station_kind_else_its_block(
    string? station,
    string name
  ) {
    var world = new TestWorld();
    var attributes = new JObject { ["pit"] = Pit("test:diagram-crate") };
    if (station != null)
      attributes["sandStation"] = new JObject { ["station"] = station };
    PitBlock(world, "test:crate", 9093, attributes);

    Assert.Equal(name, Assert.Single(FlaskPits.Of(world.World)).Name);
  }

  // Fails when a sided block's own name is looked up by the exact key alone: the refusals and the held text then
  // show the code of a block that a wildcard lang entry names.
  [Fact]
  public void A_sided_block_named_by_a_wildcard_key_reads_by_that_name() {
    var (world, player) = Stand();
    ExBlockDef theirs = BlockSandCastingFloorFlask
      .Definitions("other")
      .Single();
    foreach (
      DefinitionCodes.Registered variant in DefinitionCodes.Expand(theirs)
    )
      world.DefineBlock(theirs, variant);
    foreach (
      Block block in world.World.Blocks.Where(b => b?.Code?.Domain == "other")
    ) {
      var attributes = (JObject)block.Attributes.Token.DeepClone();
      ((JObject)attributes["pit"]!).Remove("name");
      attributes.Remove("sandStation");
      block.Attributes = new JsonObject(attributes);
    }
    const string diagram = "other:diagram-molten-smallflask";
    const string name = "Their flask";

    var lang = Substitute.For<ITranslationService>();
    lang.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci =>
        ci.Arg<object[]>() is { Length: 4 } args
          ? args[3].ToString()
          : ci.Arg<string>()
      );
    lang.GetMatching(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci =>
        ci.Arg<string>().StartsWith("other:block-casting-floorflask-")
          ? name
          : ci.Arg<string>()
      );
    TestLang.Init();
    Lang.AvailableLanguages.TryGetValue("en", out ITranslationService? before);
    Lang.AvailableLanguages["en"] = lang;
    try {
      object[] Refusal(string code) {
        Assert.False(
          ItemDiagram.TryPlace(
            world.World,
            player.Player,
            diagram,
            Aim(),
            out string failure,
            out object[] args
          )
        );
        Assert.Equal(code, failure);
        return args;
      }

      Dig(world, 2, 2);
      object[] noSand = Refusal(ItemDiagram.NoSandCode);
      Sand(player, 30);
      Block arm = RealCanal(world, "we");
      world.Place(Origin.AddCopy(2, 0, 0), arm);
      world.Place(Origin.AddCopy(-1, 0, 0), arm);
      object[] canal = Refusal(ItemDiagram.BadCanalCode);
      Dig(world, 2, 2);
      world.Place(Origin.AddCopy(1, -1, 1), world.Air);
      object[] ground = Refusal(ItemDiagram.BadPitCode);
      Dig(world, 5, 5);
      object[] misfit = Refusal(ItemDiagram.MisfitCode);

      Assert.Multiple(
        () => Assert.Equal(name, noSand[1]),
        () => Assert.Equal(name, canal[0]),
        () => Assert.Equal(name, ground[0]),
        () => Assert.Equal($"{name}iiex:flaskpit-dig-or{name}", misfit[3]),
        () =>
          Assert.Equal(
            [name, name],
            ItemDiagram.HeldLines(world.World, diagram)
          )
      );
    } finally {
      if (before != null)
        Lang.AvailableLanguages["en"] = before;
      else
        Lang.AvailableLanguages.Remove("en");
    }
  }

  private static ItemDiagram Held(ICoreAPI api, TestPlayer player, string code) {
    var item = new ItemDiagram { Code = new AssetLocation(code) };
    ReflectionHelpers.SetField(item, "api", api);
    player.Hold(new ItemStack(item));
    return item;
  }

  // Fails when the held click does not take a diagram for one that plans a pit, so nothing is placed.
  [Fact]
  public void A_click_with_the_held_diagram_places_the_station() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    Sand(player, 2);
    BlockPos origin = ItemDiagram
      .Read(world.World, player.Player, FloorDiagram, Aim())!
      .Match!.Origin;
    ItemDiagram item = Held(world.Api, player, FloorDiagram);
    var handling = EnumHandHandling.NotHandled;

    item.OnHeldInteractStart(
      player.ActiveSlot,
      player.Entity,
      Aim(),
      null!,
      true,
      ref handling
    );

    Assert.Equal(EnumHandHandling.PreventDefault, handling);
    Assert.Equal(0, player.OffHandSlot.StackSize);
    Assert.StartsWith(
      "iiex:casting-floorflask-floor-",
      world.GetBlock(origin).Code.ToString()
    );
  }

  // Fails when the held tick makes no preview for a diagram that plans a pit, or makes one for a diagram that
  // plans none.
  [Theory]
  [InlineData(FloorDiagram, true)]
  [InlineData("iiex:diagram-molten-canal", false)]
  public void The_held_tick_tints_the_pit_of_a_diagram_that_plans_one(
    string code,
    bool tints
  ) {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    ItemDiagram item = Held(world.ClientApi, player, code);
    player.Player.CurrentBlockSelection.Returns(Aim());
    int slot = ExHighlightSlots.Reserve(
      "iiex:diagram-preview-" + item.Code.Path
    );

    item.OnHeldIdle(player.ActiveSlot, player.Entity);

    Assert.Equal(
      tints,
      world
        .ClientApi.World.ReceivedCalls()
        .Any(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.HighlightBlocks)
          && (int)c.GetArguments()[1]! == slot
        )
    );
  }

  // Fails when a depth miss reds the floor again: the 2 by 2 pit two deep tints nothing and the refusal reads the
  // pit's own depth.
  [Fact]
  public void A_pit_of_the_right_extent_and_the_wrong_depth_reds_nothing_and_is_refused() {
    var (world, player) = Stand();
    Dig(world, 2, 2, depth: 2);
    Sand(player, 30);

    var (change, refuse) = ItemDiagram.Preview(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    );
    Assert.Empty(change);
    Assert.Empty(refuse);
    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out object[] args
      )
    );
    Assert.Equal(ItemDiagram.MisfitCode, failure);
    Assert.Equal([2, 2, 2], args[..3]);
    Assert.Equal(0, world.GetBlock(Origin).Id);
  }

  private static int Count(string text, string part) =>
    text.Split(part).Length - 1;

  // Fails when the misfit line names the nearest form only, or a form of another diagram: the Flask Diagram's line
  // holds two extents, the second depth of the first and one join between the extents; the bed's holds its one pit.
  [Theory]
  [InlineData(FloorDiagram, 2, 1, 1, 1)]
  [InlineData(BedDiagram, 1, 0, 0, 0)]
  public void A_misfit_line_names_every_form_of_the_diagram_with_its_pit(
    string diagram,
    int extents,
    int more,
    int or,
    int joins
  ) {
    var (world, player) = Stand();
    Dig(world, 3, 3);
    Sand(player, 30);

    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        diagram,
        Aim(),
        out string failure,
        out object[] args
      )
    );

    Assert.Equal(ItemDiagram.MisfitCode, failure);
    Assert.Equal([3, 3, 1], args[..3]);
    string line = (string)args[3];
    Assert.Equal(extents, Count(line, "iiex:flaskpit-dig-first"));
    Assert.Equal(more, Count(line, "iiex:flaskpit-dig-next"));
    Assert.Equal(or, Count(line, "iiex:flaskpit-dig-or"));
    Assert.Equal(joins, Count(line, "iiex:flaskpit-dig-else"));
  }

  // Fails when the red cells leave out a cell the pit lacks: the one cell left standing is not named.
  [Fact]
  public void A_pit_off_by_one_cell_names_that_cell_red_and_refuses_the_click() {
    var (world, player) = Stand();
    Dig(world, 2, 2, left: (1, 1));
    Sand(player, 5);

    var (change, refuse) = ItemDiagram.Preview(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    );

    Assert.Empty(change);
    Assert.Equal([Origin.AddCopy(1, 0, 1)], refuse);
    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out object[] args
      )
    );
    Assert.Equal(ItemDiagram.MisfitCode, failure);
    Assert.Equal([2, 2, 1], args[..3]);
    Assert.Equal(5, player.OffHandSlot.Itemstack!.StackSize);
    Assert.Equal(0, world.GetBlock(Origin).Id);
  }

  // Fails when the ground refusal carries no form: the error then names neither the form nor its extent.
  [Fact]
  public void A_pit_with_a_hole_in_its_floor_names_the_form_it_lacks_ground_for() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    world.Place(Origin.AddCopy(1, -1, 1), world.Air);
    Sand(player, 30);

    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out object[] args
      )
    );

    Assert.Equal(ItemDiagram.BadPitCode, failure);
    Assert.Equal([Lang.Get("iiex:flaskpit-form-floorflask"), 2, 2, 1], args);
  }

  // Fails when the form is lined up at the pit's min corner only: a cell dug beside the pit's west side is
  // then not the one named red, and two correctly dug cells are.
  [Fact]
  public void A_cell_dug_on_the_min_side_is_the_one_red_cell() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    world.Place(Origin.AddCopy(-1, 0, 0), world.Air);
    Sand(player, 30);

    var (change, refuse) = ItemDiagram.Preview(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    );

    Assert.Empty(change);
    Assert.Equal([Origin.AddCopy(-1, 0, 0)], refuse);
  }

  // Fails when a closed room reads as a pit: its floor then tints red and the click answers with a misfit.
  [Fact]
  public void A_closed_room_reads_no_pit() {
    var (world, player) = Stand();
    Dig(world, 3, 3, depth: 3);
    for (int x = 0; x < 3; x++)
      for (int z = 0; z < 3; z++)
        world.Place(
          Origin.AddCopy(x, 3, z),
          SandBedPit.Solid(world, "game:rock-granite", 9090)
        );
    Sand(player, 30);

    Assert.Null(
      ItemDiagram.Read(world.World, player.Player, FloorDiagram, Aim())
    );
    var (change, refuse) = ItemDiagram.Preview(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    );
    Assert.Empty(change);
    Assert.Empty(refuse);
    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      )
    );
    Assert.Equal("", failure);
  }

  // Fails when the measuring cap is not taken from the table: a pit past the largest form's extent and ring
  // is then read as a pit.
  [Fact]
  public void A_pit_past_the_largest_form_with_its_ring_is_open_ground() {
    var (world, player) = Stand();
    Dig(world, 7, 8);
    Sand(player, 30);

    Assert.Equal(48, FlaskPits.MeasureCap(FlaskPits.Of(world.World)));
    Assert.Null(
      ItemDiagram.Read(world.World, player.Player, BedDiagram, Aim())
    );
  }

  // Fails when the green preview is not the pit's floor layer.
  [Fact]
  public void A_fitting_pit_previews_green_over_its_cells() {
    var (world, player) = Stand();
    Dig(world, 2, 2);

    var (change, refuse) = ItemDiagram.Preview(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    );

    Assert.Empty(refuse);
    Assert.Equal(4, change.Count);
    Assert.All(change, c => Assert.Equal(Origin.Y, c.Y));
  }

  // Fails when the green preview is the floor layer alone: a pit flask's three layers are then not all tinted.
  [Fact]
  public void A_fitting_pit_flask_pit_previews_green_over_every_layer_it_takes() {
    var (world, player) = Stand();
    Dig(world, 2, 2, depth: 3);

    var (change, refuse) = ItemDiagram.Preview(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    );

    Assert.Empty(refuse);
    Assert.Equal(FloorFlaskLayout.PitCellCount, change.Count);
    Assert.Equal(
      [Origin.Y, Origin.Y + 1, Origin.Y + 2],
      change.Select(c => c.Y).Distinct().Order().ToList()
    );
  }

  // Fails when the click pays nothing from the off hand, or takes the diagram from the main hand.
  [Fact]
  public void The_click_pays_the_whole_depth_from_the_off_hand_and_keeps_the_diagram() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    Sand(player, 3);
    var diagram = new ItemStack(
      new Item { Code = new AssetLocation("iiex:diagram-molten-smallflask") }
    );
    player.Hold(diagram);

    BlockPos at = ItemDiagram
      .Read(world.World, player.Player, FloorDiagram, Aim())!
      .Match!.Origin;

    Assert.True(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      ),
      failure
    );

    Assert.Equal(1, player.OffHandSlot.Itemstack!.StackSize);
    Assert.Same(diagram, player.ActiveSlot.Itemstack);
    Assert.True(
      world
        .GetBlockEntity(at)!
        .GetBehavior<ExRightClickConstructable>()!
        .IsComplete
    );
  }

  // Fails when a short stack places the station or takes sand: floor depth 1 of 2, pit depth 3 of 4, bed 23 of 24
  // are each refused with the count and the form in the message and the hand untouched.
  [Theory]
  [InlineData(FloorDiagram, 2, 2, 1, 1, 2)]
  [InlineData(FloorDiagram, 2, 2, 3, 3, 4)]
  [InlineData(BedDiagram, 4, 6, 1, 23, 24)]
  public void A_short_stack_is_refused_with_the_count_and_takes_nothing(
    string diagram,
    int across,
    int along,
    int depth,
    int held,
    int needed
  ) {
    var (world, player) = Stand();
    Dig(world, across, along, depth);
    Sand(player, held);

    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        diagram,
        Aim(),
        out string failure,
        out object[] args
      )
    );

    Assert.Equal(ItemDiagram.NoSandCode, failure);
    Assert.Equal(needed, args[0]);
    Assert.Equal(held, player.OffHandSlot.Itemstack!.StackSize);
    Assert.Equal(0, world.GetBlock(Origin).Id);
  }

  // Fails when the sand check is dropped: an empty off hand still places the flask.
  [Fact]
  public void An_empty_off_hand_refuses_the_click_for_sand() {
    var (world, player) = Stand();
    Dig(world, 2, 2);

    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      )
    );
    Assert.Equal(ItemDiagram.NoSandCode, failure);
    Assert.Equal(0, world.GetBlock(Origin).Id);
  }

  // Fails when the pit depth is .
  [Fact]
  public void The_pit_depth_is_placed_finished_for_four_sand() {
    var (world, player) = Stand();
    Dig(world, 2, 2, depth: 3);
    Sand(player, 30);

    PitMatch match = ItemDiagram
      .Read(world.World, player.Player, FloorDiagram, Aim())!
      .Match!;
    Assert.True(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      ),
      failure
    );

    var construction = world
      .GetBlockEntity(match.Origin)!
      .GetBehavior<ExRightClickConstructable>()!;
    Assert.StartsWith(
      "iiex:casting-floorflask-pit-",
      world.GetBlock(match.Origin).Code.ToString()
    );
    Assert.True(construction.IsComplete);
    Assert.Equal(0, construction.CurrentCompletedStage);
    Assert.Equal(26, player.OffHandSlot.Itemstack!.StackSize);
  }

  // Fails when a depth keeps stages or pays other than its whole sand: floor depth 2, pit depth 4, one stage each.
  [Fact]
  public void Each_depth_is_one_stage_paying_its_whole_sand() {
    JToken behaviors = BlockSandCastingFloorFlask
      .Definitions("iiex")
      .Single()
      .ToJson()["entityBehaviorsByType"]!;

    Assert.Equal([4], StageSand(behaviors["*-pit-*"]!));
    Assert.Equal([2], StageSand(behaviors["*-floor-*"]!));
  }

  private static List<int> StageSand(JToken behaviors) =>
    [
      .. behaviors.Single(b =>
        (string?)b["name"] == "ExRightClickConstructable"
      )["properties"]!["stages"]!.Select(stage =>
        (int)stage["requireStacks"]![0]!["quantity"]!
      ),
    ];

  // Fails when the station's rule takes a click no station verb answered.
  [Fact]
  public void A_floor_flask_leaves_a_stick_to_the_hand() {
    var (world, player) = Stand();
    BlockPos at = Place(world, player, FloorDiagram, 2, 2);
    var block = Assert.IsType<BlockSandCastingFloorFlask>(world.GetBlock(at));
    player.ActiveSlot.Itemstack = new ItemStack(
      world.RegisterItem("game:stick")
    );
    var click = new BlockSelection { Position = at.Copy() };

    Assert.False(block.OnBlockInteractStart(world.World, player.Player, click));
    Assert.False(
      ((IFillerInteractionTarget)block).OnFillerInteractStart(
        world.World,
        player.Player,
        click,
        at.EastCopy()
      )
    );
  }

  // Fails when a floor depth with its sand recorded drops its own block beside that sand.
  [Fact]
  public void A_floor_depth_drops_no_block_of_its_own() {
    var (world, player) = Stand();
    BlockPos at = Place(world, player, FloorDiagram, 2, 2);
    var block = Assert.IsType<BlockSandCastingFloorFlask>(world.GetBlock(at));
    Assert.Equal("floor", block.Variant["depth"]);

    ItemStack[] drops = block.GetDrops(world.World, at, player.Player);

    Assert.Empty(drops);
  }

  // Fails when a pit depth with its sand recorded drops its own block beside that sand.
  [Fact]
  public void A_pit_depth_drops_no_block_of_its_own() {
    var (world, player) = Stand();
    BlockPos at = Place(world, player, FloorDiagram, 2, 2, 3);
    var block = Assert.IsType<BlockSandCastingFloorFlask>(world.GetBlock(at));
    Assert.Equal("pit", block.Variant["depth"]);

    ItemStack[] drops = block.GetDrops(world.World, at, player.Player);

    Assert.Empty(drops);
  }

  internal static BlockPos Place(
    TestWorld world,
    TestPlayer player,
    string diagram,
    int across,
    int along,
    int depth = 1,
    string rock = "andesite"
  ) {
    Dig(world, across, along, depth);
    Sand(player, 30, rock);
    BlockPos principal = ItemDiagram
      .Read(world.World, player.Player, diagram, Aim())!
      .Match!.Origin;
    Assert.True(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        diagram,
        Aim(),
        out string failure,
        out _
      ),
      failure
    );
    world.Drops.Clear();
    return principal;
  }

  private static void SetRatio(float ratio) {
    (
      (Dictionary<string, System.Func<float>>)
        typeof(ExRccSettings)
          .GetField(
            "_brokenDropsRatios",
            System.Reflection.BindingFlags.NonPublic
              | System.Reflection.BindingFlags.Static
          )!
          .GetValue(null)!
    ).Clear();
    ExRccSettings.ReplaceBrokenDropsRatio("iiex", () => ratio);
  }

  private static int SandDropped(TestWorld world) =>
    world
      .Drops.Where(d => d.Collectible.Code.ToString() == "game:sand-andesite")
      .Sum(d => d.StackSize);

  // Fails when the sand the click paid is not returned at the salvage ratio: the whole bill comes back at ratio 1
  // and none at ratio 0.
  [Theory]
  [InlineData(FloorDiagram, 2, 2, 1, 1f, 2)]
  [InlineData(FloorDiagram, 2, 2, 1, 0f, 0)]
  [InlineData(FloorDiagram, 2, 2, 3, 1f, 4)]
  [InlineData(FloorDiagram, 2, 2, 3, 0f, 0)]
  [InlineData(BedDiagram, 4, 6, 1, 1f, 24)]
  [InlineData(BedDiagram, 4, 6, 1, 0f, 0)]
  public void Breaking_a_station_at_its_first_stage_gives_back_the_whole_bill(
    string diagram,
    int across,
    int along,
    int depth,
    float ratio,
    int expected
  ) {
    SetRatio(ratio);
    var (world, player) = Stand();
    Place(world, player, diagram, across, along, depth);

    world.World.BlockAccessor.BreakBlock(Origin, player.Player);

    Assert.Equal(expected, SandDropped(world));
    Assert.All(
      world.Drops,
      d => Assert.Equal("game:sand-andesite", d.Collectible.Code.ToString())
    );
  }

  // Fails when the flask broken by no player (its pit lost) does not return the clicked sand at the ratio.
  [Theory]
  [InlineData(1f, 2)]
  [InlineData(0f, 0)]
  public void A_flask_broken_by_no_player_returns_the_clicked_sand(
    float ratio,
    int expected
  ) {
    SetRatio(ratio);
    var (world, player) = Stand();
    Place(world, player, FloorDiagram, 2, 2);

    world.World.BlockAccessor.BreakBlock(Origin, null);

    Assert.Equal(expected, SandDropped(world));
  }

  // Fails when the rock the click paid is not the rock refunded (a fixed andesite stored): granite sand comes back as andesite.
  [Theory]
  [InlineData(FloorDiagram, 2, 2, 1, 2)]
  [InlineData(FloorDiagram, 2, 2, 3, 4)]
  [InlineData(BedDiagram, 4, 6, 1, 24)]
  public void A_station_built_with_granite_sand_refunds_granite_sand(
    string diagram,
    int across,
    int along,
    int depth,
    int expected
  ) {
    SetRatio(1f);
    var (world, player) = Stand();
    Place(world, player, diagram, across, along, depth, "granite");

    world.World.BlockAccessor.BreakBlock(Origin, player.Player);

    Assert.Equal(expected, world.Drops.Sum(d => d.StackSize));
    Assert.All(
      world.Drops,
      d => Assert.Equal("game:sand-granite", d.Collectible.Code.ToString())
    );
  }

  // Fails when a creative player's break drops sand.
  [Fact]
  public void A_creative_break_drops_no_sand() {
    SetRatio(1f);
    var (world, player) = Stand();
    Place(world, player, FloorDiagram, 2, 2);
    player.Player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);

    world.World.BlockAccessor.BreakBlock(Origin, player.Player);

    Assert.Empty(world.Drops);
  }

  private static Dictionary<string, int> Dropped(TestWorld world) =>
    world
      .Drops.GroupBy(d => d.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(d => d.StackSize));

  // Opens the pit's wall beside the principal, or beside a cell of the lowest course a filler holds, and tells that cell.
  private static void OpenWall(
    TestWorld world,
    BlockPos principal,
    int across,
    int along,
    bool atPrincipal
  ) {
    BlockPos cell = (
      from x in Enumerable.Range(0, across)
      from z in Enumerable.Range(0, along)
      let at = Origin.AddCopy(x, principal.Y - Origin.Y, z)
      where at.Equals(principal) == atPrincipal
      select at
    ).First();
    BlockPos wall = cell.AddCopy(cell.X == Origin.X ? -1 : 1, 0, 0);
    if (cell.X != Origin.X)
      Assert.Equal(Origin.X + across - 1, cell.X);
    Assert.Equal("game:rock-granite", world.GetBlock(wall).Code.ToString());
    world.Place(wall, world.Air);
    world.GetBlock(cell).OnNeighbourBlockChange(world.World, cell, wall);
  }

  // Fails when a station whose pit opens drops its own block, no sand or another rock, from the principal or from a
  // filler: laid by a survival player, and by a creative one, whose click takes nothing.
  [Theory]
  [InlineData("floor", true, false)]
  [InlineData("floor", true, true)]
  [InlineData("floor", false, false)]
  [InlineData("floor", false, true)]
  [InlineData("pit", true, false)]
  [InlineData("pit", true, true)]
  [InlineData("pit", false, false)]
  [InlineData("pit", false, true)]
  [InlineData("bed", true, false)]
  [InlineData("bed", true, true)]
  [InlineData("bed", false, false)]
  [InlineData("bed", false, true)]
  public void A_station_whose_wall_is_opened_drops_its_sand_and_nothing_else(
    string form,
    bool atPrincipal,
    bool creative
  ) {
    SetRatio(1f);
    var (world, player) = Stand();
    if (creative)
      player.Player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);
    (string diagram, int across, int along, int depth, int sand) = form switch {
      "floor" => (FloorDiagram, 2, 2, 1, 2),
      "pit" => (FloorDiagram, 2, 2, 3, 4),
      _ => (BedDiagram, 4, 6, 1, 24),
    };
    BlockPos principal = Place(
      world,
      player,
      diagram,
      across,
      along,
      depth,
      "granite"
    );
    Assert.Equal(
      creative ? 30 : 30 - sand,
      player.OffHandSlot.Itemstack!.StackSize
    );

    OpenWall(world, principal, across, along, atPrincipal);

    Assert.Equal(0, world.GetBlock(principal).Id);
    Assert.Equal(
      new Dictionary<string, int> { ["game:sand-granite"] = sand },
      Dropped(world)
    );
  }

  // Fails when a creative click with no sand in the off hand records no rock, or one of no loaded sand.
  [Fact]
  public void Laid_in_creative_with_an_empty_hand_it_drops_a_loaded_sand() {
    SetRatio(1f);
    var (world, player) = Stand();
    player.Player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);
    Dig(world, 2, 2);
    Assert.True(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      ),
      failure
    );
    world.Drops.Clear();

    world.World.BlockAccessor.BreakBlock(Origin, null);

    Assert.Equal(
      new Dictionary<string, int> { ["game:sand-andesite"] = 2 },
      Dropped(world)
    );
  }

  // Fails when a floor flask with no sand recorded, as one stood by a command or an older save, drops its own block.
  [Theory]
  [InlineData(1)]
  [InlineData(3)]
  public void A_floor_flask_with_no_sand_recorded_drops_nothing(int depth) {
    var (world, player) = Stand();
    BlockPos at = Place(world, player, FloorDiagram, 2, 2, depth);
    Block block = world.GetBlock(at);
    world.World.BlockAccessor.SetBlock(0, at);
    Dig(world, 2, 2, depth);
    block.DoPlaceBlock(
      world.World,
      player.Player,
      new BlockSelection { Position = at, Face = BlockFacing.UP },
      new ItemStack(block)
    );
    Assert.Null(
      world
        .World.BlockAccessor.GetBlockEntity(at)
        .GetBehavior<ExRightClickConstructable>()
        .StoredVariant("rock")
    );
    world.Drops.Clear();

    world.World.BlockAccessor.BreakBlock(at, player.Player);

    Assert.Equal(0, world.GetBlock(at).Id);
    Assert.Empty(world.Drops);
  }

  // Fails when the pit flask's depth is not compared: a 2 by 2 pit two deep is green. Fails when the floor flask's
  // is not: the 2 by 2 pit three deep is read as the floor flask.
  [Theory]
  [InlineData(2, false)]
  [InlineData(3, true)]
  public void The_pit_flask_is_accepted_at_three_deep_and_refused_at_two(
    int depth,
    bool fits
  ) {
    var (world, player) = Stand();
    Dig(world, 2, 2, depth);
    Sand(player, 30);

    PitVerdict verdict = ItemDiagram.Read(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    )!;

    Assert.Equal(fits, verdict.Fits);
    Assert.Equal(fits, verdict.Match != null);
    Assert.Equal(
      fits ? "iiex:flaskpit-form-pitflask" : FloorName,
      fits
        ? verdict.Match!.Form.Name
        : ItemDiagram
          .Read(
            world.World,
            player.Player,
            FloorDiagram,
            Aim(),
            [
              .. FlaskPits
                .Of(world.World)
                .Where(f => f.Name != "iiex:flaskpit-form-pitflask"),
            ]
          )!
          .Nearest.Name
    );
  }

  // Fails when the pit flask's launder faces are read as the south face only: a canal on its west wall is red.
  // Fails when a canal is accepted on a wall of the principal's course that names no face.
  [Fact]
  public void A_canal_beside_a_dug_pit_flask_is_green_on_either_launder_face_and_red_elsewhere() {
    var (world, player) = Stand();
    Dig(world, 2, 2, depth: 3);
    Sand(player, 30);
    Block canal = Canal(world);
    Block stone = SandBedPit.Solid(world, "game:rock-granite", 9090);
    PitVerdict plain = ItemDiagram.Read(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    )!;
    PitMatch match = plain.Match!;
    IReadOnlyList<LaunderFace> faces = BlockEntitySandStation.LaunderFacesOf(
      world.World.GetBlock(
        new AssetLocation($"iiex:casting-floorflask-pit-{match.Side}")
      )
    );
    Assert.Equal(3, faces.Count);

    foreach (LaunderFace face in faces) {
      BlockPos wall = match
        .Origin.AddCopy(face.Offset.X, face.Offset.Y, face.Offset.Z)
        .AddCopy(face.Facing);
      world.Place(wall, canal);
      Assert.True(
        ItemDiagram.Read(world.World, player.Player, FloorDiagram, Aim())!.Fits,
        $"canal on {face.Facing.Code}"
      );
      world.Place(wall, stone);
    }

    foreach (
      BlockPos wall in plain
        .Shape.Floor.SelectMany(floor =>
          BlockFacing.HORIZONTALS.Select(f => floor.UpCopy(2).AddCopy(f))
        )
        .Where(p => !plain.Shape.Floor.Any(f => f.X == p.X && f.Z == p.Z))
        .Distinct()
    )
      world.Place(wall, canal);
    Assert.False(
      ItemDiagram.Read(world.World, player.Player, FloorDiagram, Aim())!.Fits
    );
  }

  // Fails when a row's extent or depth is not its footprint's bounding box.
  [Fact]
  public void Each_row_names_the_bounding_box_of_its_footprint() {
    var (world, _) = Stand();
    foreach (PitForm form in FlaskPits.Of(world.World)) {
      var floor = FlaskPits.FloorCells(form);
      int across = floor.Max(c => c.X) - floor.Min(c => c.X) + 1;
      int along = floor.Max(c => c.Z) - floor.Min(c => c.Z) + 1;
      Assert.Equal(form.Width, System.Math.Min(across, along));
      Assert.Equal(form.Length, System.Math.Max(across, along));
      Assert.Equal(floor.Count, across * along);
      Assert.Equal(form.Depth, form.Cells.Select(c => c.Y).Distinct().Count());
    }
  }

  private static Block RealCanal(TestWorld world, string orientation) =>
    world.World.GetBlock(
      new AssetLocation($"iiex:molten-canal-straight-red-{orientation}")
    );

  // Fails when a canal closed on its side toward the pit is read as an opening: the straight canal along the pit's
  // east wall is then red at both cells it passes.
  [Fact]
  public void A_canal_along_the_pit_closed_toward_it_counts_as_wall() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    Sand(player, 30);
    Block along = RealCanal(world, "ns");
    world.Place(Origin.AddCopy(2, 0, 0), along);
    world.Place(Origin.AddCopy(2, 0, 1), along);

    PitVerdict verdict = ItemDiagram.Read(
      world.World,
      player.Player,
      FloorDiagram,
      Aim()
    )!;

    Assert.True(verdict.Fits);
    Assert.Empty(verdict.Red);
  }

  // Fails when an arm open into the pit counts as wall off a launder face: canals running east-west into the pit's
  // east and west walls leave one of the two off the launder face, and the click names the canal.
  [Fact]
  public void A_canal_arm_open_into_the_pit_off_a_launder_face_is_refused_naming_the_canal() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    Sand(player, 30);
    Block arm = RealCanal(world, "we");
    world.Place(Origin.AddCopy(2, 0, 0), arm);
    world.Place(Origin.AddCopy(-1, 0, 0), arm);

    Assert.False(
      ItemDiagram.Read(world.World, player.Player, FloorDiagram, Aim())!.Fits
    );
    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out object[] args
      )
    );
    Assert.Equal(ItemDiagram.BadCanalCode, failure);
    Assert.Equal([Lang.Get("iiex:flaskpit-form-floorflask")], args);
  }

  // Fails when a hole in the floor is blamed on a canal: the closed canal along the wall leaves the pit's ground the
  // cause.
  [Fact]
  public void A_hole_in_the_floor_beside_a_closed_canal_is_still_the_ground() {
    var (world, player) = Stand();
    Dig(world, 2, 2);
    world.Place(Origin.AddCopy(2, 0, 0), RealCanal(world, "ns"));
    world.Place(Origin.AddCopy(1, -1, 1), world.Air);
    Sand(player, 30);

    Assert.False(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      )
    );
    Assert.Equal(ItemDiagram.BadPitCode, failure);
  }

  // Fails when the long flask's sand is not paid or not refunded: the click takes one sand block and breaking the
  // flask at its first stage gives it back.
  [Fact]
  public void The_long_flask_by_aim_pays_one_sand_and_refunds_it_on_break() {
    SetRatio(1f);
    var (world, player) = Stand();
    Dig(world, 2, 5);
    Sand(player, 5);
    BlockPos principal = ItemDiagram
      .Read(world.World, player.Player, FloorDiagram, Aim())!
      .Match!.Origin;

    Assert.True(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      ),
      failure
    );
    Assert.Equal(Origin.Y + 1, principal.Y);
    Assert.Equal(4, player.OffHandSlot.Itemstack!.StackSize);

    world.World.BlockAccessor.BreakBlock(principal, player.Player);
    Assert.Equal(1, SandDropped(world));
  }

  private static (TestWorld World, BlockPos Principal) StandLongFlask() {
    SetRatio(1f);
    var (world, player) = Stand();
    Dig(world, 2, 5);
    Sand(player, 5);
    BlockPos principal = ItemDiagram
      .Read(world.World, player.Player, FloorDiagram, Aim())!
      .Match!.Origin;
    Assert.True(
      ItemDiagram.TryPlace(
        world.World,
        player.Player,
        FloorDiagram,
        Aim(),
        out string failure,
        out _
      ),
      failure
    );
    Assert.NotEqual(0, world.GetBlock(principal).Id);
    return (world, principal);
  }

  // Fails when the long flask has no life check: a pit wall opened beside its sunk course leaves it standing.
  [Fact]
  public void A_long_flask_breaks_when_a_wall_of_its_pit_is_opened_beside_it() {
    var (world, principal) = StandLongFlask();
    BlockPos wall = Origin.AddCopy(-1, 0, 2);
    world.Place(wall, world.Air);

    (
      (IFillerNeighbourTarget)world.GetBlock(principal)
    ).OnFillerNeighbourChanged(
      world.World,
      principal,
      Origin.AddCopy(0, 0, 2),
      wall
    );

    Assert.Equal(0, world.GetBlock(principal).Id);
  }

  // Fails when a long flask broken in its pit drops its own block beside what was paid, or a stage's castings or the
  // diagram's sand are not returned: from the principal, from a filler cell and by a wall opened beside it.
  [Theory]
  [InlineData(1, "principal")]
  [InlineData(1, "wall")]
  [InlineData(3, "filler")]
  [InlineData(5, "wall")]
  [InlineData(7, "principal")]
  [InlineData(7, "filler")]
  [InlineData(7, "wall")]
  public void A_long_flask_returns_its_sand_and_each_paid_stage_and_not_itself(
    int stage,
    string from
  ) {
    var (world, principal) = StandLongFlask();
    var block = (BlockSandCastingLongFlask)world.GetBlock(principal);
    ExRightClickConstructable construction = world
      .World.BlockAccessor.GetBlockEntity(principal)
      .GetBehavior<ExRightClickConstructable>();
    var paid = new Dictionary<string, (float Low, float High)>();
    StructureBreaks.Pay(
      world,
      principal,
      block,
      construction,
      stage,
      StructureBreaks.Payment.Survival,
      paid
    );
    world.Drops.Clear();

    if (from == "wall") {
      BlockPos wall = Origin.AddCopy(-1, 0, 2);
      world.Place(wall, world.Air);
      block.OnNeighbourBlockChange(world.World, principal, wall);
    } else
      world.World.BlockAccessor.BreakBlock(
        from == "filler" ? Origin.AddCopy(0, 0, 2) : principal,
        world.Player().Player
      );

    Assert.Equal(0, world.GetBlock(principal).Id);
    var dropped = world
      .Drops.GroupBy(d => d.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => (float)g.Sum(d => d.StackSize));
    Assert.Equal(1f, dropped["game:sand-andesite"]);
    Assert.DoesNotContain(
      dropped.Keys,
      code =>
        code.StartsWith(
          "iiex:casting-longflask",
          System.StringComparison.Ordinal
        )
    );
    paid.Remove("game:sand-andesite");
    Assert.NotEmpty(paid);
    Assert.Equal(
      paid.ToDictionary(p => p.Key, p => p.Value.High),
      dropped.Where(d => d.Key != "game:sand-andesite").ToDictionary()
    );
  }

  // Fails when the life check breaks a long flask whose pit is whole: a neighbour change must leave it standing.
  [Fact]
  public void A_long_flask_in_a_whole_pit_survives_a_neighbour_change() {
    var (world, principal) = StandLongFlask();

    world
      .GetBlock(principal)
      .OnNeighbourBlockChange(world.World, principal, principal.EastCopy());

    Assert.NotEqual(0, world.GetBlock(principal).Id);
  }

  // Fails when the life check reads the long flask without its launder faces: a canal open into the sunk course on no
  // launder face is taken for a wall and the flask stands.
  [Fact]
  public void A_long_flask_breaks_when_a_canal_opens_into_its_sunk_course_off_its_launder_faces() {
    var (world, principal) = StandLongFlask();
    BlockPos wall = Origin.AddCopy(-1, 0, 2);
    world.Place(wall, RealCanal(world, "we"));

    world
      .GetBlock(principal)
      .OnNeighbourBlockChange(world.World, principal, wall);

    Assert.Equal(0, world.GetBlock(principal).Id);
  }

  // Fails when the held text drops a form or lists another diagram's: three lines at the Flask Diagram, one at the
  // bed's, none at a diagram that plans no pit.
  [Theory]
  [InlineData(FloorDiagram, 3)]
  [InlineData(BedDiagram, 1)]
  [InlineData("iiex:diagram-molten-canal", 0)]
  public void A_diagram_lists_a_held_line_for_each_form_it_plans(
    string diagram,
    int lines
  ) {
    var (world, _) = Stand();

    Assert.Equal(lines, ItemDiagram.HeldLines(world.World, diagram).Count());
  }
}
