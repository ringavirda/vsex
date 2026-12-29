using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>
/// Ties a megablock's drawn mesh to the cells it reserves - the mirrored-layout defect, which reads
/// as consistent in every file while the machine draws its body where its collision is not.
/// </summary>
public class FootprintTests {
  // Families drawn along one side and reserving cells along the other, the mirrored layout. A gate
  // that stops reaching them says nothing while still passing.
  private static readonly string[] MustBeChecked =
  [
    "iiex:casting-sandbed",
    "iiex:enginehorizontal",
    "iiex:enginewatt",
  ];

  // The trees the family's megablocks live in: the block files of iiex (several of them shapeless,
  // drawn as a unit cube).
  private static readonly string[] Trees = ["mods/iiex/assets/iiex/blocktypes"];

  [Fact]
  public void A_demo_megablock_turns_its_declared_footprint_onto_its_drawn_body() {
    BlockIndex index = BlockIndex.Build([FixturePath.Of("schematic")]);
    // The body is authored along -z and the footprint along +z, so the half turn is what brings
    // the two together - what the engines state as structureTurn and this fixture leaves out.
    Layout north = Layout.Load(
      FixturePath.Of("schematic/mods/demo/assets/demo/blocktypes/mega.json"),
      "mega-north"
    );
    Assert.Equal(180, Footprint.FrameAngle(north, index));
    Assert.Equal(
      [new Offset(0, 0, -1)],
      Footprint.Placed(north, index).Fillers
    );
  }

  [Fact]
  public void A_demo_megablock_keeps_the_frame_at_every_facing() {
    BlockIndex index = BlockIndex.Build([FixturePath.Of("schematic")]);
    foreach (
      (string side, int spin, int frame) in new[]
      {
        ("north", 0, 180),
        ("east", 270, 90),
        ("south", 180, 0),
        ("west", 90, 270),
      }
    ) {
      Layout layout = Layout.Load(
        FixturePath.Of("schematic/mods/demo/assets/demo/blocktypes/mega.json"),
        $"mega-{side}"
      );
      Assert.Equal(spin, (int)index.Resolve(layout.Principal!)!.RotateY);
      Assert.Equal(frame, Footprint.FrameAngle(layout, index));
    }
  }

  [Fact]
  public void A_spin_inside_the_allowance_is_kept_though_another_turn_covers_better() {
    BlockIndex index = BlockIndex.Build([FixturePath.Of("frame")]);
    Layout layout = Layout.Load(
      FixturePath.Of("frame/mods/demo/assets/demo/blocktypes/frameslack.json")
    );
    Footprint.Box mesh = Footprint.PrincipalMesh(layout, index)!.Value;
    Footprint.Box cells = Footprint.CellBox(Footprint.Cells(layout));
    Assert.InRange(Footprint.Excess(mesh, cells), 0.1, Footprint.Overhang);
    Assert.Equal([180], Footprint.Frames(mesh, cells));
    Assert.Equal(0, Footprint.FrameAngle(layout, index));
  }

  [Fact]
  public void A_spin_past_the_allowance_is_kept_inside_the_family_pin() {
    BlockIndex index = BlockIndex.Build([FixturePath.Of("frame")]);
    Layout layout = Layout.Load(
      FixturePath.Of(
        "frame/mods/iiex/assets/iiex/blocktypes/forming-lathe.json"
      )
    );
    Footprint.Box mesh = Footprint.PrincipalMesh(layout, index)!.Value;
    Footprint.Box cells = Footprint.CellBox(Footprint.Cells(layout));
    double excess = Footprint.Excess(mesh, cells);
    Assert.InRange(
      excess,
      Footprint.Overhang + 0.01,
      Footprint.Pins["iiex:forming-lathe"].Overhang
    );
    Assert.Equal([180], Footprint.Frames(mesh, cells));
    Assert.Equal(0, Footprint.FrameAngle(layout, index));
  }

