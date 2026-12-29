using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Rendering;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Testing;

/// <summary>
/// Heat is drawn by the layer of <c>ExpandedLib.Rendering</c> alone: no second curve, no bright shape
/// that is not declared, every declared group follows its temperature, and nothing hot is drawn cold.
/// </summary>
/// <remarks>A finding is one line, <c>subject; reason</c>, keyed by <see cref="Key"/>. The source
/// findings read text with comments and string literals blanked; the shape findings read the block
/// and shape files of one asset tree.</remarks>
public static class HeatLaw {
  private const string LayerHome = "ExpandedLib/Rendering/Heat";

  private static readonly float[] Temperatures = [20f, 710f, 900f, 1200f];

  private static readonly (Regex Rule, string Reason)[] CurveRules =
  [
    (
      new(@"\bGetIncandescenceColor\w*\s*\(", RegexOptions.Compiled),
      "asks the game's incandescence colour"
    ),
    (
      new(@"\bExtraGlow\s*=(?![=>])(?!\s*0\s*;)", RegexOptions.Compiled),
      "sets the extra glow of a shader"
    ),
    (
      new(
        @"\bRgbaGlowIn\s*=(?![=>])(?!\s*new\s+Vec4f\s*\(\s*0f?\s*,\s*0f?\s*,\s*0f?\s*,\s*0f?\s*\))",
        RegexOptions.Compiled
      ),
      "sets the glow colour of a shader"
    ),
    (
      new(@"\bGlowLevelBitMask\b", RegexOptions.Compiled),
      "composes the glow bits of a vertex"
    ),
    (
      new(@"\bVertexFlags\s*=(?![=>])(?!\s*0\s*[,;}])", RegexOptions.Compiled),
      "sets the glow bits of a particle"
    ),
  ];

  private static readonly Regex UniformCall = new(
    @"\bUniform\s*\(",
    RegexOptions.Compiled
  );

  // Read against the raw text, where the uniform's name still stands.
  private static readonly Regex GlowUniform = new(
    @"\G\s*""(?:extraGlow|rgbaGlowIn)""\s*,(?!\s*0\s*\))",
    RegexOptions.Compiled
  );

  private static readonly Regex Temperature = new(
    @"\bGetTemperature\s*\(|\b\w*[Tt]emp(?:erature)?C?\b",
    RegexOptions.Compiled
  );

  private static readonly Regex Tesselates = new(
    @"\boverride\s+bool\s+OnTesselation\s*\(",
    RegexOptions.Compiled
  );

  private static readonly Regex Renderer = new(
    @"\bIRenderer\b",
    RegexOptions.Compiled
  );

  private static readonly Regex Layer = new(
    @"\b(?:HeatGlow(?!\s*\.\s*Light\b)|HeatShape|HeatShader|IGlowsWithHeat)\b"
      + @"|\bHeatTextures\s*\.\s*(?:For|ForCollectible|TextureAt|MeshOf)\b",
    RegexOptions.Compiled
  );

  private static readonly Regex HotTexture = new(
    @"liquid/lava|\bember",
    RegexOptions.Compiled
  );

  private static readonly Regex Attachment = new(
    @"\bnew\s+(?:\w+\s*(?:\.|::)\s*)*MotionAttachment\s*\(",
    RegexOptions.Compiled
  );

  private static readonly Regex GlowSet = new(
    @"\G\bGlow\s*=(?![=>])(?!\s*null\s*!?\s*[,}])",
    RegexOptions.Compiled
  );

  private static readonly Regex LineNumber = new(
    @":\d+(?=: )",
    RegexOptions.Compiled
  );

  /// <summary>The key of a finding in a list of excused ones: its subject, without the line number
  /// and the reason.</summary>
  /// <param name="finding">A line one of this class's findings returned.</param>
  [CheckHelper("the key a guard lists a finding of these rules by")]
  public static string Key(string finding) =>
    LineNumber.Replace(finding.Split("; ", 2)[0], "", 1);

