using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>Covers <c>item --views-dump</c>: the transforms an item takes from a dump, where each
/// drawn view came from, and the warning for a default view of an item exlib would change.</summary>
[Collection(ConsoleCapture.Name)]
public class ItemViewsDumpFlagTests {
  private static string DemoRoot => FixturePath.Of("schematic");

  private static string Fixture =>
    FixturePath.Of("item-views/demo-gearpinion.views.json");

  private const string ExlibModinfo =
    "{ \"modid\": \"viewsmod\", \"dependencies\": { \"exlib\": \"*\" } }";

  private const string PlainModinfo =
    "{ \"modid\": \"viewsmod\", \"dependencies\": { \"game\": \"*\" } }";

  private const string AuthoredTp =
    ", \"tpHandTransform\": { \"translation\": { \"x\": 0, \"y\": -1, \"z\": -2 }, "
    + "\"rotation\": { \"x\": 10, \"y\": 20, \"z\": 30 }, "
    + "\"origin\": { \"x\": 0.5, \"y\": 0.5, \"z\": 0.5 }, \"scale\": 0.5 }";

  private static string Scratch(string name) {
    string dir = Path.Combine(
      AppContext.BaseDirectory,
      "actual",
      "item-views-flag",
      name
    );
    if (Directory.Exists(dir))
      Directory.Delete(dir, true);
    Directory.CreateDirectory(dir);
    return dir;
  }

  // An itemtype of the demo gearpinion's shape in domain `domain` under a mod folder holding
  // `modinfo` (none when null); returns the itemtype's path and the code it expands to.
  private static (string File, string Code) Item(
    string dir,
    string domain,
    string? modinfo,
    string extra = "",
    string modinfoFolder = "",
    string assets = "assets"
  ) {
    string mod = Path.Combine(dir, "mod");
    string file = Path.Combine(mod, assets, domain, "itemtypes", "pinion.json");
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    if (modinfo != null) {
      Directory.CreateDirectory(Path.Combine(mod, modinfoFolder));
      File.WriteAllText(
        Path.Combine(mod, modinfoFolder, "modinfo.json"),
        modinfo
      );
    }
    File.WriteAllText(
      file,
      "{ \"code\": \"pinion\", \"shape\": { \"base\": \"demo:item/gearpinion\" }, "
        + "\"textures\": { \"cast-iron1\": { \"base\": \"demo:block/wall\" } }"
        + extra
        + " }"
    );
    return (file, $"{domain}:pinion");
  }

  // A dump folder holding the fixture's dump listing `code` with a tp translated by x = 4.
  private static string DumpFolder(string dir, string code) {
    string folder = Path.Combine(dir, "dumps");
    Directory.CreateDirectory(folder);
    JObject dump = JObject.Parse(File.ReadAllText(Fixture));
    dump["codes"] = new JArray(code);
    dump["tp"]!["translation"]!["x"] = 4;
    File.WriteAllText(
      Path.Combine(folder, "views.views.json"),
      dump.ToString()
    );
    return folder;
  }

  private static (JObject Manifest, string Stderr) Run(
    string file,
    string outDir,
    string? dumps,
    string views = "tp"
  ) {
    string game = FixturePath.ClientGame("assets/survival/shapes")!;
    string[] args =
    [
      file,
      "--out",
      outDir,
      "--views",
      views,
      "--roots",
      DemoRoot,
      "--game",
      game,
      .. dumps == null ? [] : new[] { $"--views-dump={dumps}" },
    ];
    var stderr = new StringWriter();
    TextWriter savedErr = Console.Error;
    TextWriter savedOut = Console.Out;
    Console.SetError(stderr);
    Console.SetOut(new StringWriter());
    try {
      Assert.Equal(0, Program.RunItem(args));
    } finally {
      Console.SetError(savedErr);
      Console.SetOut(savedOut);
    }
    return (
      JObject.Parse(File.ReadAllText(Path.Combine(outDir, "pinion.json"))),
      stderr.ToString()
    );
  }

  private static void RequireGame() =>
    Skip.If(
      FixturePath.ClientGame("assets/survival/shapes") is null
        && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == null,
      "a client install is absent"
    );

  private static bool Warned(JObject manifest, string stderr, string view) {
    string text = $"the {view} view is vanilla's default";
    bool inManifest = manifest["warnings"]!.Any(w =>
      ((string)w!).Contains(text)
    );
    Assert.Equal(inManifest, stderr.Contains(text));
    return inManifest;
  }

  private static bool TpWarned(JObject manifest, string stderr) =>
    Warned(manifest, stderr, "tp");