  [Fact]
  public void Every_megablock_draws_inside_the_footprint_the_game_turns_it_to() {
    var report = new StringBuilder();
    var failures = new List<string>();
    var pinned = new HashSet<string>(StringComparer.Ordinal);
    var seen = new HashSet<string>(StringComparer.Ordinal);
    foreach (string tree in Trees) {
      string root = FixturePath.Tree(tree);
      BlockIndex index = BlockIndex.Build(BlockIndex.DefaultRoots(root));

      foreach (string file in Megablocks(root)) {
        foreach (Variant variant in index.VariantsOf(file)) {
          Layout layout = Layout.Load(file, variant.Path);
          if (Footprint.PrincipalMesh(layout, index) is not { } mesh)
            continue; // no shape file of its own: a unit cube fills the principal's own cell
          string family = Footprint.Family(variant.Code);
          seen.Add(family);
          (double overhang, string why) = Footprint.Pins.TryGetValue(
            family,
            out Footprint.Pin pin
          )
            ? (pin.Overhang, pin.Why)
            : (Footprint.Overhang, "");

          Footprint.Box declared = Footprint.CellBox(Footprint.Cells(layout));
          int game = StructureAngle(variant);
          Footprint.Box placed = Footprint.Turned(declared, game);
          int drawn = Footprint.FrameAngle(layout, index);
          double excess = Footprint.Excess(mesh, placed);
          report.AppendLine(
            $"{variant.Code} spin={(int)index.Resolve(variant.Code)!.RotateY} game={game} drawn={drawn} "
              + $"excess={excess:0.###}"
          );

          if (Footprint.Misfit(mesh, placed, overhang) is { } misfit)
            failures.Add($"{variant.Code} ({Path.GetFileName(file)}) {misfit}");
          // The angles themselves may differ where the footprint cannot tell two turns apart; the
          // cells they land on may not.
          IReadOnlyList<Offset> placedCells = Footprint.Cells(
            Footprint.Placed(layout, index)
          );
          bool stray = !SameCells(CellsAt(layout, game), placedCells);
          if (stray)
            failures.Add(
              $"{variant.Code} ({Path.GetFileName(file)}) is turned {game}deg by its own C# but the "
                + $"drawing places its cells at {drawn}deg"
            );
          if (why.Length == 0)
            continue;
          if (excess > Footprint.Overhang)
            pinned.Add(family);
          if (overhang > excess + Footprint.Overhang)
            failures.Add(
              $"{family} is pinned at {overhang} blocks of overhang ({why}) but {variant.Code} "
                + $"reaches only {excess:0.###}; pin it at what it measures"
            );
        }
      }
    }

    foreach (
      string family in Footprint
        .Pins.Keys.Except(pinned)
        .OrderBy(f => f, StringComparer.Ordinal)
    )
      failures.Add(
        $"{family} is pinned as a footprint defect ({Footprint.Pins[family].Why}) but no longer is one"
      );

    foreach (string family in MustBeChecked.Except(seen))
      failures.Add(
        $"{family} has a shape and a footprint but this fact never reached it"
      );

    string actualDir = Path.Combine(AppContext.BaseDirectory, "actual");
    Directory.CreateDirectory(actualDir);
    File.WriteAllText(
      Path.Combine(actualDir, "megablock-frames.txt"),
      report.ToString()
    );

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }

  // The footprint cells `layout` reserves once turned by `angle`.
  private static IReadOnlyList<Offset> CellsAt(Layout layout, int angle) =>
    Footprint.Cells(angle == 0 ? layout : layout.Rotated(angle));

  private static bool SameCells(
    IReadOnlyList<Offset> a,
    IReadOnlyList<Offset> b
  ) => a.ToHashSet().SetEquals(b);

  // The rotation a horizontal side variant names, the game's own rule
  // (ExpandedLib.Helpers.ExOrientation): north 0, west 90, south 180, east 270, full words and the
  // single-letter orientation codes alike.
  private static int AngleFromSide(string? side) =>
    side switch {
      "east" or "e" => 270,
      "south" or "s" => 180,
      "west" or "w" => 90,
      _ => 0,
    };

  // The angle the game turns the declared footprint by: the side variant's angle plus the
  // structureTurn attribute, as ExpandedLib.Structures.IFillerHost.StructureAngle reads them. The
  // flywheel overrides it in C#: its footprint is authored along `ns` and turned a quarter onto `we`.
  private static int StructureAngle(Variant variant) {
    string? side =
      variant.States.GetValueOrDefault("side")
      ?? variant.States.GetValueOrDefault("orientation");
    return Mod360(
      (string?)variant.Raw["class"] switch {
        "iiex.BlockFlywheel" or "iiex.BlockFlywheelLarge" => side == "we"
          ? 90
          : 0,
        _ => AngleFromSide(side)
          + ((int?)variant.Raw["attributes"]?["structureTurn"] ?? 0),
      }
    );
  }

  private static int Mod360(int angle) => ((angle % 360) + 360) % 360;

  // The block code without its facing segment - one family's four facings share it. An unoriented
  // code keeps all of itself.
  private static string Family(string code) {
    int dash = code.LastIndexOf('-');
    return dash < 0 ? code : code[..dash];
  }

  // Every blocktype file under `root` that reserves filler cells around its own body, structure
  // table or not - Footprint.Cells reads the fillers of both.
  private static IEnumerable<string> Megablocks(string root) {
    foreach (
      string file in Directory
        .EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
        .Where(f => f.Split(Path.DirectorySeparatorChar).Contains("blocktypes"))
        .OrderBy(f => f, StringComparer.Ordinal)
    ) {
      Layout layout;
      try {
        layout = Layout.Load(file);
      } catch (Exception) {
        continue; // not a footprint (LayoutError) or not a blocktype file at all
      }
      if (layout.Fillers.Count > 0)
        yield return file;
    }
  }
}