  /// <summary>Every place outside the layer's own files that asks the game's incandescence colour,
  /// sets a glow uniform to anything but 0, or writes the glow bits of a vertex or particle.</summary>
  /// <param name="sourceFiles">C# files to read, each whole.</param>
  /// <returns><c>file:line: type; reason</c>, one a hit. Empty when clean.</returns>
  /// <exception cref="IOException">A file cannot be read, or does not exist.</exception>
  public static IReadOnlyList<string> SecondCurve(
    IEnumerable<string> sourceFiles
  ) {
    var findings = new List<string>();
    foreach (string file in sourceFiles.OrderBy(f => f, StringComparer.Ordinal)) {
      if (file.Replace('\\', '/').Contains(LayerHome, StringComparison.Ordinal))
        continue;
      string text = File.ReadAllText(file);
      string code = HarnessUse.CodeOnly(text);
      IEnumerable<(int At, string Reason)> hits = CurveRules
        .SelectMany(rule =>
          rule.Rule.Matches(code).Select(m => (m.Index, rule.Reason))
        )
        .Concat(
          UniformCall
            .Matches(code)
            .Where(m => GlowUniform.IsMatch(text, m.Index + m.Length))
            .Select(m => (m.Index, "sets a glow uniform of a shader"))
        );
      Dictionary<string, List<SourceLaws.TypePart>> types = SourceLaws.Types([
        file,
      ]);
      foreach ((int at, string reason) in hits.OrderBy(h => h.At)) {
        // The innermost type around the hit.
        string type =
          types
            .SelectMany(t => t.Value.Select(part => (t.Key, part)))
            .Where(t => at >= t.part.Start && at < t.part.End)
            .OrderByDescending(t => t.part.Start)
            .Select(t => t.Key)
            .FirstOrDefault()
          ?? Path.GetFileNameWithoutExtension(file);
        findings.Add(
          $"{Path.GetFileName(file)}:{HarnessUse.LineOf(code, at)}: {type}; {reason}"
        );
      }
    }
    return findings;
  }

  /// <summary>Every class that reads a temperature and draws itself, by <c>OnTesselation</c> or as
  /// an <c>IRenderer</c>, and names nothing of the layer; <c>HeatGlow.Light</c>, the block light, does
  /// not count. A word search: a temperature is any name
  /// ending in <c>Temp</c>, <c>TempC</c> or <c>Temperature</c>, so it names more than the faults.</summary>
  /// <param name="sourceFiles">C# files to read; a type's partial declarations are merged.</param>
  /// <returns><c>file:line: type; reason</c>, one a type. Empty when clean.</returns>
  /// <exception cref="IOException">A file cannot be read, or does not exist.</exception>
  public static IReadOnlyList<string> DrawnCold(IEnumerable<string> sourceFiles) {
    var findings = new List<string>();
    foreach (
      (string name, List<SourceLaws.TypePart> parts) in SourceLaws.Types(
        sourceFiles
      )
    ) {
      string[] bodies = [.. parts.Select(p => p.Code[p.Start..p.End])];
      bool draws =
        bodies.Any(Tesselates.IsMatch)
        || parts.Any(p => Renderer.IsMatch(Header(p)));
      if (!draws || bodies.Any(Layer.IsMatch))
        continue;
      foreach (SourceLaws.TypePart part in parts) {
        Match hit = Temperature.Match(part.Code[..part.End], part.Start);
        if (!hit.Success)
          continue;
        findings.Add(
          $"{Path.GetFileName(part.File)}:{HarnessUse.LineOf(part.Code, hit.Index)}: {name}; "
            + "reads a temperature and draws itself without the heat layer"
        );
        break;
      }
    }
    return findings;
  }

