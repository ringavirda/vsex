using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Assembling;
using ExpandedLib.Checks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex megablock stands from one click on flat ground, from each of the four looks, through the
/// placement the game makes of the aimed ground cell, and the ghost the preview draws is the block and the cell the
/// click puts down. A class of the library, iiex or a sample that overrides <c>TryPlaceBlock</c> is excused by
/// name.</summary>
[Collection(HarmonyCollection.Name)]
public class ClickPlacementLawGuards(ITestOutputHelper output) {
  internal static readonly (string Look, Vec3d Eye)[] Looks =
  [
    ("north", new Vec3d(0.5, 0.5, -3.5)),
    ("east", new Vec3d(4.5, 0.5, 0.5)),
    ("south", new Vec3d(0.5, 0.5, 4.5)),
    ("west", new Vec3d(-3.5, 0.5, 0.5)),
  ];

  /// <summary>Megablocks that are put down by another click: the pit flasks and the sand bed by the diagram at a
  /// dug pit, the ladle support through a cell of a ladle.</summary>
  internal static readonly HashSet<string> Exceptions =
  [
    "iiex:casting-floorflask",
    "iiex:casting-longflask",
    "iiex:casting-sandbed",
    "iiex:molten-ladlesupport",
  ];

  /// <summary>Area and class that overrides <c>TryPlaceBlock</c>, and why. The area is <c>lib</c>, <c>iiex</c> or
  /// the sample's id. Every entry must still name an override.</summary>
  private static readonly Dictionary<string, string> Overriding = new() {
    ["lib BlockFilledMegastructure"] =
      "carries the placement pipeline itself: MegablockPlacing",
    ["lib BlockBehaviorExOrientable"] =
      "carries the placement pipeline itself: a megablock goes through MegablockPlacing, any "
      + "other block is turned and set after its CanPlaceBlock",
    ["lib BlockBehaviorHandAssembly"] =
      "carries the placement pipeline itself: its first step, the hand-assembly gate",
    ["lib BlockNetworkNode"] =
      "takes its orientation from the neighbouring network and keeps the choices for its entity",
    ["lib BlockExStairs"] =
      "one cell; picks its variant from the face and the hit point and sets it",
    ["lib BlockBehaviorExOmniRotatable"] =
      "one cell; picks its variant from the place mode, the face and the hit point and sets it",
    ["iiex BlockAxleWall"] =
      "one cell; its rotation follows the neighbouring axle and its refusal depends on that rotation",
    ["iiex BlockLadleSupport"] =
      "never placed in a cell: a click on a ladle attaches it",
    ["iiex BlockSmokeStackIntake"] =
      "one cell; turns its front to the flue or opening it is set against, else to the player, and is set after "
      + "its CanPlaceBlock",
    ["twintubblower BlockTwinTubBlower"] =
      "turns by the player's look alone and sets that variant, taking no orientation from the "
      + "network",
  };

  private static readonly Regex TypeDeclaration = new(
    @"\b(?:class|record)\s+(?!where\b)(?<type>\w+)"
  );

  private static readonly Regex PlacementOverride = new(
    @"\boverride\s+bool\s+TryPlaceBlock\s*\("
  );

  /// <summary>The classes in <paramref name="source"/> that override <c>TryPlaceBlock</c>, each override given to
  /// the innermost class whose body holds it.</summary>
  /// <param name="source">The text of one C# file; comments and string literals are not read.</param>
  public static IReadOnlyList<string> PlacementOverriders(string source) =>
    Declarers(source, PlacementOverride);

  /// <summary>The classes in <paramref name="source"/> whose body holds a match of
  /// <paramref name="member"/>, one entry a match, each given to the innermost such class.</summary>
  /// <param name="source">The text of one C# file; comments and string literals are not read.</param>
  /// <param name="member">The declaration looked for.</param>
  internal static IReadOnlyList<string> Declarers(string source, Regex member) {
    string code = HarnessUse.CodeOnly(source);
    var bodies = new List<(string Type, int Open, int End)>();
    foreach (Match type in TypeDeclaration.Matches(code)) {
      int open = code.IndexOfAny(['{', ';'], type.Index + type.Length);
      if (open >= 0 && code[open] == '{')
        bodies.Add(
          (
            type.Groups["type"].Value,
            open,
            HarnessUse.Close(code, open + 1, '}')
          )
        );
    }
    return
    [
      .. member
        .Matches(code)
        .Select(m =>
          bodies.Last(b => b.Open < m.Index && m.Index < b.End).Type
        ),
    ];
  }

  /// <summary>Whether the preview's ghost is not the block and the cell the click puts down.</summary>
  /// <param name="drawn">Whether the preview drew a ghost at all.</param>
  /// <param name="refused">Whether the ghost is drawn refused.</param>
  /// <param name="cell">The cell the ghost shows; ignored when nothing is drawn.</param>
  /// <param name="ghostCode">The code of the block the ghost shows; ignored when nothing is drawn.</param>
  /// <param name="principal">The cell the click put the block in.</param>
  /// <param name="placedCode">The code of the block the click put down.</param>
  /// <returns>True when nothing is drawn, the ghost is refused, or it shows another cell or block.</returns>
  public static bool GhostDiffers(
    bool drawn,
    bool refused,
    BlockPos? cell,
    AssetLocation? ghostCode,
    BlockPos principal,
    AssetLocation placedCode
  ) => !drawn || refused || !principal.Equals(cell) || ghostCode != placedCode;

