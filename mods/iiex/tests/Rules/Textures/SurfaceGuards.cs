using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The surfaces iiex draws are files under <c>assets/iiex/surfaces</c>: every file a block names loads
/// against that block's names and shape, every file is named, and no blocktype declares a surface.</summary>
public class SurfaceGuards {
  // Attributes that would declare a surface in code. Vanilla molds carry their own, which the tap reads.
  private static readonly string[] Declarations =
  [
    "fillQuadsByLevel",
    "fillStart",
    "fillHeight",
    "moldFillQuadsByLevel",
    "moldFillStart",
    "moldFillHeight",
  ];

  private static string Asset(params string[] parts) =>
    Path.Combine([RepoPaths.Root, "mods", "iiex", "assets", "iiex", .. parts]);

  private static IEnumerable<(ExBlockDef Def, JObject Json)> Blocks() =>
    BlockLawGuards
      .Defs.Value.OfType<ExBlockDef>()
      .Select(def => (def, def.ToJson()));

  // The uses of every block whose class reads surface files, one for each shape its variants name.
  private static List<(string Block, SurfaceUse Use)> Uses() {
    var sources = typeof(IronIndustryExpandedModSystem)
      .Assembly.GetTypes()
      .Where(t =>
        !t.IsAbstract
        && typeof(Block).IsAssignableFrom(t)
        && typeof(ISurfaceSource).IsAssignableFrom(t)
      )
      .ToDictionary(t => $"iiex.{t.Name}");
    var uses = new List<(string, SurfaceUse)>();
    var seen = new HashSet<Type>();
    foreach ((ExBlockDef def, JObject json) in Blocks()) {
      if (!sources.TryGetValue((string?)json["class"] ?? "", out Type? type))
        continue;
      seen.Add(type);
      IEnumerable<JToken> shapes = json["shapebytype"] is JObject rows
        ? rows.Properties().Select(p => p.Value)
        : [json["shape"]!];
      foreach (JToken shape in shapes) {
        var block = (Block)Activator.CreateInstance(type)!;
        block.Attributes = new JsonObject(json["attributes"]!.DeepClone());
        block.Shape = new CompositeShape {
          Base = new AssetLocation((string)shape["base"]!),
        };
        uses.AddRange(
          ((ISurfaceSource)block)
            .SurfaceUses()
            .Select(use => (json["code"]!.ToString(), use))
        );
      }
    }
    Assert.Equal(
      sources.Values.Select(t => t.Name).Order(),
      seen.Select(t => t.Name).Order()
    );
    return uses;
  }

  private static SurfaceContext Drawn(SurfaceUse use) {
    Shape shape = JObject
      .Parse(
        File.ReadAllText(
          Asset(
            use.Shape.Clone()
              .WithPathPrefixOnce("shapes/")
              .WithPathAppendixOnce(".json")
              .Path
          )
        )
      )
      .ToObject<Shape>()!;
    return use.Context with { Elements = SurfaceContext.ElementsOf(shape) };
  }

  private static string FileOf(SurfaceUse use) =>
    (use.File ?? SurfaceLoader.Locate(use.Shape)).Path["surfaces/".Length..];

  /// <summary>Why the text <paramref name="read"/> answers does not load as the surface file of
  /// <paramref name="use"/> against the use's shape, or why it or the shape cannot be read, prefixed with
  /// <paramref name="block"/>; null when it loads.</summary>
  public static string? LoadFault(
    string block,
    SurfaceUse use,
    Func<string> read
  ) {
    try {
      SurfaceLoader.Load(read(), FileOf(use), Drawn(use));
      return null;
    } catch (Exception e) when (e is SurfaceException or FileNotFoundException) {
      return $"{block}: {e.Message}";
    }
  }

  /// <summary>The entries of <paramref name="files"/> that <paramref name="read"/> lacks.</summary>
  public static List<string> Unread(
    IEnumerable<string> files,
    IReadOnlySet<string> read
  ) => files.Where(f => !read.Contains(f)).ToList();

  /// <summary>Every quoted literal of the <paramref name="sources"/> that names one of the
  /// <paramref name="covered"/> element paths, as <c>file: literal</c>.</summary>
  public static List<string> ElementLiterals(
    IEnumerable<(string File, string Text)> sources,
    IReadOnlyCollection<string> covered
  ) {
    var literal = new Regex("\"[^\"\n]*\"");
    return sources
      .SelectMany(source =>
        literal
          .Matches(source.Text)
          .Where(m => covered.Any(path => Names(m.Value, path)))
          .Select(m => $"{source.File}: {m.Value}")
      )
      .ToList();
  }

  /// <summary>Every surface attribute the <paramref name="blocktypes"/> declare, as <c>code: key</c>.</summary>
  public static List<string> Declared(IEnumerable<JObject> blocktypes) =>
    blocktypes
      .SelectMany(json =>
        Declarations
          .Where(key => json["attributes"]?[key] != null)
          .Select(key => $"{json["code"]}: {key}")
      )
      .Distinct()
      .ToList();

  private static IReadOnlyList<(string Block, SurfaceUse Use)> ReadUses() =>
    Premise.NotEmpty(Uses(), "surface uses");

