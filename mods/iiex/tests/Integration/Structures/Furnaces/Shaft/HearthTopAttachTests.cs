using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A cell on a hearth part's top face takes a plain click with a block in hand where the layout lays
/// a block in the cell above it or ends below it, and refuses one where the layout keeps that cell open or the
/// puddling roof part stands there.</summary>
public class HearthTopAttachTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  private static readonly Dictionary<string, ExBlockDef> Parts = new() {
    ["coldblasthearth"] = BlockColdBlastHearth.Definitions("iiex").Single(),
    ["heatinghearth"] = BlockHeatingHearth.Definitions("iiex").Single(),
    ["puddlingfirebox"] = BlockPuddlingFirebox.Definitions("iiex").Single(),
    ["puddlinghearth"] = BlockPuddlingHearth.Definitions("iiex").Single(),
    ["cupolahearth"] = BlockCupolaHearth.Definitions("iiex").Single(),
    ["cupolatop"] = BlockCupolaTop.Definitions("iiex").Single(),
    ["coldblasttop"] = BlockColdBlastTop.Definitions("iiex").Single(),
    ["puddlingroof"] = BlockPuddlingRoof.Definitions("iiex").Single(),
    ["puddlingfireboxmirror"] = Mirrored("puddlingfirebox"),
    ["puddlinghearthmirror"] = Mirrored("puddlinghearth"),
    ["puddlingroofmirror"] = Mirrored("puddlingroof"),
  };

  private const string Mirror = "mirror";

  private static ExBlockDef Mirrored(string drawn) =>
    PuddlingMirrorDefinitions
      .Definitions("iiex")
      .Single(d =>
        DefinitionCodes
          .Expand(d)
          .Any(v => v.Code == $"iiex:furnace-{drawn}{Mirror}-n")
      );

  private static readonly string[] HearthParts =
  [
    "heatinghearth",
    "puddlingfirebox",
    "puddlinghearth",
    "puddlingfireboxmirror",
    "puddlinghearthmirror",
    "cupolahearth",
  ];

  public static IEnumerable<object[]> PartNames() =>
    HearthParts.Select(k => new object[] { k });

  // A part, the core whose layout it stands in and the part's cell in that layout, all facing north.
  private sealed record Standing(
    ExBlockDef Part,
    ExBlockDef Core,
    (int X, int Y, int Z) At
  );

  private static Standing StandingOf(string part) {
    ExBlockDef puddling = BlockPuddlingHearth.Definitions("iiex").Single();
    ExBlockDef cupola = BlockCupolaHearth.Definitions("iiex").Single();
    return part switch {
      "puddlinghearth" => new(puddling, puddling, (0, 0, 0)),
      "puddlingfirebox" => new(Parts[part], puddling, (-2, 0, 0)),
      "puddlingfireboxmirror" => new(
        Parts[part],
        Parts["puddlinghearthmirror"],
        (2, 0, 0)
      ),
      "heatinghearth" => new(
        Parts[part],
        BlockHeatingFurnaceCore.Definitions("iiex").Single(),
        (-2, 0, 0)
      ),
      "cupolahearth" => new(cupola, cupola, (0, 0, 0)),
      _ => new(Parts[part], Parts[part], (0, 0, 0)),
    };
  }

  // The cells of the core's layout no block is laid in, from the part's own cell: those that admit air,
  // those reserved for a part's body, and the puddling roof part's own cell.
  private static HashSet<(int X, int Y, int Z)> OpenCells(Standing standing) {
    JToken layout = standing.Core.ToJson()["attributes"]![
      "multiblockStructure"
    ]!;
    var open = ((JObject)layout["blockNumbers"]!)
      .Properties()
      .Where(p =>
        p.Name == ExCodes.Filler
        || WildcardUtil.Match(
          new AssetLocation("iiex:furnace-puddlingroof*"),
          new AssetLocation(p.Name)
        )
        || WildcardUtil.Match(
          new AssetLocation(p.Name),
          new AssetLocation(VanillaCodes.Air)
        )
      )
      .Select(p => (int)p.Value)
      .ToHashSet();
    return layout["offsets"]!
      .Where(o => open.Contains((int)o["w"]!))
      .Select(o =>
        (
          (int)o["x"]! - standing.At.X,
          (int)o["y"]! - standing.At.Y,
          (int)o["z"]! - standing.At.Z
        )
      )
      .ToHashSet();
  }

  /// <summary>The filler cells of <paramref name="offsets"/> with no cell above them, as
  /// <c>(x,y,z)</c>, that refuse <paramref name="face"/>: those whose attachFaces lack its letter, or, where a
  /// cell has none, that do not allow attachment. The principal's cell, (0, 0, 0), counts as a cell above.</summary>
  public static IReadOnlyList<string> CellsRefusing(JArray offsets, char face) {
    var cells = offsets
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .Append((0, 0, 0))
      .ToHashSet();
    return
    [
      .. offsets
        .Where(o =>
          !cells.Contains(((int)o["x"]!, (int)o["y"]! + 1, (int)o["z"]!))
          && (
            o["attachFaces"] is JToken faces
              ? !faces.Value<string>()!.Contains(face)
              : o["allowAttach"]?.Value<bool>() != true
          )
        )
        .Select(o => $"({(int)o["x"]!},{(int)o["y"]!},{(int)o["z"]!})"),
    ];
  }

  private static (int X, int Y, int Z) Above(string cell) {
    int[] xyz = cell.Trim('(', ')').Split(',').Select(int.Parse).ToArray();
    return (xyz[0], xyz[1] + 1, xyz[2]);
  }

  private static JArray Offsets(ExBlockDef def) =>
    (JArray)DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;

  // Fails when a footprint cell under a laid layout cell is '#' instead of '+' in a part of Parts.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void Every_cell_above_a_parts_top_face_allows_attachment(string part) {
    JArray offsets = Offsets(Parts[part]);
    Assert.NotEmpty(offsets);
    HashSet<(int X, int Y, int Z)> open = OpenCells(StandingOf(part));
    Assert.Empty(
      CellsRefusing(offsets, 'u').Where(c => !open.Contains(Above(c)))
    );
  }

  // Fails when CellsRefusing skips the topmost cell, reads a covered cell as top, counts a cell that
  // already allows attachment, or the open-cell filter counts a cell under an open one.
  [Fact]
  public void The_check_names_exactly_the_top_cells_that_refuse() {
    var offsets = JArray.Parse(
      """
      [
        { "x": 0, "y": 1, "z": 0 },
        { "x": 1, "y": 0, "z": 0 },
        { "x": 1, "y": 1, "z": 0, "allowAttach": true },
        { "x": 0, "y": 1, "z": 1 },
        { "x": 0, "y": -1, "z": 0 },
        { "x": 2, "y": 0, "z": 0 }
      ]
      """
    );
    var open = new HashSet<(int X, int Y, int Z)> { (2, 1, 0) };
    Assert.Equal(
      ["(0,1,0)", "(0,1,1)"],
      CellsRefusing(offsets, 'u').Where(c => !open.Contains(Above(c)))
    );
  }

  // Fails when CellsRefusing ignores attachFaces for a cell that has them, or reads another face's letter.
  [Fact]
  public void The_check_reads_the_up_letter_of_attach_faces() {
    var offsets = JArray.Parse(
      """
      [
        { "x": 0, "y": 1, "z": 0, "attachFaces": "nesw" },
        { "x": 1, "y": 1, "z": 0, "attachFaces": "u" },
        { "x": 2, "y": 1, "z": 0, "attachFaces": "" },
        { "x": 3, "y": 1, "z": 0, "allowAttach": true }
      ]
      """
    );
    Assert.Equal(["(0,1,0)", "(2,1,0)"], CellsRefusing(offsets, 'u'));
  }

  // Fails when the derived faces change which top cells of a hearth part refuse a block: the two cells under
  // the roof of the puddling hearth and firebox, and none on the other parts.
  [Theory]
  [InlineData("puddlinghearth", new[] { "(0,1,-1)", "(1,1,-1)" })]
  [InlineData("puddlingfirebox", new[] { "(0,1,-1)", "(1,1,-1)" })]
  [InlineData("puddlingroof", new string[0])]
  [InlineData("puddlinghearthmirror", new[] { "(0,1,-1)", "(-1,1,-1)" })]
  [InlineData("puddlingfireboxmirror", new[] { "(0,1,-1)", "(-1,1,-1)" })]
  [InlineData("puddlingroofmirror", new string[0])]
  [InlineData("cupolahearth", new string[0])]
  [InlineData("cupolatop", new string[0])]
  [InlineData(
    "coldblasthearth",
    new[]
    {
      "(-1,0,0)",
      "(1,0,0)",
      "(-1,2,-1)",
      "(0,2,-1)",
      "(1,2,-1)",
      "(-1,2,1)",
      "(0,2,1)",
      "(1,2,1)",
    }
  )]
  [InlineData("coldblasttop", new string[0])]
  [InlineData("heatinghearth", new string[0])]
  public void A_part_refuses_a_top_block_only_where_the_layout_has_its_body_above(
    string part,
    string[] refusing
  ) => Assert.Equal(refusing, CellsRefusing(Offsets(Parts[part]), 'u'));

  private static TestWorld Stand(ExBlockDef part) {
    var world = new TestWorld();
    // A click with a block in hand resolves what the part's next construction stage takes.
    foreach (
      string code in new[]
      {
        "game:mortar",
        "game:burnedbrick-cream",
        "iiex:castplate-casing",
        "iiex:castsoleplate-full",
        "game:metalplate-iron",
        "iiex:bolt",
        "game:refractorybrick-fired-tier1",
      }
    )
      world.RegisterItem(code);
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
          .. PlacedPart.Hands(part),
        ]
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  // The part placed at Origin, a mirrored one from the drawn stack turned to it, and a player south of it holding a
  // brick.
  private static (TestWorld World, Block Block, IPlayer Player) Placed(
    string part
  ) {
    string drawn = part.EndsWith(Mirror) ? part[..^Mirror.Length] : part;
    TestWorld world = Stand(Parts[drawn]);
    var block = (Block)
      world.World.GetBlock(new AssetLocation($"iiex:furnace-{part}-n"));
    var held = (Block)
      world.World.GetBlock(new AssetLocation($"iiex:furnace-{drawn}-n"));
    var player = world.Player();
    player.Hold(new ItemStack(held));
    if (held != block)
      MegablockStands.Choose(world.World, player.Player, held, block);
    player.Entity.LocalEyePos.Returns(new Vec3d());
    // The cold blast hearth lands facing north for a player east of it.
    bool east = part == "coldblasthearth";
    player.Entity.Pos.SetPos(
      Origin.X + (east ? 4.5 : 0.5),
      Origin.Y + 0.5,
      Origin.Z + (east ? 0.5 : 4.5)
    );
    string failure = "";
    Assert.True(
      held.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(held),
        new BlockSelection {
          Position = Origin.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(block.Variant["type"], world.GetBlock(Origin).Variant["type"]);
    player.Entity.Pos.SetPos(Origin.X + 0.5, Origin.Y + 0.5, Origin.Z + 4.5);
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:brick", 903))
    );

    return (world, block, player.Player);
  }

  // Fails when a y9 of common brick is not read as over the hearth's throat: the top then turns its door to the
  // player (mutant: BlockShaftTop.OverHearth always false).
  [Fact]
  public void The_top_part_goes_on_a_y9_of_common_brick() {
    TestWorld world = Stand(Parts["coldblasthearth"]);
    ExBlockDef def = Parts["coldblasttop"];
    foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
      world.DefineBlock(def, variant);
    world.Place(
      Origin,
      (Block)
        world.World.GetBlock(
          new AssetLocation("iiex:furnace-coldblasthearth-n")
        )
    );
    BlockPos over = Origin.AddCopy(-1, 10, 0);
    world.Place(
      over.DownCopy(),
      TestBlocks.Configure(
        new Block(),
        "game:brickcourse-four-running-black",
        904
      )
    );
    var top = (Block)
      world.World.GetBlock(new AssetLocation("iiex:furnace-coldblasttop-n"));
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(over.X + 0.5, over.Y + 0.5, over.Z + 4.5);
    string failure = "";

    Assert.True(
      top.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(top),
        new BlockSelection {
          Position = over.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(top.Code, world.GetBlock(over).Code);
  }

  private static bool Swallows(
    TestWorld world,
    Block block,
    IPlayer player,
    BlockPos pos,
    BlockFacing? face = null
  ) =>
    block.OnBlockInteractStart(
      world.World,
      player,
      new BlockSelection { Position = pos, Face = face ?? BlockFacing.UP }
    );

  // Fails when a top cell swallows a plain click with a block in hand, or a covered or refusing cell lets one through.
  [Theory]
  [MemberData(nameof(PartNames))]
  public void A_plain_click_with_a_block_places_on_every_top_cell(string part) {
    ExBlockDef def = Parts[part];
    var (world, _, player) = Placed(part);
    JArray offsets = Offsets(def);
    IReadOnlyList<string> refusing = CellsRefusing(offsets, 'u');
    int tops = 0;
    foreach (JToken o in offsets) {
      var at = (X: (int)o["x"]!, Y: (int)o["y"]!, Z: (int)o["z"]!);
      bool covered = offsets.Any(p =>
        (int)p["x"]! == at.X && (int)p["y"]! == at.Y + 1 && (int)p["z"]! == at.Z
      );
      BlockPos pos = Origin.AddCopy(at.X, at.Y, at.Z);
      bool placed = !Swallows(world, world.Accessor.GetBlock(pos), player, pos);
      bool refuses = refusing.Contains($"({at.X},{at.Y},{at.Z})");
      Assert.Equal(!covered && !refuses, placed);
      if (placed)
        tops++;
    }
    Assert.True(tops > 0, $"{part} has no top cell");
  }

  /// <summary>Clicks the filler of <paramref name="part"/> at the offset on <paramref name="face"/> with a brick
  /// in hand; true when the click is swallowed instead of placing the brick.</summary>
  private static bool Swallowed(
    string part,
    (int X, int Y, int Z) at,
    string face
  ) {
    var (world, _, player) = Placed(part);
    BlockPos pos = Origin.AddCopy(at.X, at.Y, at.Z);
    return Swallows(
      world,
      world.Accessor.GetBlock(pos),
      player,
      pos,
      BlockFacing.FromCode(face)
    );
  }

  // Fails when a face toward a laid cell is swallowed (mutant: that part's Derive call dropped; the tap rows in
  // the swallowed list fail when ClearTapFronts is dropped).
  [Theory]
  [InlineData("puddlinghearth", 1, 1, 0, "east")]
  [InlineData("puddlinghearth", 1, 0, -1, "east")]
  [InlineData("puddlingroof", 3, 0, 0, "north")]
  [InlineData("puddlingroof", 3, 0, 0, "south")]
  [InlineData("puddlinghearthmirror", -1, 1, 0, "west")]
  [InlineData("puddlinghearthmirror", -1, 0, -1, "west")]
  [InlineData("puddlingroofmirror", -3, 0, 0, "north")]
  [InlineData("puddlingroofmirror", -3, 0, 0, "south")]
  [InlineData("coldblasthearth", 0, 1, -2, "north")]
  [InlineData("coldblasthearth", 0, 1, 2, "south")]
  [InlineData("coldblasthearth", 2, 0, -2, "north")]
  [InlineData("coldblasttop", 1, 0, -1, "down")]
  public void A_held_block_places_on_a_face_toward_a_laid_cell(
    string part,
    int x,
    int y,
    int z,
    string face
  ) => Assert.False(Swallowed(part, (x, y, z), face));

  // Fails when a face toward the furnace's body or an open cell lets a block through.
  [Theory]
  [InlineData("cupolahearth", 0, 2, -1, "south")]
  [InlineData("puddlingroof", 3, 0, 0, "east")]
  [InlineData("puddlinghearth", 0, 2, -2, "south")]
  [InlineData("puddlingfirebox", 1, 1, -1, "up")]
  [InlineData("puddlingroofmirror", -3, 0, 0, "west")]
  [InlineData("puddlinghearthmirror", 0, 2, -2, "south")]
  [InlineData("puddlingfireboxmirror", -1, 1, -1, "up")]
  [InlineData("coldblasthearth", 0, 1, -2, "east")]
  [InlineData("coldblasthearth", -2, 1, 0, "west")]
  [InlineData("coldblasthearth", 2, 1, 0, "east")]
  [InlineData("coldblasthearth", 0, 1, -2, "up")]
  [InlineData("coldblasttop", 1, 0, -1, "up")]
  public void A_held_block_is_swallowed_on_a_face_toward_the_body_or_an_open_cell(
    string part,
    int x,
    int y,
    int z,
    string face
  ) => Assert.True(Swallowed(part, (x, y, z), face));

  [Theory]
  // Fails when the floor row of BlockColdBlastHearth.Footprint reads ". # + 0 + # ."; one row each side.
  [InlineData("coldblasthearth", -1, 0, 0)]
  [InlineData("coldblasthearth", 1, 0, 0)]
  // Fails when the z = -1 row of that footprint's top layer reads "+ + + + + + +".
  [InlineData("coldblasthearth", -1, 2, -1)]
  // Fails when the z = 1 row of that footprint's top layer reads "+ + + + + + +".
  [InlineData("coldblasthearth", 1, 2, 1)]
  // Fails when the z = -1 row of layer 1 in BlockPuddlingHearth's footprint reads "+ #".
  [InlineData("puddlinghearth", 0, 1, -1)]
  // Fails when the z = -1 row of layer 1 in BlockPuddlingFirebox's footprint reads "# + #".
  [InlineData("puddlingfirebox", 0, 1, -1)]
  // Fails when the z = -1 row of layer 1 in BlockPuddlingHearth's footprint reads "# +".
  [InlineData("puddlinghearth", 1, 1, -1)]
  // Under the roof part's own cell. Fails when the z = -1 row of layer 1 in BlockPuddlingFirebox's footprint
  // reads "# # +".
  [InlineData("puddlingfirebox", 1, 1, -1)]
  // The same four cells of the mirrored hand.
  [InlineData("puddlinghearthmirror", 0, 1, -1)]
  [InlineData("puddlingfireboxmirror", 0, 1, -1)]
  [InlineData("puddlinghearthmirror", -1, 1, -1)]
  [InlineData("puddlingfireboxmirror", -1, 1, -1)]
  public void A_top_cell_under_an_open_layout_cell_refuses_a_block(
    string part,
    int x,
    int y,
    int z
  ) {
    Standing standing = StandingOf(part);
    Assert.Contains((x, y + 1, z), OpenCells(standing));
    var (world, _, player) = Placed(part);
    BlockPos pos = Origin.AddCopy(x, y, z);

    Assert.True(Swallows(world, world.Accessor.GetBlock(pos), player, pos));
  }

  // Fails when BlockCupolaHearth.HandleInteract returns false for a built hearth clicked off its holes.
  [Fact]
  public void A_built_cupola_hearth_refuses_a_block_into_its_crucible() {
    Standing standing = StandingOf("cupolahearth");
    Assert.Contains((0, 1, 0), OpenCells(standing));
    var (world, block, player) = Placed("cupolahearth");
    var hearth = (BlockEntityCupolaFurnace)
      world.Accessor.GetBlockEntity(Origin);
    CupolaScenes.Stage(
      hearth,
      DefinitionStages.Last(BlockCupolaHearth.Definitions) + 1,
      DefinitionStages.Last(BlockCupolaHearth.Definitions)
    );
    Assert.True(hearth.IsConstructed);

    Assert.True(Swallows(world, block, player, Origin));
  }

  // Fails when that hearth's HandleInteract answers a block in hand on an unbuilt hearth's principal with
  // base's answer alone.
  [Theory]
  [InlineData("cupolahearth")]
  [InlineData("coldblasthearth")]
  public void An_unbuilt_hearth_refuses_a_block_into_its_crucible(string part) {
    Standing standing = StandingOf(part);
    Assert.Contains((0, 1, 0), OpenCells(standing));
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      standing.Part,
      $"iiex:furnace-{part}-n",
      0
    );
    world.World.Side.Returns(EnumAppSide.Server);
    var brick = new ItemStack(
      TestBlocks.Configure(new Block(), "game:brick", 903),
      2
    );

    Assert.True(player.Interact(pos, brick));
    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  // Fails when ExRightClickConstructable answers false for a click whose stage was not paid.
  [Theory]
  [InlineData("cupolahearth")]
  [InlineData("coldblasthearth")]
  public void A_block_forwarded_from_another_cell_stays_with_the_unpaid_stage(
    string part
  ) {
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      StandingOf(part).Part,
      $"iiex:furnace-{part}-n",
      0
    );
    world.World.Side.Returns(EnumAppSide.Server);
    player.ActiveSlot.Itemstack = new ItemStack(
      TestBlocks.Configure(new Block(), "game:brick", 903),
      2
    );
    var principal = new BlockSelection {
      Position = pos,
      Face = BlockFacing.UP,
    };

    Assert.True(
      (
        (IFillerInteractionTarget)world.Accessor.GetBlock(pos)
      ).OnFillerInteractStart(
        world.World,
        player.Player,
        principal,
        pos.UpCopy(2)
      )
    );
    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  // Fails when BlockCupolaHearth.HandleInteract takes a block in hand on the principal before base pays
  // the stage.
  [Fact]
  public void The_sand_stage_is_paid_with_the_sand_block_on_the_principal() {
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      StandingOf("cupolahearth").Part,
      "iiex:furnace-cupolahearth-n",
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.Sand
      ) - 1
    );
    world.World.Side.Returns(EnumAppSide.Server);
    var hearth = (BlockEntityCupolaFurnace)world.Accessor.GetBlockEntity(pos);
    Block sand = TestBlocks.Configure(new Block(), "game:sand-andesite", 904);

    Assert.True(player.Interact(pos, new ItemStack(sand, 2)));

    Assert.Equal(
      DefinitionStages.Index(
        BlockCupolaHearth.Definitions,
        CupolahearthLayout.Stages.Sand
      ),
      hearth.Stage
    );
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the stack foot's sides are not solid, so a ring or a course cannot rest on its top.
  [Fact]
  public void The_stack_foot_is_a_surface_blocks_attach_to() {
    ExBlockDef foot = StackFootDefinitions.Definitions("iiex").Single();
    Assert.True((bool)foot.ToJson()["sidesolid"]!["all"]!);
  }
}