  // Fails when a megablock's click on flat ground is refused, raises fewer fillers than its footprint, or is drawn
  // by the preview as another block or cell: a block with fillers below its principal and no lift.
  [Fact]
  public void Every_megablock_stands_from_one_click_on_flat_ground() {
    using var fixture = new HarmonyFixture(
      "iiex.clickplacement",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    Block ground = BlockLaws.Solid(world);
    var sites = new BlockLaws.Sites();
    TestPlayer player = world.Player("placer");
    player.GameMode = EnumGameMode.Survival;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    var findings = new List<string>();
    var judged = new List<string>();

    foreach (
      IGrouping<string, Block> type in Premise.NotEmpty(
        BlockLaws.Blocktypes(world, "iiex"),
        "iiex block types"
      )
    ) {
      Block held = type.First();
      if (
        MegablockFootprint.Of(held) == null
        || held is BlockStructureFiller
        || InteractionLaw.Unplaceable(held)
        || HandAssemblySpec.Of(held) != null
        || BlockLaws.Signals(world, held).Footprint.Count == 0
        || Exceptions.Contains(BlockLaws.TypeOf(held))
      )
        continue;
      judged.Add(BlockLaws.TypeOf(held));
      foreach ((string look, Vec3d eye) in Looks) {
        BlockPos at = sites.Next();
        for (int dx = -8; dx <= 8; dx++)
          for (int dz = -8; dz <= 8; dz++)
            world.Accessor.SetBlock(
              ground.BlockId,
              new BlockPos(at.X + dx, at.Y - 1, at.Z + dz)
            );
        player.Entity.Pos.SetPos(at.X + eye.X, at.Y + eye.Y, at.Z + eye.Z);
        var aimed = new BlockSelection {
          Position = at.DownCopy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        };
        BlockSelection placing = aimed.Clone();
        placing.Position = at.Copy();
        placing.DidOffset = true;

        ShapeAim? ghost = CollectibleBehaviorMegablockPreview.Aim(
          world.World,
          held,
          player.Player,
          aimed
        );
        string failure = "";
        bool went;
        try {
          went = held.TryPlaceBlock(
            world.World,
            player.Player,
            new ItemStack(held),
            placing,
            ref failure
          );
        } catch (System.Exception e) {
          findings.Add(
            $"{held.Code} clicked from the {look} threw {e.Message}"
          );
          continue;
        }
        if (!went) {
          findings.Add(
            $"{held.Code} clicked from the {look} is refused ({failure})"
          );
          continue;
        }
        BlockPos? principal = null;
        for (int y = 0; y <= 6 && principal == null; y++) {
          BlockPos cell = at.UpCopy(y);
          Block b = world.GetBlock(cell);
          if (
            b is not BlockStructureFiller
            && b.Id != 0
            && BlockLaws.TypeOf(b) == BlockLaws.TypeOf(held)
          )
            principal = cell;
        }
        if (principal == null) {
          findings.Add(
            $"{held.Code} clicked from the {look} stands nowhere above the click"
          );
          continue;
        }
        Block placed = world.GetBlock(principal);
        int declared = MegablockFootprint
          .Of(placed)!
          .ReservedCellsAt(world.World, principal)
          .Count(c => !c.Pos.Equals(principal));
        int standing = BlockLaws.FillersOf(world, principal).Length;
        if (standing != declared)
          findings.Add(
            $"{placed.Code} clicked from the {look} raised {standing} of its {declared} filler cells"
          );
        if (
          GhostDiffers(
            ghost is not null,
            ghost?.Refused ?? false,
            ghost?.Cell,
            ghost?.Placed.Code,
            principal,
            placed.Code
          )
        )
          findings.Add(
            $"{held.Code} clicked from the {look} puts {placed.Code} at {principal}; the ghost shows "
              + (
                ghost is { } g
                  ? $"{g.Placed.Code} at {g.Cell}, refused {g.Refused}"
                  : "nothing"
              )
          );
      }
    }
    output.WriteLine($"{judged.Count} megablocks: {string.Join(", ", judged)}");
    foreach (string finding in findings)
      output.WriteLine("  " + finding);
    Assert.NotEmpty(judged);
    Assert.Empty(findings);
  }

  // Fails when a turned megablock aimed at an unfinished multiblock with sneak and sprint held is placed: its
  // placement override hands the outline rule a selection aimed at another cell.
  [Fact]
  public void Both_keys_at_an_unfinished_multiblock_place_no_turned_megablock() {
    using var fixture = new HarmonyFixture(
      "iiex.clickplacement.outline",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    var sites = new BlockLaws.Sites();
    TestPlayer player = world.Player("placer");
    player.GameMode = EnumGameMode.Survival;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    Block core = world.World.GetBlock(
      new AssetLocation("iiex:furnace-cokeovencore-n")
    );
    var findings = new List<string>();
    var judged = new List<string>();

    foreach (
      Block held in BlockLaws
        .Blocktypes(world, "iiex")
        .SelectMany(g => g)
        .GroupBy(v =>
          PlacementLaw.HeldKey(v, [.. BlockSignals.PlacedGroupsOf(v)])
        )
        .Select(g => g.First())
    ) {
      if (
        held is BlockStructureFiller
        || Exceptions.Contains(BlockLaws.TypeOf(held))
        || MegablockStands.Of(world.World, held, new BlockPos(0, 0, 0)).Count
          == 0
      )
        continue;
      judged.Add(held.Code.ToString());
      foreach ((string look, Vec3d eye) in Looks) {
        BlockPos at = sites.Next();
        player.Entity.Controls.CtrlKey = false;
        player.Entity.Controls.ShiftKey = false;
        player.Entity.Pos.SetPos(at.X + eye.X, at.Y + eye.Y, at.Z + eye.Z);
        string failure = "";
        Assert.True(
          core.TryPlaceBlock(
            world.World,
            player.Player,
            new ItemStack(core),
            new BlockSelection {
              Position = at.Copy(),
              Face = BlockFacing.UP,
              HitPosition = new Vec3d(0.5, 1, 0.5),
              DidOffset = true,
            },
            ref failure
          ),
          failure
        );
        Assert.NotNull(
          BlockBehaviorMultiblockStructure.ResolveIncompleteAnchor(
            world.World,
            at
          )
        );
        player.Entity.Pos.SetPos(at.X + eye.X, at.Y + 1 + eye.Y, at.Z + eye.Z);
        player.Entity.Controls.CtrlKey = true;
        player.Entity.Controls.ShiftKey = true;
        var placing = new BlockSelection {
          Position = at.UpCopy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
          DidOffset = true,
        };
        bool went = held.TryPlaceBlock(
          world.World,
          player.Player,
          new ItemStack(held),
          placing,
          ref failure
        );
        if (went || failure != "__ignore__")
          findings.Add(
            $"{held.Code} clicked from the {look}: placed {went}, code '{failure}'"
          );
      }
    }
    output.WriteLine($"{judged.Count} megablocks: {string.Join(", ", judged)}");
    foreach (string finding in findings)
      output.WriteLine("  " + finding);
    Assert.Contains("iiex:forming-shear-n", judged);
    Assert.Empty(findings);
  }

  // Fails when a ghost that is missing, refused, on another cell or another block passes as the click's (mutant:
  // GhostDiffers returns false).
  [Fact]
  [PlantedDefect(typeof(ClickPlacementLawGuards), nameof(GhostDiffers))]
  public void A_ghost_that_is_not_the_click_is_told_apart() {
    var at = new BlockPos(1, 2, 3);
    var code = new AssetLocation("iiex:a");

    Assert.False(GhostDiffers(true, false, at, code, at, code));
    Assert.True(GhostDiffers(false, false, null, null, at, code));
    Assert.True(GhostDiffers(true, true, at, code, at, code));
    Assert.True(GhostDiffers(true, false, at.UpCopy(), code, at, code));
    Assert.True(
      GhostDiffers(true, false, at, new AssetLocation("iiex:b"), at, code)
    );
  }

  // Fails when a class that overrides TryPlaceBlock is not excused by name, or an excused class is gone or no
  // longer overrides it.
  [Fact]
  public void Every_placement_override_is_excused_by_name() {
    IEnumerable<(string Area, string Folder)> areas = RepoManifest
      .Samples.Keys.Select(id => (id, RepoPaths.Src(id)))
      .Prepend(("iiex", RepoPaths.Src("iiex")))
      .Prepend(("lib", Path.Combine(RepoPaths.Root, "lib", "src")));
    var found = new List<string>();
    foreach ((string area, string folder) in areas)
      foreach (
        string file in Premise.NotEmpty(
          Directory
            .EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f =>
              !f.Contains("/bin/", StringComparison.Ordinal)
              && !f.Contains("/obj/", StringComparison.Ordinal)
            ),
          $"C# files of {area}"
        )
      )
        found.AddRange(
          PlacementOverriders(File.ReadAllText(file))
            .Select(type => $"{area} {type}")
        );

    FindingLists.Assert(found, new Dictionary<string, string>(), Overriding);
  }

  // Fails when an override goes unread, is given to another class, or is read from a comment or a string (mutant:
  // PlacementOverriders reads the source as it stands).
  [Fact]
  [PlantedDefect(typeof(ClickPlacementLawGuards), nameof(PlacementOverriders))]
  public void An_override_of_the_placement_is_told_by_its_class() {
    const string source = """
      // public override bool TryPlaceBlock( in a class Commented
      class First { string text = "override bool TryPlaceBlock("; }
      class Second<T> : Block where T : class {
        private record Nested(int Value) { }
        public override bool TryPlaceBlock(IWorldAccessor world) => true;
      }
      class Third { public override bool CanPlaceBlock() => true; }
      """;

    Assert.Equal(["Second"], PlacementOverriders(source));
  }
}
