using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>Covers the <c>block</c> command's files and manifest on the demo fixtures, and the
/// parked-part rule over the mods' blocks.</summary>
public class BlockViewsTests {
  private static string DemoRoot => FixturePath.Of("schematic");

  private static string Blocktype(string name) =>
    FixturePath.Of($"schematic/mods/demo/assets/demo/blocktypes/{name}.json");

  // A fresh directory per fact, beside the test binary.
  private static string OutDir(string name) {
    string dir = Path.Combine(
      AppContext.BaseDirectory,
      "actual",
      "block",
      name
    );
    if (Directory.Exists(dir))
      Directory.Delete(dir, true);
    return dir;
  }

  private static Variant Drawn(
    BlockIndex index,
    string file,
    string? wanted = null
  ) {
    var variants = index.VariantsOf(file);
    return wanted == null
      ? BlockIndex.Facing(variants, Presentation.Facing) ?? variants[0]
      : variants.Single(v => v.Code == wanted);
  }

  [Theory]
  [InlineData(false, 255)]
  [InlineData(true, 0)]
  public void The_ground_of_a_picture_is_transparent_only_when_asked(
    bool transparent,
    int cornerAlpha
  ) {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("mega");
    string outDir = OutDir($"ground-{transparent}");
    BlockViews.Write(
      file,
      Drawn(index, file),
      index,
      outDir,
      ["iso"],
      ppu: 4,
      transparent: transparent
    );

    using SKBitmap png = SKBitmap.Decode(Path.Combine(outDir, "mega-iso.png"));
    Assert.Equal(cornerAlpha, png.GetPixel(0, 0).Alpha);
    Assert.Contains(
      Enumerable.Range(0, png.Width * png.Height),
      i => png.GetPixel(i % png.Width, i / png.Width).Alpha == 255
    );
  }

  [Fact]
  public void A_megablock_gets_a_picture_per_view_and_its_footprint_plan() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("mega");
    string outDir = OutDir("mega");
    JObject manifest = BlockViews.Write(
      file,
      Drawn(index, file),
      index,
      outDir,
      ppu: 4
    );

    Assert.Equal("demo:mega-north", (string)manifest["variant"]!);
    Assert.Equal(
      [
        .. BlockViews.DefaultViews.Select(v => $"mega-{v}.png"),
        "mega-footprint.svg",
      ],
      manifest["files"]!.Select(f => Path.GetFileName((string)f!))
    );
    foreach (JToken written in (JArray)manifest["files"]!)
      Assert.True(File.Exists((string)written!), (string)written!);
    Assert.True(
      File.Exists(Path.Combine(outDir, "mega.json")),
      "the manifest is written beside the pictures"
    );
    Assert.Empty((JArray)manifest["missingTextures"]!);
    Assert.Empty((JArray)manifest["warnings"]!);