  /// <summary>Every <c>new MotionAttachment(...)</c>, the name qualified or not, whose own initializer sets no
  /// <c>Glow</c> or sets the literal <c>null</c>, which a held stack is drawn cold by. A word search: the value set is
  /// not judged otherwise, an attachment that can never be hot is listed too, and one made by a target-typed
  /// <c>new</c> is not seen.</summary>
  /// <param name="sourceFiles">C# files to read, each whole.</param>
  /// <returns><c>file:line: file name; reason</c>, one a hit. Empty when clean.</returns>
  /// <exception cref="IOException">A file cannot be read, or does not exist.</exception>
  public static IReadOnlyList<string> ColdAttachments(
    IEnumerable<string> sourceFiles
  ) {
    var findings = new List<string>();
    foreach (string file in sourceFiles.OrderBy(f => f, StringComparer.Ordinal)) {
      string code = HarnessUse.CodeOnly(File.ReadAllText(file));
      foreach (Match made in Attachment.Matches(code)) {
        int at = Past(code, made.Index + made.Length - 1, '(', ')');
        while (at < code.Length && char.IsWhiteSpace(code[at]))
          at++;
        if (at < code.Length && code[at] == '{' && SetsGlow(code, at))
          continue;
        findings.Add(
          $"{Path.GetFileName(file)}:{HarnessUse.LineOf(code, made.Index)}: "
            + $"{Path.GetFileNameWithoutExtension(file)}; carries a mesh with no glow"
        );
      }
    }
    return findings;
  }

  // Whether the initializer opening at open sets Glow at its own depth, not in an object or lambda inside it.
  private static bool SetsGlow(string code, int open) {
    int depth = 0;
    int end = Past(code, open, '{', '}');
    for (int i = open; i < end; i++)
      if (code[i] is '{' or '(' or '[')
        depth++;
      else if (code[i] is '}' or ')' or ']')
        depth--;
      else if (depth == 1 && GlowSet.IsMatch(code, i))
        return true;
    return false;
  }

  // The index after the bracket that closes the one at open.
  private static int Past(string code, int open, char opening, char closing) {
    int depth = 0;
    for (int i = open; i < code.Length; i++)
      if (code[i] == opening)
        depth++;
      else if (code[i] == closing && --depth == 0)
        return i + 1;
    return code.Length;
  }

  /// <summary>Every top-level group of a shape that has a face with a glow of its own, or in a
  /// lava or ember texture, and that no block drawing the shape declares under
  /// <c>heatGlow.groups</c>.</summary>
  /// <param name="domain">The domain of the tree, which a shape reference without one takes.</param>
  /// <param name="assetTree">The folder holding <c>blocktypes</c> and <c>shapes</c>.</param>
  /// <returns><c>shape: group; reason</c>, the shape as its path under <c>shapes</c>. Empty when
  /// clean.</returns>
  /// <exception cref="IOException">A file cannot be read.</exception>
  public static IReadOnlyList<string> BrightShapes(
    string domain,
    string assetTree
  ) {
    Dictionary<string, JObject> shapes = Shapes(assetTree);
    var drawn = new List<(Blocktype Block, string Shape)>(
      Blocktypes(domain, assetTree)
        .SelectMany(block =>
          block.Shapes.SelectMany(wanted =>
            Matching(shapes.Keys, wanted).Select(shape => (block, shape))
          )
        )
    );
    var findings = new SortedSet<string>(StringComparer.Ordinal);
    foreach ((string path, JObject shape) in shapes) {
      Blocktype[] blocks =
      [
        .. drawn.Where(d => d.Shape == path).Select(d => d.Block),
      ];
      HashSet<string> declared = [.. blocks.SelectMany(b => b.Groups)];
      bool Hot(string code) =>
        blocks
          .SelectMany(b => b.Textures[code])
          .Append((string?)shape["textures"]?[code] ?? "")
          .Any(HotTexture.IsMatch);
      foreach (JObject group in Children(shape, "elements")) {
        string name = (string?)group["name"] ?? "";
        if (declared.Contains(name))
          continue;
        foreach (JObject face in Faces(group)) {
          if ((bool?)face["enabled"] == false)
            continue;
          if ((int?)face["glow"] > 0)
            findings.Add($"{path}: {name}; a face glows of its own");
          if (Hot(((string?)face["texture"] ?? "").TrimStart('#')))
            findings.Add($"{path}: {name}; a face draws lava or ember");
        }
      }
    }
    return [.. findings];
  }

