using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// An iiex base or shape texture has no see-through pixel, nor has a lone base of any domain on a loaded iiex
/// block; overlays, cut-outs, glass, water and blocks in a see-through render pass are left out.
/// </summary>
[Collection(HarmonyCollection.Name)]
public class OpaqueBaseTextureGuards {
  private const string Prefix = "iiex:";
  private const int Opaque = 250;

  /// <summary>Whether any pixel of the PNG file has an alpha under <see cref="Opaque"/>.</summary>
  /// <param name="file">An 8-bit, non-interlaced PNG: grey, RGB, grey with alpha or RGBA; the ones iiex ships.</param>
  /// <returns>True when a pixel is see-through; a PNG with no alpha channel and no <c>tRNS</c> chunk reads false.</returns>
  public static bool SeeThrough(string file) {
    byte[] png = File.ReadAllBytes(file);
    int width = 0,
      height = 0,
      type = 0;
    bool trns = false;
    using var idat = new MemoryStream();
    for (int at = 8; at + 8 <= png.Length;) {
      int length =
        (png[at] << 24)
        | (png[at + 1] << 16)
        | (png[at + 2] << 8)
        | png[at + 3];
      string name = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
      int body = at + 8;
      if (name == "IHDR") {
        width =
          (png[body] << 24)
          | (png[body + 1] << 16)
          | (png[body + 2] << 8)
          | png[body + 3];
        height =
          (png[body + 4] << 24)
          | (png[body + 5] << 16)
          | (png[body + 6] << 8)
          | png[body + 7];
        Assert.Equal(8, png[body + 8]);
        type = png[body + 9];
        Assert.Equal(0, png[body + 12]);
      } else if (name == "tRNS")
        trns = true;
      else if (name == "IDAT")
        idat.Write(png, body, length);
      at = body + length + 4;
    }
    Assert.True(type is 0 or 2 or 4 or 6, $"{file}: colour type {type}");
    if (type is 0 or 2)
      return trns;
    if (type == 4 || type == 6) {
      int bpp = type == 4 ? 2 : 4;
      int stride = width * bpp;
      idat.Position = 0;
      using var inflate = new ZLibStream(idat, CompressionMode.Decompress);
      byte[] prior = new byte[stride];
      byte[] row = new byte[stride];
      for (int y = 0; y < height; y++) {
        int filter = inflate.ReadByte();
        inflate.ReadExactly(row, 0, stride);
        for (int i = 0; i < stride; i++) {
          int a = i >= bpp ? row[i - bpp] : 0;
          int b = prior[i];
          int c = i >= bpp ? prior[i - bpp] : 0;
          row[i] = (byte)(
            row[i]
            + filter switch {
              1 => a,
              2 => b,
              3 => (a + b) / 2,
              4 => Paeth(a, b, c),
              _ => 0,
            }
          );
        }
        for (int x = 0; x < width; x++)
          if (row[x * bpp + bpp - 1] < Opaque)
            return true;
        (prior, row) = (row, prior);
      }
    }
    return false;
  }

  private static int Paeth(int a, int b, int c) {
    int p = a + b - c;
    int pa = Math.Abs(p - a),
      pb = Math.Abs(p - b),
      pc = Math.Abs(p - c);
    return pa <= pb && pa <= pc ? a
      : pb <= pc ? b
      : c;
  }

  private static IEnumerable<string> Bases(JToken token) =>
    token switch {
      JObject o when o["base"] is JValue { Value: string b } => [b],
      JContainer c => c.Children().SelectMany(Bases),
      _ => [],
    };

  private static string Asset(string location) =>
    Path.Combine(
      RepoPaths.Assets("iiex"),
      "textures",
      location[Prefix.Length..] + ".png"
    );