  private static string TpEntry(
    string translation = "-1.5",
    string rotation = "-62",
    string origin = "0.5",
    string scale = "0.33"
  ) =>
    ", \"tpHandTransform\": { \"translation\": { \"x\": "
    + translation
    + ", \"y\": -1.6, \"z\": -1.4 }, \"rotation\": { \"x\": 0, \"y\": "
    + rotation
    + ", \"z\": 18 }, \"origin\": { \"x\": 0.5, \"y\": 0.5, \"z\": "
    + origin
    + " }, \"scaleXyz\": { \"x\": "
    + scale
    + ", \"y\": 0.33, \"z\": 0.33 } }";

  private static string Attributes(string itemViews) =>
    ", \"attributes\": { \"itemViews\": " + itemViews + " }";

  // Fails under: the dump ignored (tp stays "default", the picture equals the run without it).
  [SkippableFact]
  public void A_dump_gives_the_tp_an_itemtype_leaves_at_the_default() {
    RequireGame();
    string dir = Scratch("dump-tp");
    (string file, string code) = Item(dir, "viewsmod", ExlibModinfo);
    string dumps = DumpFolder(dir, code);

    (JObject without, _) = Run(file, Path.Combine(dir, "without"), null);
    (JObject with, string stderr) = Run(file, Path.Combine(dir, "with"), dumps);

    Assert.Equal("default", (string?)without["transforms"]!["tp"]);
    Assert.Equal("dump", (string?)with["transforms"]!["tp"]);
    Assert.False(TpWarned(with, stderr));
    using SKBitmap a = SKBitmap.Decode(
      Path.Combine(dir, "without", "pinion-tp.png")
    );
    using SKBitmap b = SKBitmap.Decode(
      Path.Combine(dir, "with", "pinion-tp.png")
    );
    Assert.True(
      a.Width != b.Width
        || a.Height != b.Height
        || PixelCompare.Differing(a, b) > 0,
      "the tp picture is the one drawn without the dump"
    );
  }

  // Fails under: the dump applied over an authored transform (source becomes "dump").
  [SkippableFact]
  public void An_authored_tp_is_kept_over_a_dump() {
    RequireGame();
    string dir = Scratch("authored-tp");
    (string file, string code) = Item(
      dir,
      "viewsmod",
      ExlibModinfo,
      AuthoredTp
    );
    string dumps = DumpFolder(dir, code);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      dumps
    );

