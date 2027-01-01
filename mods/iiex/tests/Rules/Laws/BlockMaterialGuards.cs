using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Every generated block type breaks and hits with a sound and bursts in the colour of one of its own textures.
/// </summary>
public class BlockMaterialGuards {
  private const string Domain = "iiex";
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  /// <summary>What a block type lacks: a break or hit sound, or a <c>particlesTextureCode</c> that names none of
  /// its own <c>textures</c> or <c>texturesByType</c> keys. Empty when it has them all.</summary>
  public static List<string> Findings(JObject block) {
    var findings = new List<string>();
    foreach (string sound in new[] { "break", "hit" })
      if (
        block["sounds"]?[sound] == null
        && block["sounds"]?[sound + "ByType"] == null
      )
        findings.Add($"no {sound} sound");

    string? code = (string?)block["particlesTextureCode"];
    var keys = new HashSet<string>();
    if (block["textures"] is JObject own)
      keys.UnionWith(own.Properties().Select(p => p.Name));
    if (block["texturesByType"] is JObject byType)
      foreach (
        JObject map in byType
          .Properties()
          .Select(p => p.Value)
          .OfType<JObject>()
      )
        keys.UnionWith(map.Properties().Select(p => p.Name));
    if (code == null)
      findings.Add("no particlesTextureCode");
    else if (!keys.Contains(code))
      findings.Add(
        $"particlesTextureCode \"{code}\" is not a key of its textures"
      );
    return findings;
  }

  private static readonly string[] NonMetalSound =
  [
    "block/ceramic",
    "block/rock-",
    "block/stone",
    "block/loosestone",
    "block/planks",
    "block/gravel",
    "block/loosegravel",
    "block/dirt",
  ];

  private static bool NonMetal(string? sound) =>
    sound != null
    && NonMetalSound.Any(p => sound.Replace("game:", "").StartsWith(p));

  /// <summary>The texture the <paramref name="shape"/> draws over the most area, as the block resolves it: its
  /// own <c>textures</c> or <c>texturesByType</c> (the particle key left out), else the shape's. A face counts
  /// the element's size along its two axes; faces switched off, or of elements outside
  /// <paramref name="selective"/> when given, are not counted. Null when no face resolves.</summary>
  public static string? MostDrawnTexture(
    JObject block,
    JObject shape,
    IReadOnlyCollection<string>? selective
  ) {
    var own = new Dictionary<string, string?>();
    if (block["textures"] is JObject plain)
      foreach (JProperty p in plain.Properties())
        own[p.Name] = (string?)p.Value["base"];
    if (block["texturesByType"] is JObject byType)
      foreach (
        JObject map in byType
          .Properties()
          .Select(p => p.Value)
          .OfType<JObject>()
      )
        foreach (JProperty p in map.Properties())
          own.TryAdd(p.Name, (string?)p.Value["base"]);
    own.Remove(IiexBlockDefaults.ParticleKey);
    var drawn = new Dictionary<string, double>();
    var fromShape = shape["textures"] as JObject;
    CountFaces(
      shape["elements"] as JArray,
      "",
      selective,
      drawn,
      key => own.GetValueOrDefault(key) ?? (string?)fromShape?[key]
    );
    return drawn
      .OrderByDescending(d => d.Value)
      .Select(d => d.Key)
      .FirstOrDefault();
  }

  private static void CountFaces(
    JArray? elements,
    string parent,
    IReadOnlyCollection<string>? selective,
    Dictionary<string, double> drawn,
    System.Func<string, string?> resolve
  ) {
    foreach (JObject element in elements?.OfType<JObject>() ?? []) {
      string path = parent + (string?)element["name"];
      if (
        selective == null
        || selective.Any(s =>
          s[..^2] == path || path.StartsWith(s[..^1]) || s == path
        )
      )
        foreach (
          JProperty face in (element["faces"] as JObject)?.Properties() ?? []
        )
          if (
            (bool?)face.Value["enabled"] != false
            && (string?)face.Value["texture"] is { } key
            && resolve(key.TrimStart('#')) is { } texture
          )
            drawn[texture] =
              drawn.GetValueOrDefault(texture) + Area(element, face.Name);
      CountFaces(
        element["children"] as JArray,
        path + "/",
        selective,
        drawn,
        resolve
      );
    }
  }

  private static double Area(JObject element, string face) {
    if (
      element["from"] is not JArray from
      || element["to"] is not JArray to
      || from.Count < 3
      || to.Count < 3
    )
      return 0;
    double x = System.Math.Abs((double)to[0] - (double)from[0]);
    double y = System.Math.Abs((double)to[1] - (double)from[1]);
    double z = System.Math.Abs((double)to[2] - (double)from[2]);
    return face switch {
      "north" or "south" => x * y,
      "east" or "west" => z * y,
      _ => x * z,
    };
  }