  // Fails when an item or block draws a transparent iiex texture as its base (mutant: slag brick item put back on
  // iiex:block/slag/slagbrick).
  [Fact]
  public void No_def_draws_a_see_through_texture_as_its_base() {
    var defs = DefinitionGoldens
      .Collect("iiex", typeof(IiexConfig).Assembly)
      .Where(d => d is ExItemDef or ExBlockDef)
      .ToList();
    Premise.NotEmpty(defs, "item and block defs");

    var offenders = defs.SelectMany(d =>
        Bases(d.ToJson()["textures"] ?? new JObject())
          .Concat(Bases(d.ToJson()["texturesByType"] ?? new JObject()))
          .Where(b =>
            b.StartsWith(Prefix)
            && File.Exists(Asset(b))
            && SeeThrough(Asset(b))
          )
          .Select(b => $"{d.Location}: {b}")
      )
      .Distinct()
      .Order()
      .ToList();

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  // Fails when the reader calls a PNG with alpha opaque (mutant: the alpha test dropped).
  [Fact]
  [PlantedDefect(typeof(OpaqueBaseTextureGuards), nameof(SeeThrough))]
  public void The_reader_finds_the_see_through_pixels_of_a_transparent_png() {
    string textures = Path.Combine(RepoPaths.Assets("iiex"), "textures");

    Assert.True(
      SeeThrough(Path.Combine(textures, "block", "furnace", "n.png"))
    );
    Assert.False(
      SeeThrough(Path.Combine(textures, "block", "slag", "slag.png"))
    );
  }

  private static readonly EnumChunkRenderPass[] ClearPasses =
  [
    EnumChunkRenderPass.BlendNoCull,
    EnumChunkRenderPass.Transparent,
    EnumChunkRenderPass.Liquid,
  ];

  private readonly Dictionary<string, bool> _translucent = [];
  private readonly Dictionary<AssetLocation, JObject> _shapes = [];

  private static IEnumerable<string> Files(AssetLocation texture) {
    string[] roots =
    [
      .. ShapeTextures.TextureRoots(
        "iiex",
        RepoPaths.Assets("iiex"),
        texture.Domain
      ),
    ];
    foreach (string root in roots) {
      string file = Path.Combine(root, texture.Path + ".png");
      string directory = Path.GetDirectoryName(file)!;
      if (!Directory.Exists(directory))
        continue;
      string[] found = Directory.GetFiles(directory, Path.GetFileName(file));
      if (found.Length > 0)
        return found;
    }
    return [];
  }

  private bool Translucent(AssetLocation texture) {
    string code = texture.ToString();
    if (!_translucent.TryGetValue(code, out bool known))
      _translucent[code] = known = Files(texture)
        .Any(f => PngReader.IsTranslucent(File.ReadAllBytes(f)));
    return known;
  }

  // The bases a texture draws with no overlay on them.
  private static IEnumerable<AssetLocation> LoneBases(CompositeTexture texture) {
    if (texture.Base != null && texture.BlendedOverlays is not { Length: > 0 })
      yield return texture.Base;
    foreach (
      CompositeTexture other in (texture.Alternates ?? []).Concat(
        texture.Tiles ?? []
      )
    )
      foreach (AssetLocation lone in LoneBases(other))
        yield return lone;
  }

  private static IEnumerable<CompositeShape> Shapes(CompositeShape? shape) =>
    shape == null
      ? []
      : new[] { shape }
        .Concat((shape.Alternates ?? []).SelectMany(Shapes))
        .Concat((shape.Overlays ?? []).SelectMany(Shapes));

  private JObject? ShapeOf(AssetLocation shape) {
    if (_shapes.TryGetValue(shape, out JObject? known))
      return known;
    string path = Path.Combine("shapes", shape.Path + ".json");
    string? file = ShapeTextures
      .TextureRoots("iiex", RepoPaths.Assets("iiex"), shape.Domain)
      .Select(root => Path.Combine(Path.GetDirectoryName(root)!, path))
      .FirstOrDefault(File.Exists);
    return file == null
      ? null
      : _shapes[shape] = JObject.Parse(File.ReadAllText(file));
  }

  // The texture names a shape's faces wear, split by whether the element's own pass is see-through.
  private static void Worn(
    JToken? elements,
    HashSet<string> solid,
    HashSet<string> glass
  ) {
    foreach (JObject element in elements?.OfType<JObject>() ?? []) {
      bool clear = ClearPasses.Contains(
        (EnumChunkRenderPass)((int?)element["renderPass"] ?? -1)
      );
      foreach (JProperty face in element["faces"]?.Children<JProperty>() ?? [])
        if (
          (bool?)face.Value["enabled"] != false
          && (string?)face.Value["texture"] is { } name
        )
          (clear ? glass : solid).Add(name.TrimStart('#'));
      Worn(element["children"], solid, glass);
    }
  }

  private IEnumerable<(string Key, AssetLocation Texture)> Drawn(Block block) {
    var solid = new HashSet<string>();
    var glass = new HashSet<string>();
    var shaped = new Dictionary<string, AssetLocation>();
    foreach (
      CompositeShape shape in Shapes(block.Shape)
        .Concat(Shapes(block.Lod0Shape))
        .Concat(Shapes(block.Lod2Shape))
    ) {
      if (shape.Base == null || ShapeOf(shape.Base) is not { } json)
        continue;
      Worn(json["elements"], solid, glass);
      foreach (
        JProperty named in (json["textures"] as JObject)?.Properties() ?? []
      )
        shaped[named.Name] = AssetLocation.Create(
          (string)named.Value!,
          shape.Base.Domain
        );
    }
    IDictionary<string, CompositeTexture> own =
      block.Textures ?? new TextureDictionary();
    glass.ExceptWith(solid);
    return own.Where(t => !glass.Contains(t.Key))
      .SelectMany(t => LoneBases(t.Value).Select(b => (t.Key, b)))
      .Concat(
        shaped
          .Where(t => solid.Contains(t.Key) && !own.ContainsKey(t.Key))
          .Select(t => (t.Key, t.Value))
      );
  }

  // Fails when a part is drawn in the thin red1 with no base under it (mutant: PartBrick.Textures without `common`).
  [Fact]
  public void No_solid_block_draws_a_translucent_texture_alone() {
    using TestWorld world = BlockLaws.Stand(
      Premise.NotEmpty(
        BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
        "iiex block definitions"
      ),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    var drawn = Premise.NotEmpty(
      world
        .World.Blocks.Where(b =>
          b?.Code?.Domain == "iiex" && !ClearPasses.Contains(b.RenderPass)
        )
        .SelectMany(b => Drawn(b).Select(t => (Block: b, t.Key, t.Texture))),
      "textures drawn by iiex blocks"
    );
    Premise.NotEmpty(
      drawn.Where(t => Files(t.Texture).Any()).Take(1),
      "texture files of iiex blocks"
    );

    string[] findings =
    [
      .. drawn
        // Panes and water are see-through on purpose.
        .Where(t =>
          !t.Texture.Path.StartsWith("block/glass/")
          && !t.Texture.Path.StartsWith("block/liquid/")
          && Translucent(t.Texture)
        )
        .GroupBy(t =>
          $"{t.Block.FirstCodePart()}-{t.Block.FirstCodePart(1)}: {t.Key} = {t.Texture}"
        )
        .Select(g => $"{g.Key} ({g.First().Block.Code})"),
    ];

    Assert.True(findings.Length == 0, string.Join("; ", findings));
  }
}
