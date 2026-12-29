using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The as-built maps of the hooped cores: the hooped block every brick cell ends with once a player has laid and hooped it.</summary>
public class AsBuiltMapTests {
  [Collection(ItemViewsCollection.Name)]
  public class HoopedCoresInTheLoadedGame
    : IClassFixture<HoopedCoresInTheLoadedGame.Loaded> {
    public sealed class Loaded : IDisposable {
      public static TestWorld Current { get; private set; } = null!;

      public Loaded() => Current = Load();

      private static TestWorld Load() {
        TestWorld world = ItemViewsCollection.LoadIiex();
        foreach (
          Block block in world.World.Blocks.Where(b =>
            b?.Code?.Path.StartsWith("hoopedbrick") == true
          )
        )
          block.OnLoadedNative(world.Api);
        return world;
      }

      public void Dispose() {
        Current.Dispose();
        ItemViewsCollection.Reseed();
      }
    }

    private static TestWorld World => Loaded.Current;

    private const string Laid = "game:refractorybricks-good-tier1";

    private const int SettleSweeps = 8;

    private const int CourseClickLimit = 20;

    // `#` is the wide brick (43) and `n` the thin brick y6-y8 (23), each "refractory brick or its hooped block"; the layout is "a round, hooped, brick cupola", so every course y0-y8 is hooped, the wide ones with iiex:hoop and the thin ones with iiex:hoop-thin.
    private static readonly int[] CupolaCourses = [3, 4];

    // The layout's ring `n`: 8 cells round the bore on y3, the lowest course of the chimney.
    private static readonly int[] PuddlingCourses = [3];

    private sealed record Core(
      string Name,
      ExBlockDef Def,
      BlockPos Origin,
      int[] Courses
    );

    private static Core Of(string name) =>
      name switch {
        "cupolahearth" => new(
          name,
          BlockCupolaHearth.Definitions("iiex").Single(),
          new BlockPos(8000, 100, 8000),
          CupolaCourses
        ),
        _ => new(
          name,
          BlockPuddlingHearth.Definitions("iiex").Single(),
          new BlockPos(9000, 100, 9000),
          PuddlingCourses
        ),
      };

    private static BlockPos At(Core core, Vec3i cell) =>
      new(
        core.Origin.X + cell.X,
        core.Origin.Y + cell.Y,
        core.Origin.Z + cell.Z
      );

    private static Block Get(string code) =>
      World.World.GetBlock(new AssetLocation(code));

    private static void Set(string code, BlockPos pos) =>
      World.Accessor.SetBlock(Get(code).BlockId, pos);

    private static BlockSelection Aimed(BlockPos at) =>
      new() {
        Position = at.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      };

    private static bool IsBrickGlyph(string glyph) =>
      glyph
        is IiexCodes.CupolaLining
          or IiexCodes.Hooped
          or IiexCodes.PuddlingRing;

    private static List<(Vec3i Cell, string Glyph)> LayoutOf(Core core) =>
      [.. FurnaceLayoutRig.LayoutOf(core.Def).Select(c => (c.Key, c.Value))];

    private static (List<(Vec3i Cell, string Code)> Cells, int Bricks) Build(
      Core core
    ) {
      var layout = LayoutOf(core);
      var bricks = new List<(Vec3i Cell, string Glyph)>();
      foreach ((Vec3i cell, string glyph) in layout) {
        if (IsBrickGlyph(glyph)) {
          Set(Laid, At(core, cell));
          bricks.Add((cell, glyph));
        }
      }

      foreach ((Vec3i cell, string glyph) in layout)
        if (glyph == ExCodes.Filler && core.Name == "cupolahearth")
          World.Place(
            At(core, cell),
            Get(ExCodes.Filler),
            new BlockEntityStructureFiller {
              Pos = At(core, cell),
              Principal = core.Origin.Copy(),
            }
          );

      var player = World.Player();
      player.ActiveSlot.Itemstack = new ItemStack(
        World.World.GetItem(new AssetLocation("iiex:hoop")),
        1
      );
      ItemSlot slot = player.ActiveSlot;
      foreach (int y in core.Courses) {
        var course = bricks.Where(b => b.Cell.Y == y).ToList();
        bool thin = course.All(b => b.Glyph is IiexCodes.PuddlingRing);
        Click(
          core,
          course.Select(b => b.Cell),
          at =>
            ItemHoop.TryHoop(
              World.World,
              slot,
              Aimed(at),
              thin,
              true,
              true,
              out _
            )
        );
      }

      for (int sweep = 0; sweep < SettleSweeps; sweep++) {
        int changed = 0;
        foreach ((Vec3i cell, _) in bricks) {
          BlockPos at = At(core, cell);
          Block block = World.GetBlock(at);
          if (block is not BlockHoopedBrick)
            continue;
          int before = block.BlockId;
          block.OnNeighbourBlockChange(World.World, at, at);
          if (World.GetBlock(at).BlockId != before)
            changed++;
        }
        if (changed == 0)
          break;
      }

      return (
        [
          .. bricks
            .Select(b => b.Cell)
            .OrderBy(c => c.Y)
            .ThenBy(c => c.Z)
            .ThenBy(c => c.X)
            .Select(c => (c, World.GetBlock(At(core, c)).Code.ToString())),
        ],
        bricks.Count
      );
    }

    /// <summary>Clicks every brick of a course until a pass through it changes no block.</summary>
    private static void Click(
      Core core,
      IEnumerable<Vec3i> course,
      System.Func<BlockPos, bool> use
    ) {
      Vec3i[] cells = [.. course];
      for (int pass = 0; pass < CourseClickLimit; pass++) {
        string Snapshot() =>
          string.Join(
            ",",
            cells.Select(c => World.GetBlock(At(core, c)).BlockId)
          );
        string before = Snapshot();
        foreach (Vec3i cell in cells)
          use(At(core, cell));
        if (Snapshot() == before)
          return;
      }
    }

    private static string Text(Core core, List<(Vec3i Cell, string Code)> cells) {
      var text = new StringBuilder();
      text.Append(
        $"{{\n  \"structure\": \"{core.Name}\",\n  \"frame\": \"offsets\",\n  \"cells\": [\n"
      );
      text.Append(
        string.Join(
          ",\n",
          cells.Select(c =>
            $"    {{ \"x\": {c.Cell.X}, \"y\": {c.Cell.Y}, \"z\": {c.Cell.Z}, \"code\": \"{c.Code}\" }}"
          )
        )
      );
      text.Append("\n  ]\n}\n");
      return text.ToString();
    }

    private static string FilePath(Core core) =>
      Path.Combine(
        RepoPaths.Mod("iiex"),
        "tests",
        "Data",
        "asbuilt",
        core.Name + ".json"
      );

    [Theory]
    [InlineData("cupolahearth")]
    [InlineData("puddlinghearth")]
    // Fails when hooping a course, or the settle sweep after them, ends with another brick than the checked-in map holds, or the map is not rewritten with EXMOD_ASBUILT_WRITE=1.
    public void The_built_core_matches_its_map_file(string name) {
      Core core = Of(name);
      string text = Text(core, Build(core).Cells);
      if (
        System.Environment.GetEnvironmentVariable("EXMOD_ASBUILT_WRITE") == "1"
      ) {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath(core))!);
        File.WriteAllText(FilePath(core), text);
      }