  /// <summary>Whether a block type drawn mostly of a <c>block/metal/</c> texture has a place, break or hit sound
  /// (plain or by type) or a <c>byTool</c> hit or break of a ceramic, stone, gravel, soil or wood class. False
  /// when <paramref name="mostDrawn"/> is null or not metal.</summary>
  public static bool MetalBlockBreaksAsOtherMaterial(
    JObject block,
    string? mostDrawn
  ) {
    if (mostDrawn == null || !mostDrawn.Contains("block/metal/"))
      return false;

    if (block["sounds"] is not JObject sounds)
      return false;
    var found = new List<string?>();
    foreach (string type in new[] { "place", "break", "hit" }) {
      found.Add((string?)sounds[type]);
      if (sounds[type + "ByType"] is JObject byType)
        found.AddRange(byType.Properties().Select(p => (string?)p.Value));
    }
    if (sounds["byTool"] is JObject tools)
      foreach (
        JObject tool in tools
          .Properties()
          .Select(p => p.Value)
          .OfType<JObject>()
      ) {
        found.Add((string?)tool["hit"]);
        found.Add((string?)tool["break"]);
      }
    return found.Any(NonMetal);
  }

  private static readonly string[] PotSound =
  [
    "block/ceramicbreak",
    "block/ceramichit",
  ];

  /// <summary>Whether a block type drawn mostly of a <c>block/clay/brick/</c> texture breaks or is hit (plain or by
  /// type) with the ceramic pot's sound. False when <paramref name="mostDrawn"/> is null or not brick.</summary>
  public static bool BrickBlockBreaksAsPot(JObject block, string? mostDrawn) {
    if (mostDrawn == null || !mostDrawn.Contains("block/clay/brick/"))
      return false;

    if (block["sounds"] is not JObject sounds)
      return false;
    var found = new List<string?>();
    foreach (string type in new[] { "break", "hit" }) {
      found.Add((string?)sounds[type]);
      if (sounds[type + "ByType"] is JObject byType)
        found.AddRange(byType.Properties().Select(p => (string?)p.Value));
    }
    return found.Any(f =>
      f != null && PotSound.Any(p => f.Replace("game:", "").StartsWith(p))
    );
  }

  private static readonly string[] MetalSound =
  [
    "block/anvil",
    "block/chute",
    "block/metal",
  ];

  /// <summary>Whether a block type drawn mostly of a <c>block/clay/brick/</c> texture places with a plain sound,
  /// or breaks or is hit (plain, by type or by tool), with a metal one. A <c>placeByType</c> sound is the iron
  /// first stage's and is not read. False when <paramref name="mostDrawn"/> is null or not brick.</summary>
  public static bool BrickBlockSoundsAsMetal(JObject block, string? mostDrawn) {
    if (mostDrawn == null || !mostDrawn.Contains("block/clay/brick/"))
      return false;

    if (block["sounds"] is not JObject sounds)
      return false;
    var found = new List<string?> { (string?)sounds["place"] };
    foreach (string type in new[] { "break", "hit" }) {
      found.Add((string?)sounds[type]);
      if (sounds[type + "ByType"] is JObject byType)
        found.AddRange(byType.Properties().Select(p => (string?)p.Value));
    }
    if (sounds["byTool"] is JObject tools)
      foreach (
        JObject tool in tools
          .Properties()
          .Select(p => p.Value)
          .OfType<JObject>()
      ) {
        found.Add((string?)tool["hit"]);
        found.Add((string?)tool["break"]);
      }
    return found.Any(f =>
      f != null && MetalSound.Any(p => f.Replace("game:", "").StartsWith(p))
    );
  }