  // Fails when a surface file and its block disagree (mutant: the "coke" region of shankladle-riveted.json renamed).
  [Fact]
  public void Every_surface_a_block_reads_loads_against_its_shape() =>
    Assert.Empty(
      ReadUses()
        .Select(u =>
          LoadFault(
            u.Block,
            u.Use,
            () => File.ReadAllText(Asset("surfaces", FileOf(u.Use)))
          )
        )
        .OfType<string>()
        .Distinct()
    );

  // Fails when LoadFault passes the riveted ladle's surface with its "coke" region renamed, or faults the file as
  // shipped.
  [Fact]
  [PlantedDefect(typeof(SurfaceGuards), nameof(LoadFault))]
  public void A_surface_missing_a_region_its_block_reads_is_named() {
    (string block, SurfaceUse use) = ReadUses()
      .First(u => FileOf(u.Use).EndsWith("shankladle-riveted.json"));
    string json = File.ReadAllText(Asset("surfaces", FileOf(use)));
    string renamed = json.Replace("\"coke\"", "\"char\"");

    Assert.NotEqual(json, renamed);
    Assert.Null(LoadFault(block, use, () => json));
    Assert.StartsWith($"{block}: ", LoadFault(block, use, () => renamed));
  }

  // Fails when a file under surfaces/ is read by no block (mutant: a copy of straight.json beside it).
  [Fact]
  public void Every_surface_file_is_read() =>
    Assert.Empty(
      Unread(
        Premise
          .NotEmpty(
            Directory.EnumerateFiles(
              Asset("surfaces"),
              "*.json",
              SearchOption.AllDirectories
            ),
            "surface files"
          )
          .Select(f =>
            Path.GetRelativePath(Asset("surfaces"), f).Replace('\\', '/')
          ),
        ReadUses().Select(u => FileOf(u.Use)).ToHashSet()
      )
    );

  // Fails when Unread passes a file no block reads, or names one that is read.
  [Fact]
  [PlantedDefect(typeof(SurfaceGuards), nameof(Unread))]
  public void A_surface_file_no_block_reads_is_named() =>
    Assert.Equal(
      ["straight-copy.json"],
      Unread(
        ["straight.json", "straight-copy.json"],
        new HashSet<string> { "straight.json" }
      )
    );

  // Whether a quoted string literal names the element path, whole or with its number built by interpolation.
  private static bool Names(string literal, string path) {
    string stem = path.TrimEnd("0123456789".ToCharArray());
    return stem.Contains('/')
      ? literal.Contains(stem)
      : literal == $"\"{path}\"" || literal.StartsWith($"\"{stem}{{");
  }

  // Fails when a source string names an element a surface file covers (mutant: ShankLadleSurface.CoverElements
  // returns the literal path of the coke cover).
  [Fact]
  public void No_source_names_an_element_of_a_surface() {
    var covered = Premise.NotEmpty(
      ReadUses()
        .Select(u => FileOf(u.Use))
        .Distinct()
        .SelectMany(file =>
          SurfaceLoader
            .Load(File.ReadAllText(Asset("surfaces", file)), file)
            .Regions.SelectMany(r => r.Elements.Concat(r.Fill?.Steps ?? []))
        )
        .Select(path => path.Replace("/*", ""))
        .Distinct(),
      "surface elements"
    );
    Assert.Empty(
      ElementLiterals(
        Premise
          .NotEmpty(
            Directory.EnumerateFiles(
              Path.Combine(RepoPaths.Root, "mods", "iiex", "src"),
              "*.cs",
              SearchOption.AllDirectories
            ),
            "iiex sources"
          )
          .Select(f => (Path.GetFileName(f), File.ReadAllText(f))),
        covered
      )
    );
  }

  // Fails when ElementLiterals passes a whole, nested or interpolated name of a covered element, or names a
  // literal that only shares its first letters.
  [Fact]
  [PlantedDefect(typeof(SurfaceGuards), nameof(ElementLiterals))]
  public void A_literal_naming_a_covered_element_is_named() =>
    Assert.Equal(
      ["A.cs: \"Fill1\"", "A.cs: \"Fill{n}\"", "A.cs: \"Body/Cover/*\""],
      ElementLiterals(
        [("A.cs", "x(\"Fill1\", $\"Fill{n}\", \"Filler\", \"Body/Cover/*\");")],
        ["Fill1", "Body/Cover"]
      )
    );

  // Fails when a blocktype carries a surface (mutant: BlockMoltenCanal's def takes .Attribute("fillStart", 14)).
  [Fact]
  public void No_blocktype_declares_a_surface() =>
    Assert.Empty(
      Declared(
        Premise.NotEmpty(Blocks(), "block definitions").Select(b => b.Json)
      )
    );

  // Fails when Declared passes a surface attribute, or names another attribute.
  [Fact]
  [PlantedDefect(typeof(SurfaceGuards), nameof(Declared))]
  public void A_blocktype_with_a_surface_attribute_is_named() =>
    Assert.Equal(
      ["canal: fillStart"],
      Declared([
        JObject.Parse(
          """{"code":"canal","attributes":{"fillStart":14,"capacity":1}}"""
        ),
      ])
    );
}