  /// <summary>Draws every group a block declares under <c>heatGlow.groups</c> at 20, 710, 900 and
  /// 1200 C: the shape must have it, its faces must carry the vertex glow and the texture of the
  /// temperature's band, no two of the four may share a mesh key, and its cold texture must not be
  /// lava.</summary>
  /// <param name="domain">The domain of the tree, which a shape reference without one takes.</param>
  /// <param name="assetTree">The folder holding <c>blocktypes</c> and <c>shapes</c>.</param>
  /// <returns><c>shape: group; reason</c>, or <c>blocktype: shape; reason</c> for a shape the tree
  /// lacks. Empty when clean.</returns>
  /// <exception cref="IOException">A file cannot be read.</exception>
  public static IReadOnlyList<string> UnfollowedGroups(
    string domain,
    string assetTree
  ) {
    Dictionary<string, JObject> shapes = Shapes(assetTree);
    var findings = new SortedSet<string>(StringComparer.Ordinal);
    foreach (Blocktype block in Blocktypes(domain, assetTree)) {
      if (block.Groups.Count == 0)
        continue;
      foreach (string wanted in block.Shapes) {
        string[] found = [.. Matching(shapes.Keys, wanted)];
        if (found.Length == 0)
          findings.Add($"{block.Path}: {wanted}; no such shape");
        foreach (string path in found) {
          Shape shape = shapes[path].ToObject<Shape>()!;
          shape.ResolveReferences(new RecordingLogger(), path);
          foreach (string group in block.Groups)
            foreach (string reason in Unfollowed(shape, group, block))
              findings.Add($"{path}: {group}; {reason}");
        }
      }
    }
    return [.. findings];
  }

  private static IEnumerable<string> Unfollowed(
    Shape shape,
    string group,
    Blocktype block
  ) {
    ShapeElement? source = shape.Elements.FirstOrDefault(e => e.Name == group);
    if (source == null) {
      yield return "the shape has no such group";
      yield break;
    }
    JObject entry = block.Entries[group];
    bool fuel = (string?)entry["as"] == "fuel";
    bool Surface(string code) =>
      fuel
      || (string?)entry["as"] == "surface"
      || entry["surfaceTextures"] is JArray codes
        && codes.Any(c => (string?)c == code.TrimStart('#'));
    var declaring = new Block {
      Attributes = new JsonObject(
        new JObject {
          [HeatGroups.AttributeKey] = new JObject {
            ["groups"] = new JObject { [group] = entry.DeepClone() },
          },
        }
      ),
    };
    var keys = new HashSet<string>();
    foreach (float temperature in Temperatures) {
      HeatShape reading = HeatShape.Read(
        shape,
        declaring,
        new Steady(temperature)
      );
      keys.Add(reading.Key);
      ShapeElement drawn = reading
        .Heated(shape)
        .Elements.First(e => e.Name == group);
      if (
        !Follows(
          source,
          drawn,
          HeatGlow.Band(temperature),
          HasSize(source),
          fuel,
          Surface
        )
      )
        yield return $"at {temperature} C a face lacks the band's glow or texture";
    }
    if (keys.Count < Temperatures.Length)
      yield return "two of 20, 710, 900 and 1200 C share a mesh key";
    foreach (ShapeElementFace face in Faces(source)) {
      string code = face.Texture?.TrimStart('#') ?? "";
      string[] named = [.. block.Textures[code]];
      if (named.Length == 0 && shape.Textures?.ContainsKey(code) == true)
        named = [shape.Textures[code].ToString()];
      if (named.Any(t => t.Contains("liquid/lava", StringComparison.Ordinal)))
        yield return "its cold texture is lava";
    }
  }

  private static bool Follows(
    ShapeElement source,
    ShapeElement drawn,
    int band,
    bool own,
    bool fuel,
    System.Func<string, bool> surface
  ) {
    int glow = band > 0 ? HeatGlow.Vertex(HeatGlow.BandTemp(band)) : 0;
    ShapeElementFace[] cold = source.FacesResolved ?? [];
    for (int i = 0; own && i < cold.Length; i++) {
      if (cold[i] is not { } face)
        continue;
      string? texture =
        band <= 0 || face.Texture == null ? face.Texture
        : fuel ? HeatTextures.Burning(face.Texture, band)
        : HeatTextures.Marked(face.Texture, band, surface(face.Texture));
      ShapeElementFace hot = drawn.FacesResolved![i];
      if (hot.Glow != glow || hot.Texture != texture)
        return false;
    }
    return (source.Children ?? [])
      .Zip(drawn.Children ?? [])
      .All(pair => Follows(pair.First, pair.Second, band, true, fuel, surface));
  }