  [Fact]
  public void A_block_drawn_mostly_of_brick_never_sounds_as_metal() {
    List<string> findings = MostDrawnOfEveryBlock(BrickBlockSoundsAsMetal);

    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  // Fails when BrickBlockSoundsAsMetal accepts a metal place, break, hit or byTool sound on a brick block, reads
  // a placeByType sound, or flags a stone sound or a block that is not brick.
  [Fact]
  [PlantedDefect(typeof(BlockMaterialGuards), nameof(BrickBlockSoundsAsMetal))]
  public void A_brick_block_with_a_metal_sound_is_found() {
    var anvil = JObject.Parse(
      """{ "sounds": { "place": "game:block/anvil" } }"""
    );
    var chute = JObject.Parse(
      """{ "sounds": { "hitByType": { "*-a": "game:block/chute" } } }"""
    );
    var tool = JObject.Parse(
      """{ "sounds": { "byTool": { "Pickaxe": { "hit": "game:block/rock-hit-pickaxe", "break": "game:block/chute" } } } }"""
    );
    var iron = JObject.Parse(
      """{ "sounds": { "place": "game:block/ceramicplace", "placeByType": { "*": "game:block/anvil" } } }"""
    );
    var stone = JObject.Parse(
      """{ "sounds": { "break": "game:block/rock-break-pickaxe" } }"""
    );
    const string Brick = "game:block/clay/brick/four/running/fire1";
    Assert.True(BrickBlockSoundsAsMetal(anvil, Brick));
    Assert.True(BrickBlockSoundsAsMetal(chute, Brick));
    Assert.True(BrickBlockSoundsAsMetal(tool, Brick));
    Assert.False(BrickBlockSoundsAsMetal(iron, Brick));
    Assert.False(BrickBlockSoundsAsMetal(stone, Brick));
    Assert.False(BrickBlockSoundsAsMetal(anvil, "iiex:block/metal/castiron"));
    Assert.False(BrickBlockSoundsAsMetal(anvil, null));
  }

  private static List<string> MostDrawnOfEveryBlock(
    System.Func<JObject, string?, bool> found
  ) {
    string shapes = Path.Combine(RepoPaths.Assets(Domain), "shapes");
    var findings = new List<string>();
    int read = 0;
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect(Domain, Mod)
        .OfType<ExBlockDef>()
    ) {
      JObject block = def.ToJson();
      JToken? use =
        block["shape"]?["base"] != null
          ? block["shape"]
          : (block["shapebytype"] as JObject)
            ?.Properties()
            .Select(p => p.Value)
            .FirstOrDefault();
      string? shapeBase = (string?)use?["base"];
      if (
        shapeBase == null
        || !shapeBase.StartsWith(Domain + ":")
        || shapeBase.Contains('{')
      )
        continue;
      string file = Path.Combine(
        shapes,
        shapeBase[(Domain.Length + 1)..] + ".json"
      );
      if (!File.Exists(file))
        continue;
      read++;
      var selective = (use!["selectiveElements"] as JArray)
        ?.Select(t => (string)t!)
        .ToList();
      string? most = MostDrawnTexture(
        block,
        JObject.Parse(File.ReadAllText(file)),
        selective
      );
      if (found(block, most))
        findings.Add($"{def.Location.Path}: draws {most}");
    }

    Assert.True(read > 0, "no iiex block def names an iiex shape");
    return findings;
  }

  /// <summary>The texture a block type declares as its main material, <c>textures.mainmaterial</c> plain or in
  /// the first by-type map that has it; null when it declares none.</summary>
  public static string? DeclaredMainTexture(JObject block) {
    if (
      (string?)block["textures"]?[IiexBlockDefaults.ParticleKey]?["base"] is { } own
    )
      return own;
    return (block["texturesByType"] as JObject)
      ?.Properties()
      .Select(p => (string?)p.Value[IiexBlockDefaults.ParticleKey]?["base"])
      .FirstOrDefault(t => t != null);
  }

  [Fact]
  public void A_block_declared_of_brick_breaks_as_brick_not_as_a_pot() {
    var findings = new List<string>();
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect(Domain, Mod)
        .OfType<ExBlockDef>()
    ) {
      JObject block = def.ToJson();
      string? main = DeclaredMainTexture(block);
      if (BrickBlockBreaksAsPot(block, main))
        findings.Add($"{def.Location.Path}: declares {main}");
    }

    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  // Fails when DeclaredMainTexture reads another texture key than the main material's, or misses a by-type map.
  [Fact]
  [PlantedDefect(typeof(BlockMaterialGuards), nameof(DeclaredMainTexture))]
  public void The_declared_main_texture_is_read_plain_or_by_type() {
    var plain = JObject.Parse(
      """{ "textures": { "mainmaterial": { "base": "a" }, "other": { "base": "b" } } }"""
    );
    var typed = JObject.Parse(
      """{ "texturesByType": { "*-x": { "other": { "base": "b" } }, "*-y": { "mainmaterial": { "base": "c" } } } }"""
    );
    Assert.Equal("a", DeclaredMainTexture(plain));
    Assert.Equal("c", DeclaredMainTexture(typed));
    Assert.Null(DeclaredMainTexture(JObject.Parse("{}")));
  }