    // The plan carries the principal's own cell and the one it reserves, the principal marked,
    // in the frame the pictures are drawn in: the body reaches north, so the filler is drawn above.
    string svg = File.ReadAllText(Path.Combine(outDir, "mega-footprint.svg"));
    Assert.Equal(2, svg.Split("<rect").Length - 1);
    Assert.Contains("class=\"cell anchor\" x=\"0\" y=\"32\"", svg);
    Assert.Contains("class=\"cell\" x=\"0\" y=\"0\"", svg);
  }

  [Fact]
  public void A_named_variant_is_drawn_with_its_own_turn() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("mega");
    JObject manifest = BlockViews.Write(
      file,
      Drawn(index, file, "demo:mega-east"),
      index,
      OutDir("mega-east"),
      views: ["iso"],
      ppu: 4
    );
    Assert.Equal("demo:mega-east", (string)manifest["variant"]!);
    Assert.Equal(
      ["mega-iso.png", "mega-footprint.svg"],
      manifest["files"]!.Select(f => Path.GetFileName((string)f!))
    );

    (JObject raw, _) = BlockViews.Compose(index.Resolve("demo:mega-east")!);
    Assert.Equal(270.0, (double)raw["elements"]![0]!["rotationY"]!);
  }

  [Fact]
  public void A_block_with_no_footprint_gets_pictures_alone() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("wall");
    JObject manifest = BlockViews.Write(
      file,
      Drawn(index, file),
      index,
      OutDir("wall"),
      views: ["iso"],
      ppu: 4
    );
    Assert.Equal(
      ["wall-iso.png"],
      manifest["files"]!.Select(f => Path.GetFileName((string)f!))
    );
  }

  [Fact]
  public void A_texture_that_resolves_to_nothing_is_named_apart_from_a_face_assigned_none() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("rusty");
    JObject manifest = BlockViews.Write(
      file,
      Drawn(index, file),
      index,
      OutDir("rusty"),
      views: ["iso"],
      ppu: 4
    );
    // The shape names `rust` a file that is not there and leaves its underside's own key
    // unassigned: one is a broken value, the other a face the block paints with nothing.
    Assert.Equal(
      ["demo:rusty: texture rust (demo:block/nonexistent) not found"],
      manifest["missingTextures"]!.Select(t => (string)t!)
    );
    Assert.Equal(
      ["demo:rusty: face texture underside is assigned nothing"],
      manifest["unpaintedFaces"]!.Select(t => (string)t!)
    );
  }

  [Fact]
  public void An_animated_part_parked_outside_the_block_is_not_drawn() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("tooled");
    string clippedDir = OutDir("tooled");
    JObject clipped = BlockViews.Write(
      file,
      Drawn(index, file),
      index,
      clippedDir,
      views: ["iso"],
      ppu: 4
    );
    Assert.True((bool)clipped["clipped"]!);
    Assert.Equal(["rabble"], clipped["hidden"]!.Select(h => (string)h!));

    string fullDir = OutDir("tooled-full");
    JObject whole = BlockViews.Write(
      file,
      Drawn(index, file),
      index,
      fullDir,
      views: ["iso"],
      ppu: 4,
      full: true
    );
    Assert.False((bool)whole["clipped"]!);
    Assert.Empty((JArray)whole["hidden"]!);

    // The parked bar stands two cells above the block, so keeping it makes a taller picture.
    using SKBitmap block = SKBitmap.Decode(
      Path.Combine(clippedDir, "tooled-iso.png")
    );
    using SKBitmap all = SKBitmap.Decode(
      Path.Combine(fullDir, "tooled-iso.png")
    );
    Assert.True(
      all.Height > block.Height,
      "the parked part is drawn either way"
    );
  }

  [Fact]
  public void Selective_narrows_the_drawn_elements_with_no_selectiveElements_of_its_own() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("tooled");
    BlockViews.Drawing drawn = BlockViews.Draw(
      file,
      Drawn(index, file),
      index,
      selective: ["body"]
    );
    Assert.Equal(["body"], drawn.Shape.Leaves().Select(el => el.Name));
  }

  [Fact]
  public void Selective_intersects_with_the_shape_entrys_own_selectiveElements() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("selective");
    // The blocktype's own list already drops the rabble, keeping body and vice; --selective
    // narrows that to vice alone rather than adding to it.
    BlockViews.Drawing wholeList = BlockViews.Draw(
      file,
      Drawn(index, file),
      index
    );
    Assert.Equal(
      ["body", "vice"],
      wholeList.Shape.Leaves().Select(el => el.Name)
    );

    BlockViews.Drawing narrowed = BlockViews.Draw(
      file,
      Drawn(index, file),
      index,
      selective: ["vice"]
    );
    Assert.Equal(["vice"], narrowed.Shape.Leaves().Select(el => el.Name));
  }

  [Fact]
  public void A_static_part_reaching_past_the_block_is_still_drawn() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("tooled");
    // The vice stands mostly outside the block's own cell, as the rabble does, and no animation
    // moves it: it is where a placed block shows it.
    BlockViews.Drawing drawn = BlockViews.Draw(file, Drawn(index, file), index);
    Assert.Equal(["rabble"], drawn.Hidden);
    Assert.Contains("vice", drawn.Shape.Leaves().Select(el => el.Name));
  }

  // The blocktype trees of the mods. Every megablock and structure block of the family lives under
  // one of them.
  private static readonly string[] FamilyTrees =
  [
    "mods/iiex/assets/iiex/blocktypes",
  ];

  [Fact]
  public void No_block_of_the_mods_loses_any_art_to_the_parked_part_rule() {
    var cut = new List<string>();
    int checkedCount = 0;
    foreach (string tree in FamilyTrees) {
      string root = FixturePath.Tree(tree);
      BlockIndex index = BlockIndex.Build(BlockIndex.DefaultRoots(root));
      foreach (
        string file in Directory
          .EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
          .Where(f =>
            f.Split(Path.DirectorySeparatorChar).Contains("blocktypes")
          )
          .OrderBy(f => f, StringComparer.Ordinal)
      ) {
        IReadOnlyList<Variant> variants = index.VariantsOf(file);
        Variant? drawn =
          BlockIndex.Facing(variants, Presentation.Facing)
          ?? variants.FirstOrDefault();
        if (drawn == null)
          continue;
        checkedCount++;
        BlockViews.Drawing drawing = BlockViews.Draw(file, drawn, index);
        if (drawing.Hidden.Count > 0)
          cut.Add($"{drawn.Code}: {string.Join(", ", drawing.Hidden)}");
      }
    }
    Assert.True(
      checkedCount >= 140,
      $"only {checkedCount} blocktypes were reached"
    );
    // The puddling door's tools stay out of its picture through its selectiveElements, not this rule.
    Assert.Empty(cut);
  }

  // The mean centre of every drawn element of `shape` whose own name `wanted` accepts.
  private static Vector3 Middle(LoadedShape shape, Func<string, bool> wanted) {
    var mats = Geometry.WorldMatrices(shape);
    List<Vector3> centres =
    [
      .. shape
        .Leaves()
        .Where(el => wanted(el.Name))
        .Select(el =>
        {
          (Vector3 lo, Vector3 hi) = Geometry.Aabb(
            Geometry.Corners(mats[el.Path], (Vector3)el.Size)
          );
          return (lo + hi) / 2;
        }),
    ];
    Assert.NotEmpty(centres);
    return centres.Aggregate(Vector3.Zero, (a, b) => a + b) / centres.Count;
  }

  [Fact]
  public void A_hollow_body_tells_its_two_ends_apart() {
    BlockIndex index = BlockIndex.Build([DemoRoot]);
    string file = Blocktype("hollow");
    string outDir = OutDir("hollow");
    BlockViews.Write(
      file,
      Drawn(index, file),
      index,
      outDir,
      views: ["north", "south"],
      ppu: 4
    );

    // The tube has nothing behind it: a see-through opening shows the paper behind it, as the game does.
    foreach (string view in new[] { "north", "south" }) {
      using SKBitmap image = SKBitmap.Decode(
        Path.Combine(outDir, $"hollow-{view}.png")
      );
      Assert.True(
        EnclosedPaper(image) > 0,
        $"the tube shows no paper in {view}"
      );
    }

    byte[] north = File.ReadAllBytes(Path.Combine(outDir, "hollow-north.png"));
    byte[] south = File.ReadAllBytes(Path.Combine(outDir, "hollow-south.png"));
    Assert.False(
      north.AsSpan().SequenceEqual(south),
      "the tube's two ends are drawn identically"
    );
    using SKBitmap northImage = SKBitmap.Decode(
      Path.Combine(outDir, "hollow-north.png")
    );
    using SKBitmap southImage = SKBitmap.Decode(
      Path.Combine(outDir, "hollow-south.png")
    );
    int differing = 0;
    for (int y = 0; y < northImage.Height; y++)
      for (int x = 0; x < northImage.Width; x++)
        if (northImage.GetPixel(x, y) != southImage.GetPixel(x, y))
          differing++;
    Assert.True(differing > 100, $"the ends differ in only {differing} pixels");
  }

  // Pixels of the render's own paper that the model encloses - paper the canvas edge cannot be
  // reached from across paper and floor grid, the eight ways a background pixel connects. Every one
  // of them is a hole in the model the reader sees the paper through; a single pixel of paper left
  // along a diagonal outline touches the paper outside it and is not one.
  private static int EnclosedPaper(SKBitmap image) {
    bool IsPaper(int x, int y) => image.GetPixel(x, y) == Renderer.Background;
    bool IsBehind(int x, int y) {
      SKColor pixel = image.GetPixel(x, y);
      return pixel == Renderer.Background
        || pixel == Renderer.GridLight
        || pixel == Renderer.GridDark;
    }
    var reached = new bool[image.Height, image.Width];
    var queue = new Queue<(int X, int Y)>();
    void Reach(int x, int y) {
      if (
        x < 0
        || x >= image.Width
        || y < 0
        || y >= image.Height
        || reached[y, x]
        || !IsBehind(x, y)
      )
        return;
      reached[y, x] = true;
      queue.Enqueue((x, y));
    }
    for (int x = 0; x < image.Width; x++) {
      Reach(x, 0);
      Reach(x, image.Height - 1);
    }
    for (int y = 0; y < image.Height; y++) {
      Reach(0, y);
      Reach(image.Width - 1, y);
    }
    while (queue.Count > 0) {
      (int x, int y) = queue.Dequeue();
      for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
          Reach(x + dx, y + dy);
    }
    int enclosed = 0;
    for (int y = 0; y < image.Height; y++)
      for (int x = 0; x < image.Width; x++)
        if (!reached[y, x] && IsPaper(x, y))
          enclosed++;
    return enclosed;
  }
}