      Assert.Equal(
        File.ReadAllText(FilePath(core)).ReplaceLineEndings("\n"),
        text
      );
    }

    [Theory]
    [InlineData("cupolahearth")]
    [InlineData("puddlinghearth")]
    // Fails when the map leaves out a brick-glyph cell of the layout or lists one that is not.
    public void The_map_holds_every_brick_cell_of_the_layout(string name) {
      Core core = Of(name);
      var expected = LayoutOf(core)
        .Where(c => IsBrickGlyph(c.Glyph))
        .Select(c => (c.Cell.X, c.Cell.Y, c.Cell.Z))
        .OrderBy(c => c)
        .ToList();

      var (cells, bricks) = Build(core);

      Assert.Equal(bricks, cells.Count);
      Assert.Equal(
        expected,
        cells
          .Select(c => (c.Cell.X, c.Cell.Y, c.Cell.Z))
          .OrderBy(c => c)
          .ToList()
      );
    }

    [Theory]
    [InlineData("cupolahearth")]
    [InlineData("puddlinghearth")]
    // Fails when a cell of the thin glyph ends in a wide hooped brick, a refractory brick left unhooped, or a thin kind lands on a wide cell.
    public void Thin_kinds_stand_only_on_thin_glyph_cells(string name) {
      Core core = Of(name);
      var glyphs = LayoutOf(core)
        .ToDictionary(c => (c.Cell.X, c.Cell.Y, c.Cell.Z), c => c.Glyph);

      var wrong = new List<string>();
      foreach ((Vec3i cell, string code) in Build(core).Cells) {
        bool thinCell =
          glyphs[(cell.X, cell.Y, cell.Z)] is IiexCodes.PuddlingRing;
        bool hooped = code.StartsWith("iiex:hoopedbrick-");
        bool thinKind = code.StartsWith("iiex:hoopedbrick-thin");
        if (!hooped || thinKind != thinCell)
          wrong.Add($"{cell.X},{cell.Y},{cell.Z}: {code}");
      }

      Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
  }
}