  private static bool HasSize(ShapeElement el) =>
    el.From is { } from && el.To is { } to && !from.SequenceEqual(to);

  private static IEnumerable<ShapeElementFace> Faces(ShapeElement el) =>
    (el.FacesResolved ?? [])
      .OfType<ShapeElementFace>()
      .Concat((el.Children ?? []).SelectMany(Faces));

  private static IEnumerable<JObject> Faces(JObject el) =>
    (el["faces"] as JObject)
      ?.Properties()
      .Select(p => p.Value)
      .OfType<JObject>()
      .Concat(Children(el, "children").SelectMany(Faces))
    ?? Children(el, "children").SelectMany(Faces);

  private static IEnumerable<JObject> Children(JObject of, string key) =>
    (of[key] as JArray)?.OfType<JObject>() ?? [];

  // The type's declaration up to its body, base list included.
  private static string Header(SourceLaws.TypePart part) {
    int from = part.Code.LastIndexOfAny(['{', '}', ';'], part.Start - 1);
    return part.Code[(from + 1)..part.Start];
  }

  private sealed record Blocktype(
    string Path,
    IReadOnlyList<string> Shapes,
    IReadOnlyList<string> Groups,
    IReadOnlyDictionary<string, JObject> Entries,
    ILookup<string, string> Textures
  );

  private static IEnumerable<(string Path, JObject Json)> Files(
    string folder
  ) =>
    Directory.Exists(folder)
      ? Directory
        .EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(file =>
          (
            System.IO.Path.GetRelativePath(folder, file).Replace('\\', '/'),
            JObject.Parse(File.ReadAllText(file))
          )
        )
      : [];

  private static Dictionary<string, JObject> Shapes(string assetTree) =>
    Files(System.IO.Path.Combine(assetTree, "shapes"))
      .ToDictionary(f => f.Path, f => f.Json);

  private static IEnumerable<Blocktype> Blocktypes(
    string domain,
    string assetTree
  ) {
    foreach (
      (string path, JObject json) in Files(
        System.IO.Path.Combine(assetTree, "blocktypes")
      )
    ) {
      string[] shapes =
      [
        .. new[] { json["shape"], json["shapeByType"] }
          .OfType<JContainer>()
          .SelectMany(t => t.DescendantsAndSelf().OfType<JProperty>())
          .Where(p => p.Name == "base")
          .Select(p => (string)p.Value!)
          .Select(s => s.Contains(':') ? s : $"{domain}:{s}")
          .Where(s => s.StartsWith(domain + ":", StringComparison.Ordinal))
          .Select(s => s[(domain.Length + 1)..] + ".json")
          .Distinct(),
      ];
      IEnumerable<JToken?> attributes = ByType(json, "attributes");
      var entries = attributes
        .Select(a => a?[HeatGroups.AttributeKey]?["groups"] as JObject)
        .OfType<JObject>()
        .SelectMany(g => g.Properties())
        .GroupBy(p => p.Name)
        .ToDictionary(
          g => g.Key,
          g => g.Select(p => p.Value).OfType<JObject>().FirstOrDefault() ?? []
        );
      yield return new Blocktype(
        path,
        shapes,
        [.. entries.Keys],
        entries,
        ByType(json, "textures")
          .OfType<JObject>()
          .SelectMany(t => t.Properties())
          .ToLookup(p => p.Name, p => (string?)p.Value["base"] ?? "")
      );
    }
  }

  // A blocktype's object under key, and each variant's under keyByType.
  private static IEnumerable<JToken?> ByType(JObject json, string key) =>
    new[] { json[key] }.Concat(
      (json[key + "ByType"] as JObject)?.Properties().Select(p => p.Value) ?? []
    );

  // A shape reference may hold {variant} places.
  private static IEnumerable<string> Matching(
    IEnumerable<string> shapes,
    string wanted
  ) {
    var pattern = new Regex(
      "^" + Regex.Replace(Regex.Escape(wanted), @"\\\{[^}]*}", "[^/]*") + "$"
    );
    return shapes.Where(s => pattern.IsMatch(s));
  }

  private sealed class Steady(float temperature) : IGlowsWithHeat {
    public float? HeatOf(string path) => temperature;
  }
}