    Assert.Equal("itemtype", (string?)manifest["transforms"]!["tp"]);
    Assert.False(TpWarned(manifest, stderr));
  }

  // Fails under: the warning dropped when no dump supplies the view.
  [SkippableFact]
  public void An_exlib_mod_item_with_no_dump_warns_for_its_default_tp() {
    RequireGame();
    string dir = Scratch("warn");
    (string file, _) = Item(dir, "viewsmod", ExlibModinfo);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.Equal("default", (string?)manifest["transforms"]!["tp"]);
    Assert.True(TpWarned(manifest, stderr));
    Assert.Contains("--views-dump", stderr);
    Assert.Contains("exmod item-views", stderr);
  }

  // Fails under: the gui view left out of the sources and the warnings.
  [SkippableFact]
  public void Each_default_view_warns_once() {
    RequireGame();
    string dir = Scratch("warn-each");
    (string file, _) = Item(dir, "viewsmod", ExlibModinfo);

    (JObject manifest, _) = Run(file, Path.Combine(dir, "out"), null, "gui,tp");

    Assert.Equal(
      2,
      manifest["warnings"]!.Count(w =>
        ((string)w!).Contains("vanilla's default")
      )
    );
    Assert.Equal("default", (string?)manifest["transforms"]!["gui"]);
  }

  // Fails under: the game-domain guard removed from ExlibWouldTouch.
  [SkippableFact]
  public void A_game_domain_item_gets_no_warning() {
    RequireGame();
    string dir = Scratch("game");
    (string file, _) = Item(dir, "game", ExlibModinfo);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.Equal("default", (string?)manifest["transforms"]!["tp"]);
    Assert.False(TpWarned(manifest, stderr));
  }

  // Fails under: the exlib dependency test removed from ExlibWouldTouch (a modinfo of any
  // dependencies counting as touched).
  [SkippableFact]
  public void An_item_of_a_mod_without_exlib_gets_no_warning() {
    RequireGame();
    string dir = Scratch("no-exlib");
    (string file, _) = Item(dir, "viewsmod", PlainModinfo);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.False(TpWarned(manifest, stderr));
  }

  // Fails under: an itemtype with no modinfo.json above it treated as not touched.
  [SkippableFact]
  public void A_scratch_itemtype_with_no_modinfo_warns() {
    RequireGame();
    string dir = Scratch("scratch");
    (string file, _) = Item(dir, "viewsmod", null);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.True(TpWarned(manifest, stderr));
  }

  // Fails under: the warning raised before the dump is consulted (a covered view warning).
  [SkippableFact]
  public void A_view_the_dump_covers_gets_no_warning() {
    RequireGame();
    string dir = Scratch("covered");
    (string file, string code) = Item(dir, "viewsmod", ExlibModinfo);
    string dumps = DumpFolder(dir, code);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      dumps
    );

    Assert.False(TpWarned(manifest, stderr));
    Assert.Empty(
      manifest["warnings"]!.Where(w => ((string)w!).Contains("default"))
    );
  }

  [Fact]
  public void A_dump_folder_that_does_not_exist_is_refused() {
    Assert.Throws<DirectoryNotFoundException>(() =>
      ViewsDumpIndex.Load(
        Path.Combine(AppContext.BaseDirectory, "no-such-dumps")
      )
    );
  }

  // Fails under: a dump of another format indexed (its codes then answer Find).
  [Fact]
  public void A_dump_of_another_format_is_skipped() {
    string dir = Scratch("format");
    string folder = DumpFolder(dir, "viewsmod:pinion");
    string path = Path.Combine(folder, "views.views.json");
    File.WriteAllText(
      path,
      File.ReadAllText(path)
        .Replace("item-views/1", "item-views/2", StringComparison.Ordinal)
    );

    Assert.Null(ViewsDumpIndex.Load(folder).Find("viewsmod:pinion"));
  }

  // Fails under: the modinfo.json of the mod's src/ folder not read (the item then counts as
  // touched).
  [SkippableFact]
  public void A_modinfo_in_src_without_exlib_gets_no_warning() {
    RequireGame();
    string dir = Scratch("src-modinfo");
    (string file, _) = Item(
      dir,
      "viewsmod",
      PlainModinfo,
      modinfoFolder: "src"
    );

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.False(TpWarned(manifest, stderr));
  }

  // Fails under: the dependencies key read case-sensitively.
  [SkippableFact]
  public void A_capitalised_dependencies_key_listing_exlib_warns() {
    RequireGame();
    string dir = Scratch("ci-dependencies");
    (string file, _) = Item(
      dir,
      "viewsmod",
      ExlibModinfo.Replace("dependencies", "Dependencies")
    );

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.True(TpWarned(manifest, stderr));
  }

  // Fails under: the fp view left out of the sources and the warnings.
  [SkippableFact]
  public void The_fp_view_reports_the_tp_source_and_warns() {
    RequireGame();
    string dir = Scratch("fp");
    (string file, _) = Item(dir, "viewsmod", ExlibModinfo);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null,
      "fp"
    );

    Assert.Equal("default", (string?)manifest["transforms"]!["fp"]);
    Assert.True(Warned(manifest, stderr, "fp"));
  }

  // Fails under: the opt-out test removed from ExlibWouldTouch.
  [SkippableFact]
  public void An_item_opting_out_of_exlib_views_gets_no_warning() {
    RequireGame();
    string dir = Scratch("opted-out");
    (string file, _) = Item(
      dir,
      "viewsmod",
      ExlibModinfo,
      Attributes("{ \"Kind\": \"none\" }")
    );

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.False(TpWarned(manifest, stderr));
  }

  // Fails under: the dump not laid over an authored tp for a hidden hold.
  [SkippableFact]
  public void A_hidden_hold_takes_its_tp_from_the_dump_over_an_authored_one() {
    RequireGame();
    string dir = Scratch("hidden-dump");
    (string file, string code) = Item(
      dir,
      "viewsmod",
      ExlibModinfo,
      AuthoredTp + Attributes("{ \"held\": \"hidden\" }")
    );
    string dumps = DumpFolder(dir, code);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      dumps
    );

    Assert.Equal("dump", (string?)manifest["transforms"]!["tp"]);
    Assert.False(TpWarned(manifest, stderr));
  }

  // Fails under: the authored tp of a hidden hold with no dump left unwarned.
  [SkippableFact]
  public void A_hidden_hold_with_an_authored_tp_and_no_dump_warns() {
    RequireGame();
    string dir = Scratch("hidden-nodump");
    (string file, _) = Item(
      dir,
      "viewsmod",
      ExlibModinfo,
      AuthoredTp + Attributes("{ \"held\": \"hidden\" }")
    );

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.Equal("itemtype", (string?)manifest["transforms"]!["tp"]);
    Assert.True(TpWarned(manifest, stderr));
  }

  // Fails under: the path left off the message of a dump that does not parse.
  [Fact]
  public void A_dump_missing_a_key_is_refused_naming_its_file() {
    string dir = Scratch("truncated");
    string folder = DumpFolder(dir, "viewsmod:pinion");
    string path = Path.Combine(folder, "views.views.json");
    JObject dump = JObject.Parse(File.ReadAllText(path));
    dump.Remove("tp");
    File.WriteAllText(path, dump.ToString());

    InvalidDataException e = Assert.Throws<InvalidDataException>(() =>
      ViewsDumpIndex.Load(folder)
    );

    Assert.StartsWith(path + ": ", e.Message);
  }

  // Fails under: the comparison dropping the named component of Near (the authored transform
  // then reads as the default).
  [SkippableTheory]
  [InlineData("translation")]
  [InlineData("rotation")]
  [InlineData("origin")]
  [InlineData("scale")]
  public void A_tp_differing_from_the_default_in_one_component_is_the_itemtypes(
    string component
  ) {
    RequireGame();
    string dir = Scratch("near-" + component);
    string entry = component switch {
      "translation" => TpEntry(translation: "-1.4"),
      "rotation" => TpEntry(rotation: "-61"),
      "origin" => TpEntry(origin: "0.6"),
      _ => TpEntry(scale: "0.34"),
    };
    (string file, string code) = Item(dir, "viewsmod", ExlibModinfo, entry);
    string dumps = DumpFolder(dir, code);

    (JObject manifest, _) = Run(file, Path.Combine(dir, "out"), dumps);

    Assert.Equal("itemtype", (string?)manifest["transforms"]!["tp"]);
  }

  // Fails under: the tolerance of Near tightened below 5e-5.
  [SkippableFact]
  public void A_tp_within_the_tolerance_of_the_default_is_the_default() {
    RequireGame();
    string dir = Scratch("near-tolerance");
    (string file, _) = Item(
      dir,
      "viewsmod",
      ExlibModinfo,
      TpEntry(translation: "-1.50005")
    );

    (JObject manifest, _) = Run(file, Path.Combine(dir, "out"), null);

    Assert.Equal("default", (string?)manifest["transforms"]!["tp"]);
  }

  // Fails under: the gui or the ground dump transform not passed to its view (the source stays
  // "default").
  [SkippableFact]
  public void A_dump_gives_the_gui_and_ground_an_itemtype_leaves_at_the_default() {
    RequireGame();
    string dir = Scratch("dump-gui-ground");
    (string file, string code) = Item(dir, "viewsmod", ExlibModinfo);
    string dumps = DumpFolder(dir, code);

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      dumps,
      "gui,ground"
    );

    Assert.Equal("dump", (string?)manifest["transforms"]!["gui"]);
    Assert.Equal("dump", (string?)manifest["transforms"]!["ground"]);
    Assert.False(Warned(manifest, stderr, "gui"));
    Assert.False(Warned(manifest, stderr, "ground"));
  }

  // Fails under: an itemtype with no assets/ folder above it treated as not touched.
  [SkippableFact]
  public void An_itemtype_with_no_assets_folder_above_it_warns() {
    RequireGame();
    string dir = Scratch("no-assets");
    (string file, _) = Item(dir, "viewsmod", null, assets: "");

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.True(TpWarned(manifest, stderr));
  }

  // Fails under: a modinfo.json that does not parse counted as touched.
  [SkippableFact]
  public void A_modinfo_that_does_not_parse_gets_no_warning() {
    RequireGame();
    string dir = Scratch("broken-modinfo");
    (string file, _) = Item(dir, "viewsmod", "{ \"modid\": ");

    (JObject manifest, string stderr) = Run(
      file,
      Path.Combine(dir, "out"),
      null
    );

    Assert.False(TpWarned(manifest, stderr));
  }

  // Fails under: a later dump replacing an earlier one's code in the index.
  [Fact]
  public void A_code_listed_by_two_dumps_is_found_in_the_first_by_name() {
    string dir = Scratch("two-dumps");
    string folder = DumpFolder(dir, "viewsmod:pinion");
    string first = Path.Combine(folder, "views.views.json");
    JObject later = JObject.Parse(File.ReadAllText(first));
    later["tp"]!["translation"]!["x"] = 7;
    File.WriteAllText(
      Path.Combine(folder, "zlater.views.json"),
      later.ToString()
    );

    ViewsFile? found = ViewsDumpIndex.Load(folder).Find("viewsmod:pinion");

    Assert.Equal(4, found!.Tp.Translation.X);
  }
}