  [Fact]
  public void A_block_drawn_mostly_of_brick_breaks_as_brick_not_as_a_pot() {
    List<string> findings = MostDrawnOfEveryBlock(BrickBlockBreaksAsPot);

    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  private static readonly string[] LaidBrick =
  [
    "furnace/bandedbrick",
    "furnace/bandedbrickplain",
    "furnace/casing",
    "furnace/cruciblecore",
    "furnace/firebox",
    "furnace/heatingcore",
    "furnace/hoopedbrick",
    "smokestack/intake",
    "molten/canal/brick/tap",
    "structural/floor",
    "structural/stairs",
    "structural/wallbox",
    "mpenergy/axlewall/brick",
  ];

  // Fails when a laid-brick block declares Ceramic and so breaks and is hit with the pot's sound whatever its
  // texture is called; the vessel hearth stays the control that does (mutant: furnace/hoopedbrick back to Ceramic).
  [Fact]
  public void Laid_brick_blocks_never_break_with_the_pot_sound() {
    Dictionary<string, JObject> blocks = DefinitionGoldens
      .Collect(Domain, Mod)
      .OfType<ExBlockDef>()
      .ToDictionary(d => d.Location.Path, d => d.ToJson());
    const string Brick = "game:block/clay/brick/four/running/fire1";

    foreach (string row in LaidBrick)
      Assert.False(
        BrickBlockBreaksAsPot(blocks[$"blocktypes/{row}.json"], Brick),
        $"{row} breaks as a pot"
      );
    Assert.True(
      BrickBlockBreaksAsPot(
        blocks["blocktypes/furnace/cruciblehearth.json"],
        Brick
      )
    );
  }

  // Fails when BrickBlockBreaksAsPot accepts a pot break or hit on a brick block, or flags a stone sound or a
  // block that is not brick.
  [Fact]
  [PlantedDefect(typeof(BlockMaterialGuards), nameof(BrickBlockBreaksAsPot))]
  public void A_brick_block_with_a_pot_break_is_found() {
    var pot = JObject.Parse(
      """{ "sounds": { "break": "game:block/ceramicbreak" } }"""
    );
    var hit = JObject.Parse(
      """{ "sounds": { "break": "game:block/rock-break-pickaxe", "hitByType": { "*-a": "game:block/ceramichit" } } }"""
    );
    var stone = JObject.Parse(
      """{ "sounds": { "break": "game:block/rock-break-pickaxe", "hit": "game:block/rock-hit-pickaxe" } }"""
    );
    const string Brick = "game:block/clay/brick/four/running/fire1";
    Assert.True(BrickBlockBreaksAsPot(pot, Brick));
    Assert.True(BrickBlockBreaksAsPot(hit, Brick));
    Assert.False(BrickBlockBreaksAsPot(stone, Brick));
    Assert.False(
      BrickBlockBreaksAsPot(pot, "game:block/clay/vessel/sides/burned")
    );
    Assert.False(BrickBlockBreaksAsPot(pot, null));
  }

  // Blocks whose shown stage draws iron and whose built part is mostly brick.
  private static readonly string[] IronShownStage =
  [
    "furnace/coldblasttop",
    "furnace/cupolahearth",
    "furnace/cupolatop",
    "furnace/firebox",
  ];

  [Fact]
  public void A_block_drawn_mostly_of_metal_breaks_as_metal() {
    string shapes = Path.Combine(RepoPaths.Assets(Domain), "shapes");
    var findings = new List<string>();
    int read = 0;
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect(Domain, Mod)
        .OfType<ExBlockDef>()
    ) {
      JObject block = def.ToJson();
      JToken? use =
        block["shape"]?["base"] != null
          ? block["shape"]
          : (block["shapebytype"] as JObject)
            ?.Properties()
            .Select(p => p.Value)
            .FirstOrDefault();
      string? shapeBase = (string?)use?["base"];
      if (
        shapeBase == null
        || !shapeBase.StartsWith(Domain + ":")
        || shapeBase.Contains('{')
      )
        continue;
      string file = Path.Combine(
        shapes,
        shapeBase[(Domain.Length + 1)..] + ".json"
      );
      if (!File.Exists(file))
        continue;
      read++;
      var selective = (use!["selectiveElements"] as JArray)
        ?.Select(t => (string)t!)
        .ToList();
      string? most = MostDrawnTexture(
        block,
        JObject.Parse(File.ReadAllText(file)),
        selective
      );
      if (IronShownStage.Any(p => def.Location.Path == $"blocktypes/{p}.json"))
        continue;
      if (MetalBlockBreaksAsOtherMaterial(block, most))
        findings.Add($"{def.Location.Path}: draws {most}");
    }

    Assert.True(read > 0, "no iiex block def names an iiex shape");
    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  // Fails when the most-drawn texture counts faces instead of their area.
  [Fact]
  [PlantedDefect(typeof(BlockMaterialGuards), nameof(MostDrawnTexture))]
  public void The_most_drawn_texture_is_found_by_drawn_area() {
    var block = JObject.Parse(
      """{ "textures": { "m": { "base": "game:block/metal/x" }, "mainmaterial": { "base": "game:block/clay/y" } } }"""
    );
    var shape = JObject.Parse(
      """{ "textures": { "b": "game:block/clay/y" }, "elements": [ { "name": "A", "from": [0, 0, 0], "to": [1, 1, 1], "faces": { "north": { "texture": "#m" }, "east": { "texture": "#m" }, "up": { "texture": "#m" } }, "children": [ { "name": "B", "from": [0, 0, 0], "to": [4, 4, 4], "faces": { "north": { "texture": "#b" } } } ] } ] }"""
    );
    Assert.Equal("game:block/clay/y", MostDrawnTexture(block, shape, null));
  }

  // Fails when MetalBlockBreaksAsOtherMaterial accepts a ceramic break, place or byTool rock entry on a metal
  // block, or flags a metal sound or a non-metal block.
  [Fact]
  [PlantedDefect(
    typeof(BlockMaterialGuards),
    nameof(MetalBlockBreaksAsOtherMaterial)
  )]
  public void A_metal_block_with_a_ceramic_break_is_found() {
    var ceramic = JObject.Parse(
      """{ "sounds": { "break": "game:block/ceramicbreak" } }"""
    );
    var metal = JObject.Parse(
      """{ "sounds": { "break": "game:block/chute" } }"""
    );
    Assert.True(
      MetalBlockBreaksAsOtherMaterial(ceramic, "iiex:block/metal/castiron")
    );
    Assert.False(
      MetalBlockBreaksAsOtherMaterial(metal, "iiex:block/metal/castiron")
    );
    Assert.False(MetalBlockBreaksAsOtherMaterial(ceramic, "game:block/clay/y"));
    Assert.False(MetalBlockBreaksAsOtherMaterial(ceramic, null));
    var placed = JObject.Parse(
      """{ "sounds": { "break": "game:block/chute", "place": "game:block/ceramicplace" } }"""
    );
    var pickaxe = JObject.Parse(
      """{ "sounds": { "break": "game:block/chute", "byTool": { "Pickaxe": { "hit": "game:block/rock-hit-pickaxe", "break": "game:block/rock-break-pickaxe" } } } }"""
    );
    Assert.True(
      MetalBlockBreaksAsOtherMaterial(placed, "iiex:block/metal/castiron")
    );
    Assert.True(
      MetalBlockBreaksAsOtherMaterial(pickaxe, "iiex:block/metal/castiron")
    );
  }

  [Fact]
  public void Every_block_type_has_sounds_and_a_particle_texture() {
    var findings = new List<string>();
    foreach (
      ExBlockDef def in DefinitionGoldens
        .Collect(Domain, Mod)
        .OfType<ExBlockDef>()
    )
      foreach (string finding in Findings(def.ToJson()))
        findings.Add($"{def.Code}: {finding}");

    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  [Fact]
  public void Some_block_defs_are_collected() {
    Premise.NotEmpty(
      DefinitionGoldens.Collect(Domain, Mod).OfType<ExBlockDef>(),
      "iiex block defs"
    );
  }

  // Fails when Findings accepts a missing sound, a missing code or a code that names no texture key.
  [Fact]
  [PlantedDefect(typeof(BlockMaterialGuards), nameof(Findings))]
  public void A_block_type_missing_a_sound_or_a_particle_key_is_found() {
    var ok = JObject.Parse(
      """{ "sounds": { "break": "a", "hitByType": { "*": "b" } }, "textures": { "m": "x" }, "particlesTextureCode": "m" }"""
    );
    Assert.Empty(Findings(ok));
    Assert.Equal(
      ["no break sound"],
      Findings(
        JObject.Parse(
          """{ "sounds": { "hit": "b" }, "textures": { "m": "x" }, "particlesTextureCode": "m" }"""
        )
      )
    );
    Assert.Equal(
      ["no particlesTextureCode"],
      Findings(
        JObject.Parse(
          """{ "sounds": { "break": "a", "hit": "b" }, "textures": { "m": "x" } }"""
        )
      )
    );
    Assert.Equal(
      ["particlesTextureCode \"q\" is not a key of its textures"],
      Findings(
        JObject.Parse(
          """{ "sounds": { "break": "a", "hit": "b" }, "textures": { "m": "x" }, "particlesTextureCode": "q" }"""
        )
      )
    );
  }
}
