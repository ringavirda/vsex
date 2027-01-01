using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bill of each furnace against the furnace laid: every cell takes a real block, the courses are
/// banded and hooped from paid slots, the game's own check passes, and what went in is the bill.</summary>
[Collection(ItemViewsCollection.Name)]
public class FurnaceBillProofTests : IClassFixture<FurnaceBillProofTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() {
      Current = ItemViewsCollection.LoadIiex();
      SharedIiex.Prepare(Current);
      Recipes.Clear();
      CellOptions.Clear();
    }

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private const int Stock = 1000;
  private static readonly AssetLocation Air = new("game:air");
  private static readonly AssetLocation Filler = new("exlib:structurefiller");
  private static readonly Regex Wildcards = new(@"\{[^}]*\}");

  private static TestWorld World => Loaded.Current;

  // RecipeOf and Options by their argument, for the loaded world.
  private static readonly Dictionary<string, Made?> Recipes = [];
  private static readonly Dictionary<string, List<Option>> CellOptions = [];

  private static IWorldAccessor Game => World.World;

  private static bool Accepts(string wanted, string code) =>
    WildcardUtil.Match(new AssetLocation(wanted), new AssetLocation(code));

  private static string Turned(string code) =>
    string.Join(
      "-",
      code.Split('-').Select(s => BlockFacing.FromCode(s) == null ? s : "*")
    );

  private sealed record Made(
    int Yield,
    double Each,
    string Shape,
    List<(string Code, double Quantity)> Inputs
  );

  private static Made? RecipeOf(string code) =>
    Recipes.TryGetValue(code, out Made? made)
      ? made
      : Recipes[code] = CheapestRecipe(code);

  private static Made? CheapestRecipe(string code) {
    Made? best = null;
    foreach (GridRecipe recipe in Game.GridRecipes) {
      if (
        recipe.Output?.ResolvedItemStack
          is not { Class: EnumItemClass.Block } made
        || Turned(made.Collectible.Code.ToString()) != Turned(code)
        || recipe.ResolvedIngredients is not { } ingredients
        || ingredients.Any(i => i is { Type: not EnumItemClass.Item })
      )
        continue;
      var inputs = ingredients
        .Where(i => i != null && !i.IsTool)
        .GroupBy(i => i.Code.ToString())
        .Select(g => (g.Key, (double)g.Sum(i => i.Quantity)))
        .OrderBy(i => i.Key, StringComparer.Ordinal)
        .ToList();
      int yield = Math.Max(1, made.StackSize);
      double each = inputs.Sum(i => i.Item2) / yield;
      if (best == null || each < best.Each)
        best = new Made(
          yield,
          each,
          yield + ":" + string.Join(",", inputs.Select(i => i.Item2)),
          inputs
        );
    }
    return best;
  }

  private sealed record Option(
    string Laid,
    string Worked,
    Made Made,
    string Tool
  );

  // What a cell takes of a player: the cheapest laid blocks that pass it, else the cheapest brick that a band or
  // a hoop turns into a block that passes.
  private static List<Option> Options(string wanted, string? iron = null) =>
    CellOptions.TryGetValue(wanted + iron, out List<Option>? options)
      ? options
      : CellOptions[wanted + iron] = FindOptions(wanted, iron);

  // The cheapest way to lay a cell, or the cheapest worked with the named iron.
  private static List<Option> FindOptions(string wanted, string? iron) {
    var plain = new List<Option>();
    foreach (Block block in Game.Blocks)
      if (
        block?.Code is { Domain: "game" } code
        && Accepts(wanted, code.ToString())
        && RecipeOf(code.ToString()) is { } made
      )
        plain.Add(new Option(code.ToString(), "", made, ""));
    var worked = new List<Option>();
    foreach (string brick in BandedBrick.Bricks) {
      string laid = BandedBrick.PlacedCode(brick);
      if (RecipeOf(laid) is not { } made)
        continue;
      foreach (
        Block block in Game.Blocks.Where(b =>
          b?.Code is { Domain: "iiex" } c
          && Accepts(wanted, c.ToString())
          && (
            c.Path.StartsWith("bandedbrick-")
            || c.Path.StartsWith("hoopedbrick-")
          )
          // A lined face comes of a lined brick, never of the plain one laid here.
          && !c.Path.Contains("-linedface-")
          && c.Path.Split('-').Contains(brick)
        )
      ) {
        string tool =
          block.Code.Path.StartsWith("bandedbrick-") ? "band"
          : block.Code.Path.StartsWith("hoopedbrick-thin") ? "hoop-thin"
          : "hoop";
        worked.Add(new Option(laid, block.Code.ToString(), made, tool));
      }
    }
    if (iron != null) {
      plain.Clear();
      // A thin brick takes a thin hoop or the small band.
      worked.RemoveAll(o => o.Tool != iron);
    }
    List<Option> all =
      plain.Count > 0
      && (
        worked.Count == 0
        || plain.Min(o => o.Made.Each) <= worked.Min(o => o.Made.Each)
      )
        ? plain
        : worked;
    if (all.Count == 0)
      return all;
    double cheapest = all.Min(o => o.Made.Each);
    string shape = all.First(o => o.Made.Each == cheapest).Made.Shape;
    string tool2 = all.First(o => o.Made.Each == cheapest).Tool;
    return
    [
      .. all.Where(o =>
          o.Made.Each == cheapest && o.Made.Shape == shape && o.Tool == tool2
        )
        .DistinctBy(o => o.Laid)
        .OrderBy(o => o.Laid, StringComparer.Ordinal),
    ];
  }

  // The frame recipe's items and the stages' stacks, as the player pays them.
  private static void Raw(Block block, Dictionary<string, int> heads) {
    string code = block.Code.ToString();
    string north =
      block.Variant?["side"] != null
        ? block.CodeWithVariant("side", "n").ToString()
        : code;
    GridRecipe? frame = Game.GridRecipes.FirstOrDefault(r =>
      r.Output?.ResolvedItemStack?.Collectible?.Code?.ToString() is { } o
      && (o == code || o == north)
    );
    var stages = block
      .BlockEntityBehaviors?.FirstOrDefault(b =>
        b.Name == "ExRightClickConstructable"
      )
      ?.properties?["stages"].AsObject<ExConstructionStage[]>(null);
    if (stages == null && !block.Code.Path.StartsWith("furnace-")) {
      heads[code] = heads.GetValueOrDefault(code) + 1;
      return;
    }
    foreach (CraftingRecipeIngredient i in frame?.ResolvedIngredients ?? [])
      if (i != null && !i.IsTool)
        Add(heads, Resolved(i.Code.ToString()), i.Quantity);
    foreach (ExConstructionStage stage in stages ?? [])
      foreach (ExConstructionIngredient i in stage.RequireStacks ?? [])
        if (i.Code != null)
          Add(
            heads,
            Resolved(Wildcards.Replace(i.Code.ToString(), "*")),
            i.Quantity
          );
  }

  private static void Add(Dictionary<string, int> heads, string code, int n) =>
    heads[code] = heads.GetValueOrDefault(code) + n;

  // A tuyere is paid riveted; a wildcard of this mod's own makes is the first loaded code a route makes, as the
  // bill takes it.
  private static string Resolved(string code) {
    if (code == "@(iiex:riveted-tuyere|iiex:cast-tuyere)")
      return "iiex:riveted-tuyere";
    if (!code.StartsWith("iiex:") || !code.Contains('*'))
      return code;
    return Game.Collectibles.Where(c =>
          c?.Code != null && Accepts(code, c.Code.ToString())
        )
        .Select(c => c.Code.ToString())
        .FirstOrDefault(c =>
          Bill.Expand(Game, c, 1)
            .Any(l => l.Kind == BillLineKind.Work && l.Code == c)
        )
      ?? code;
  }

  private static bool IsLoose(string code) => code.Contains("@(");

  private static BlockEntityMultiblockStructure Anchor(string owner) =>
    owner switch {
      "coldblasthearth" => new BlockEntityBlastFurnaceCold(),
      "cupolahearth" => new BlockEntityCupolaFurnace(),
      "puddlinghearth" => new BlockEntityPuddlingFurnace(),
      _ => new BlockEntityHeatingFurnace(),
    };

  private static BlockSelection Aimed(BlockPos at) =>
    new() {
      Position = at.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

  private static bool IsLaid(string code) =>
    code.StartsWith("game:", StringComparison.Ordinal);

  // The part a cell takes: of several blocks that pass, the first whose bill melts nothing.
  private static Block PartFor(string wanted) {
    Block[] passing =
    [
      .. Game.Blocks.Where(b =>
        b?.Code != null && b.Id != 0 && Accepts(wanted, b.Code.ToString())
      ),
    ];
    return passing.FirstOrDefault(b =>
        !b.Code.Path.Contains("cast")
        && Bill.Expand(Game, b.Code.ToString(), 1)
          .Any(l => l.Kind == BillLineKind.Work && l.Code == b.Code.ToString())
        && !Bill.Expand(Game, b.Code.ToString(), 1)
          .Any(l =>
            l.Kind is BillLineKind.NoRoute or BillLineKind.MadeBy
            || l.Department
              is BillDepartment.Cupola
                or BillDepartment.Foundry
                or BillDepartment.BlastFurnace
          )
      ) ?? passing[0];
  }

  private sealed record Laying(
    StructureRig Rig,
    Dictionary<string, int> Heads,
    List<(string Code, double Count)> Leaves,
    int Bands,
    int Hoops,
    int ThinHoops,
    int SmallBands
  );

  private static Laying Lay(
    string owner,
    string side,
    BlockPos origin,
    string ring,
    int courses
  ) {
    Block ownerBlock = Game.GetBlock(
      new AssetLocation($"iiex:furnace-{owner}-{side}")
    );
    BlockEntityMultiblockStructure be = Anchor(owner);
    be.Pos = origin.Copy();
    be.Block = ownerBlock;
    World.Place(be.Pos, ownerBlock, be);
    World.Attach(be);
    // Attach does not initialize the hearth, which claims its lining corners there.
    if (be is BlockEntityBlastFurnaceCold)
      LiningCourse.ClaimCorners(World.Api, be.Pos, LiningFurnace.Blast);
    else if (be is BlockEntityCupolaFurnace)
      LiningCourse.ClaimCorners(World.Api, be.Pos, LiningFurnace.Cupola);
    StructureRig rig = StructureRig.Around(World, be, be.LayoutAngle);

    var heads = new Dictionary<string, int>();
    Raw(ownerBlock, heads);
    var blocks = new Dictionary<string, int>();
    var counts = new Dictionary<string, int>();
    var worked = new List<(BlockPos Pos, string Tool)>();
    var lining = new List<BlockPos>();
    HashSet<BlockPos> footLined = be is BlockEntityPuddlingFurnace puddler
      ? [.. StackFoot.Rows.Where(r => r.Lines).Select(puddler.FootCellPos)]
      : [];
    BlockEntityPuddlingFirebox? fire = null;
    void Put(BlockPos pos, string wanted) {
      List<Option> options = Options(
        wanted,
        wanted == IiexCodes.PuddlingRing ? ring : null
      );
      int at = counts.GetValueOrDefault(wanted);
      counts[wanted] = at + 1;
      Option pick = options[at % options.Count];
      rig.Occupy(pos, Game.GetBlock(new AssetLocation(pick.Laid)));
      blocks[pick.Laid] = blocks.GetValueOrDefault(pick.Laid) + 1;
      if (pick.Tool != "")
        worked.Add((pos, pick.Tool));
    }

    foreach ((BlockPos pos, string wanted) in rig.Cells) {
      // The pull is hung with its chimney.
      if (
        pos.Equals(origin)
        || Accepts(wanted, "game:air")
        || wanted == IiexCodes.PuddlingPull
      )
        continue;
      if (Accepts(wanted, Filler.ToString())) {
        World.Place(
          pos,
          Game.GetBlock(Filler),
          new BlockEntityStructureFiller {
            Pos = pos.Copy(),
            Principal = origin.Copy(),
          }
        );
        continue;
      }
      bool cupolaFace = wanted == IiexCodes.CupolaLining;
      if (wanted == IiexCodes.Lining || footLined.Contains(pos) || cupolaFace) {
        string common = BandedBrick.PlacedCode("fire");
        rig.Occupy(pos, Game.GetBlock(new AssetLocation(common)));
        blocks[common] = blocks.GetValueOrDefault(common) + 1;
        lining.Add(pos);
        if (cupolaFace)
          worked.Add((pos, "band"));
        continue;
      }
      if (
        Options(wanted, wanted == IiexCodes.PuddlingRing ? ring : null).Count
        > 0
      ) {
        Put(pos, wanted);
        continue;
      }
      Block part = PartFor(wanted);
      rig.Occupy(pos, part);
      Raw(part, heads);
      if (part is BlockPuddlingFirebox) {
        fire = new BlockEntityPuddlingFirebox {
          Pos = pos.Copy(),
          Block = World.GetBlock(pos),
        };
        World.Place(fire.Pos, fire.Block, fire);
        World.Attach(fire);
      }
    }

    bool chimney = owner == "puddlinghearth";
    if (chimney)
      RaiseRing(origin, side, courses, Put);
    BlockEntityTunnelDoor? top = null;
    BlockEntityTunnelDoor? coldTop =
      be is BlockEntityBlastFurnaceCold ? StandColdTop(rig) : null;
    if (be is BlockEntityCupolaFurnace) {
      top = StandCupolaParts(rig, be);
      for (int course = 0; course < CupolaHearthLayout.IronCourses; course++)
        worked.Add(
          (((ICourseIron)be).Course(origin.UpCopy(course))[0], "band")
        );
      for (int course = 0; course < 2; course++)
        worked.Add((top.Pos.UpCopy(course), "band"));
    }

    var groups = blocks
      .Select(b => (Code: b.Key, b.Value, Made: RecipeOf(b.Key)!))
      .GroupBy(b => b.Made.Shape);
    var leaves = new List<(string, double)>();
    foreach (var group in groups) {
      int total = group.Sum(g => g.Value);
      int yield = group.First().Made.Yield;
      double extra = Math.Ceiling(total / (double)yield) * yield - total;
      bool first = true;
      foreach (var g in group) {
        foreach ((string code, double quantity) in g.Made.Inputs)
          leaves.Add(
            (code, (g.Value + (first ? extra : 0)) * quantity / yield)
          );
        first = false;
      }
    }

    foreach (
      BlockEntity part in new BlockEntity?[]
      {
        be,
        fire,
        top,
      }.OfType<BlockEntity>()
    )
      if (part is ILinedPart lined) {
        CupolaScenes.Finish(part);
        foreach (int y in lined.Lining.Levels) {
          BlockPos at = lined.Lining.CellsOf(y)[0].Pos;
          BlockPos cell = part.Pos.AddCopy(at.X, at.Y, at.Z);
          World.Place(
            cell,
            Game.GetBlock(Filler),
            new BlockEntityStructureFiller {
              Pos = cell.Copy(),
              Principal = part.Pos.Copy(),
            }
          );
          lining.Add(cell);
        }
      }
    leaves.AddRange(Line(lining));

    ItemSlot band = new DummySlot(
      new ItemStack(Game.GetItem(new AssetLocation("iiex:band")), Stock)
    );
    ItemSlot hoop = new DummySlot(
      new ItemStack(Game.GetItem(new AssetLocation("iiex:hoop")), Stock)
    );
    ItemSlot thin = new DummySlot(
      new ItemStack(Game.GetItem(new AssetLocation("iiex:hoop-thin")), Stock)
    );
    ItemSlot small = new DummySlot(
      new ItemStack(Game.GetItem(new AssetLocation("iiex:band-thin")), Stock)
    );
    foreach (
      Block block in Game.Blocks.Where(b =>
        b?.Code?.Path.StartsWith("hoopedbrick") == true
      )
    )
      block.OnLoadedNative(World.Api);
    for (int sweep = 0; sweep < 30; sweep++) {
      string before = string.Join(
        ",",
        worked.Select(w => World.GetBlock(w.Pos).BlockId)
      );
      foreach ((BlockPos pos, string tool) in worked)
        if (tool == "band")
          ItemBand.TryBand(
            Game,
            ring == "band" && IsRing(pos, origin) ? small : band,
            Aimed(pos),
            false,
            true,
            out _
          );
        else
          ItemHoop.TryHoop(
            Game,
            tool == "hoop" ? hoop : thin,
            Aimed(pos),
            tool == "hoop-thin",
            false,
            true,
            out _
          );
      foreach ((BlockPos pos, _) in worked)
        World.GetBlock(pos).OnNeighbourBlockChange(Game, pos, pos);
      if (
        before
        == string.Join(",", worked.Select(w => World.GetBlock(w.Pos).BlockId))
      )
        break;
    }

    if (coldTop != null)
      for (int course = 0; course < ColdBlastTopLayout.Courses; course++) {
        bool wide = course < ColdBlastTopLayout.WideCourses;
        BlockPos cell = coldTop.Course(coldTop.Pos.UpCopy(course))[0];
        ItemBand.TryBand(
          Game,
          wide ? band : small,
          Aimed(cell),
          false,
          true,
          out _
        );
        Assert.Equal(
          wide ? CourseIron.Band : CourseIron.SmallBand,
          coldTop.IronAt(cell)
        );
      }
    if (coldTop != null)
      Add(heads, "iiex:band-thin", Stock - small.StackSize);
    if (chimney)
      FinishChimney(origin, side, heads);
    if (top != null)
      Add(heads, "iiex:band-thin", IronChimney(top));

    return new Laying(
      rig,
      heads,
      leaves,
      Stock - band.StackSize,
      Stock - hoop.StackSize,
      Stock - thin.StackSize,
      Stock - small.StackSize
    );
  }

  // The fewest courses a chimney stands with over the foot.
  private const int Courses = 7;

  // The cell at the hearth's north frame offset.
  private static BlockPos At(BlockPos hearth, string side, int x, int y, int z) {
    Vec3i off = ExOrientation.RotateOffset(
      x,
      y,
      z,
      ExOrientation.AngleFromSide(side)
    );
    return hearth.AddCopy(off.X, off.Y, off.Z);
  }

  // The stack foot is three courses high, and every course of a chimney lies over it.
  private static bool IsRing(BlockPos pos, BlockPos hearth) =>
    pos.Y >= hearth.Y + 3;

  // Ring courses over the one the layout holds, up to the given count in all, in the ring's own brick.
  private static void RaiseRing(
    BlockPos hearth,
    string side,
    int courses,
    Action<BlockPos, string> put
  ) {
    for (int y = 4; y < 3 + courses; y++)
      for (int x = 2; x <= 4; x++)
        for (int z = -2; z <= 0; z++)
          if (x != 3 || z != -1)
            put(At(hearth, side, x, y, z), IiexCodes.PuddlingRing);
  }

  // The flue block of every course, the top, the pull and its chain, hung by the player's click; the chimney then
  // reads whole.
  private static void FinishChimney(
    BlockPos hearth,
    string side,
    Dictionary<string, int> heads
  ) {
    Block flue = Game.GetBlock(
      new AssetLocation("iiex:flue-straight-tier1-ud")
    );
    for (int y = 3; y < 3 + Courses; y++) {
      World.Place(At(hearth, side, 3, y, -1), flue);
      Add(heads, "iiex:flue-straight-tier1-ns", 1);
    }

    var top = (BlockEntityPuddlingTop)Stand(
      "iiex:furnace-puddlingtop",
      side,
      At(hearth, side, 3, 3 + Courses, -1),
      heads
    );
    BlockPos pullAt = At(hearth, side, 3, 1, 1);
    var pull = (BlockEntityPuddlingPull)Stand(
      "iiex:furnace-puddlingpull",
      side,
      pullAt,
      heads
    );

    var player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    player.ActiveSlot.Itemstack = Held("iiex:chain-iron", 64);
    player.OffHandSlot.Itemstack = Held("game:hammer-iron", 1);
    pull.Block.OnBlockInteractStart(
      Game,
      player.Player,
      new BlockSelection {
        Position = pullAt.Copy(),
        Face = BlockFacing.SOUTH,
        HitPosition = new Vec3d(0.5, 0.5, 0.2),
        SelectionBoxId = BlockPuddlingPull.PullControl,
      }
    );
    Assert.Same(top, pull.ChainedTop);
    Add(heads, "iiex:chain-iron", 64 - player.ActiveSlot.StackSize);
    player.ActiveSlot.Itemstack = null;
    player.OffHandSlot.Itemstack = null;

    PuddlingChimney.Reading read = PuddlingChimney.Read(
      World.GetBlock,
      hearth,
      side,
      at =>
        Game.BlockAccessor.GetBlockEntity(at)
          is BlockEntityStackDamper { IsConstructed: true }
    );
    Assert.True(read.Metres > 0, $"chimney: {string.Join("; ", read.Missing)}");
  }

  // A finished block placed by hand, its bill taken by its frame and stages.
  private static BlockEntity Stand(
    string code,
    string side,
    BlockPos pos,
    Dictionary<string, int> heads
  ) {
    Block block = Game.GetBlock(new AssetLocation($"{code}-{side}"));
    var player = World.Player("builder");
    Vec3i front = ExOrientation.RotateOffset(
      0,
      0,
      4,
      ExOrientation.AngleFromSide(side)
    );
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      pos.X + 0.5 + front.X,
      pos.Y + 0.5,
      pos.Z + 0.5 + front.Z
    );
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        Game,
        player.Player,
        new ItemStack(block),
        Aimed(pos),
        ref failure
      ),
      failure
    );
    Assert.Equal(side, World.GetBlock(pos).Variant["side"]);
    BlockEntity entity = Game.BlockAccessor.GetBlockEntity(pos);
    HeldClickTests.Complete(entity);
    Raw(block, heads);
    return entity;
  }

  // Stands the entities of the cupola's two parts, built, the top's cells its own fillers.
  private static BlockEntityTunnelDoor StandCupolaParts(
    StructureRig rig,
    BlockEntity hearth
  ) {
    (BlockPos pos, string wanted) = rig.Cells.Single(c =>
      c.Wanted.StartsWith("iiex:furnace-cupolatop", StringComparison.Ordinal)
    );
    var top = new BlockEntityTunnelDoor {
      Pos = pos.Copy(),
      Block = Game.GetBlock(new AssetLocation(wanted)),
    };
    World.Place(pos, top.Block, top);
    World.Attach(top);
    for (int course = 0; course < 4; course++)
      foreach (BlockPos at in top.Course(pos.UpCopy(course)))
        if (!at.Equals(pos))
          World.Place(
            at,
            Game.GetBlock(Filler),
            new BlockEntityStructureFiller {
              Pos = at.Copy(),
              Principal = pos.Copy(),
            }
          );
    foreach (
      (BlockEntity part, int last) in new[]
      {
        (hearth, DefinitionStages.Last(BlockCupolaHearth.Definitions)),
        (top, DefinitionStages.Last(BlockCupolaTop.Definitions)),
      }
    )
      CupolaScenes.Stage(part, last + 1, last);
    return top;
  }

  private static BlockEntityTunnelDoor StandColdTop(StructureRig rig) {
    (BlockPos pos, string wanted) = rig.Cells.Single(c =>
      c.Wanted.StartsWith("iiex:furnace-coldblasttop", StringComparison.Ordinal)
    );
    var top = new BlockEntityTunnelDoor {
      Pos = pos.Copy(),
      Block = Game.GetBlock(new AssetLocation(wanted)),
    };
    World.Place(pos, top.Block, top);
    World.Attach(top);
    for (int course = 0; course < ColdBlastTopLayout.Courses; course++)
      foreach (BlockPos at in top.Course(pos.UpCopy(course)))
        if (!at.Equals(pos))
          World.Place(
            at,
            Game.GetBlock(Filler),
            new BlockEntityStructureFiller {
              Pos = at.Copy(),
              Principal = pos.Copy(),
            }
          );
    int last = DefinitionStages.Last(BlockColdBlastTop.Definitions);
    CupolaScenes.Stage(top, last + 1, last);
    return top;
  }

  // Bands the chimney's two courses by click, which takes no brick or mortar; returns the small bands spent.
  private static int IronChimney(BlockEntityTunnelDoor top) {
    const string brick = "game:burnedbrick-red";
    const string mortar = "game:mortar";
    var player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    player.ActiveSlot.Itemstack = Held("iiex:band-thin", 2);
    player.Hotbar[1].Itemstack = Held(brick, 64);
    player.Hotbar[2].Itemstack = Held(mortar, 64);
    player.Hotbar[3].Itemstack = null;
    player.HoldOffHand(Held("game:hammer-iron", 1));
    player
      .Entity.When(e => e.WalkInventory(Arg.Any<OnInventorySlot>()))
      .Do(call => {
        var visit = call.Arg<OnInventorySlot>();
        foreach (ItemSlot slot in player.Hotbar)
          if (!visit(slot))
            return;
      });
    foreach (int course in new[] { 2, 3 }) {
      BlockPos cell = top.Course(top.Pos.UpCopy(course))[0];
      PartIronClick.Iron(
        new StructureClick(
          Game,
          player.Player,
          Aimed(top.Pos),
          cell,
          null,
          player.ActiveSlot.Itemstack,
          false,
          false
        )
      );
      Assert.Equal(CourseIron.SmallBand, top.IronAt(cell));
    }
    Assert.Equal(64, player.Hotbar[1].StackSize);
    Assert.Equal(64, player.Hotbar[2].StackSize);
    return 2 - player.ActiveSlot.StackSize;
  }

  // Lines each bare course with the trowel; returns the brick and mortar it took from the player.
  private static List<(string Code, double Count)> Line(List<BlockPos> cells) {
    if (cells.Count == 0)
      return [];
    const string brick = "game:refractorybrick-fired-tier1";
    const string mortar = "game:mortar";
    var player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    player.ActiveSlot.Itemstack = Held("iiex:trowel-iron", 1);
    player.Hotbar[1].Itemstack = Held(brick, 64);
    player.Hotbar[2].Itemstack = Held(brick, 64);
    player.Hotbar[3].Itemstack = Held(mortar, 64);
    player.Hotbar[4].Itemstack = Held(brick, 64);
    foreach (BlockPos pos in cells)
      if (
        World.GetBlock(pos).Code.Equals(Filler)
        || LiningCourse.IsBare(World.GetBlock(pos))
      )
        Assert.True(
          LiningAct.TryLine(Game, player.Player, pos, out string failure),
          failure
        );
    return
    [
      (
        brick,
        192
          - player.Hotbar[1].StackSize
          - player.Hotbar[2].StackSize
          - player.Hotbar[4].StackSize
      ),
      (mortar, 64 - player.Hotbar[3].StackSize),
    ];
  }

  private static ItemStack Held(string code, int count) =>
    new(Game.GetItem(new AssetLocation(code)), count);

  // The iron the player fits to the puddling furnace's laid walls and stack foot, which the laying here leaves off.
  private static readonly (string Iron, int Count)[] Casing =
  [
    ("iiex:castplate-casing", 71),
    ("iiex:castbuckstay", 37),
    ("iiex:band", 9),
    ("iiex:bolt", 17),
  ];

  private static Laying Laid(
    string owner,
    string side,
    int x,
    string ring,
    int courses
  ) {
    var origin = new BlockPos(x, 100, x);
    Laying laid = Lay(owner, side, origin, ring, courses);
    Assert.True(
      laid.Rig.Missing == 0,
      $"{owner}-{side}: {laid.Rig.Missing} cells unsatisfied.{laid.Rig.MissingReport}"
    );
    if (owner == "puddlinghearth")
      Assert.Equal(
        ring == "band" ? (0, courses) : (courses, 0),
        (laid.ThinHoops, laid.SmallBands)
      );
    return laid;
  }

  private static string Prove(string owner, string side, int x, string ring) {
    Laying laid = Laid(owner, side, x, ring, 1);

    var heads = new Dictionary<string, int>(laid.Heads);
    Add(heads, "iiex:band", laid.Bands);
    Add(heads, "iiex:hoop", laid.Hoops);
    Add(heads, "iiex:hoop-thin", laid.ThinHoops);
    if (owner == "puddlinghearth")
      foreach ((string iron, int count) in Casing)
        Add(heads, iron, count);
    List<BillLine> went = Bill.Expand(
        Game,
        [
          .. heads
            .Where(h => h.Value > 0 && !IsLoose(h.Key))
            .Select(h => new BillHead(h.Key, h.Value)),
        ]
      )
      .ToList();
    var supply = new List<(string Key, double Count)>();
    foreach (BillLine line in went)
      if (Counted(line))
        supply.Add((Key(line), line.Count));
    supply.AddRange(laid.Leaves.Select(l => (l.Code, l.Count)));
    supply.AddRange(
      heads.Where(h => IsLoose(h.Key)).Select(h => (h.Key, (double)h.Value))
    );

    string head = $"iiex:furnace-{owner}-{side}";
    var bill = Bill.Expand(Game, head, 1)
      .Where(Counted)
      .GroupBy(Key)
      .ToDictionary(g => g.Key, g => g.Sum(l => l.Count));
    var room = new Dictionary<string, double>(bill);
    var report = new List<string>();
    foreach (
      (string key, double count) in supply.OrderBy(x =>
        bill.Keys.Count(t => Takes(t, x.Key))
      )
    ) {
      double left = count;
      foreach (
        string target in bill
          .Keys.Where(t => Takes(t, key))
          .OrderBy(t => Narrow(t))
      ) {
        double take = Math.Min(left, room[target]);
        room[target] -= take;
        left -= take;
        if (left < 1e-6)
          break;
      }
      if (left >= 1e-6)
        report.Add($"went in, not billed: {key} x{left}");
    }
    foreach ((string key, double rest) in room)
      if (rest >= 1e-6)
        report.Add($"billed, not gone in: {key} x{rest}");
    Assert.True(
      report.Count == 0,
      $"{head}: bands {laid.Bands}, hoops {laid.Hoops}+{laid.ThinHoops}\n"
        + string.Join("\n", report)
    );
    return string.Join("\n", bill.Select(b => $"{b.Key} x{b.Value}"));
  }

  private static bool Counted(BillLine line) =>
    line.Kind is BillLineKind.Store or BillLineKind.Any
    || (
      line.Kind == BillLineKind.Work
      && line.Department != BillDepartment.Erecting
      && line.Code.StartsWith("iiex:")
      && !line.Code.StartsWith("iiex:furnace-")
    );

  private static string Key(BillLine line) =>
    line.Kind == BillLineKind.Work ? "work|" + line.Code : line.Code;

  private static bool Takes(string pattern, string code) =>
    pattern == code
    || (
      !pattern.StartsWith("work|")
      && !code.StartsWith("work|")
      && Matches(pattern, code)
    );

  private static bool Matches(string pattern, string code) =>
    pattern.StartsWith("@(")
      ? Regex.IsMatch(code, "^" + pattern[1..] + "$")
      : Accepts(pattern, code);

  private static int Narrow(string pattern) =>
    Game.Collectibles.Count(c =>
      c?.Code != null
      && !pattern.StartsWith("work|")
      && Matches(pattern, c.Code.ToString())
    );

  [Theory]
  [InlineData("coldblasthearth", "n", 1000)]
  [InlineData("coldblasthearth", "e", 2000)]
  [InlineData("cupolahearth", "n", 3000)]
  [InlineData("puddlinghearth", "n", 4000, "hoop-thin")]
  [InlineData("puddlinghearth", "e", 6000, "hoop-thin")]
  [InlineData("puddlinghearth", "s", 7000, "hoop-thin")]
  [InlineData("puddlinghearth", "w", 8000, "hoop-thin")]
  [InlineData("heatingcore-tier1", "n", 5000)]
  // Fails when a furnace laid cell by cell with real bricks, bands and hoops goes in other than its bill says, or the game's check refuses what the bill's cells lay.
  public void What_went_in_is_the_bill(
    string owner,
    string side,
    int x,
    string? ring = null
  ) => Prove(owner, side, x, ring!);

  [Theory]
  [InlineData("hoop-thin", 9000)]
  [InlineData("band", 10000)]
  // Fails when a chimney ringed on every course, in thin hoops or in small bands, leaves a cell unsatisfied or reads unfinished.
  public void A_chimney_ringed_on_every_course_stands(string ring, int x) =>
    Laid("puddlinghearth", "n", x, ring, Courses);
}
