using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Mat4d = ExpandedLib.Shapes.Core.Mat4d;

namespace ExpandedLib.Shapes.Serve;

/// <summary>The textured mesh of a box sheet's block, and the PNG behind each texture key it names.</summary>
public sealed class MeshSource {
  private readonly TextureRoots roots;
  private readonly Lazy<BlockIndex> index;
  private readonly string exmods;

  /// <summary>Names the checkout the blocktypes, shapes and mod textures are read from.</summary>
  /// <param name="exmods">The checkout that holds <c>mods/</c>.</param>
  /// <param name="game">The game install; null finds the workspace's. Textures come from it, or from a sibling
  /// install under the same folder when it carries no <c>assets/survival/textures</c> (a server install).</param>
  public MeshSource(string exmods, string? game = null)
    : this(exmods, TexturesOf(exmods, game), game) { }

  private static TextureRoots TexturesOf(string exmods, string? game) {
    string install;
    try {
      install = GameInstall.Resolve(game);
    } catch (DirectoryNotFoundException) {
      return TextureRoots.Build(game, exmods, null);
    }
    if (!HasTextures(install) && Path.GetDirectoryName(install) is { } parent)
      foreach (string sibling in Directory.GetDirectories(parent).Order())
        if (HasTextures(sibling)) {
          install = sibling;
          break;
        }
    return TextureRoots.From(install, exmods);
  }

  private static bool HasTextures(string install) =>
    Directory.Exists(Path.Combine(install, "assets", "survival", "textures"));

  /// <summary>Names the checkout and the roots its texture values resolve against.</summary>
  /// <param name="exmods">The checkout that holds <c>mods/</c>.</param>
  /// <param name="roots">Where <c>game:</c> and mod domain textures are found.</param>
  /// <param name="game">The game install the blocktype index reads vanilla blocktypes and shapes from; null finds the
  /// workspace's.</param>
  public MeshSource(string exmods, TextureRoots roots, string? game) {
    this.exmods = exmods;
    this.roots = roots;
    index = new Lazy<BlockIndex>(() => BlockIndex.Build([exmods], game));
  }

  /// <summary>The quads of the elements drawn at a stage, as the mesh of the sheet's <see cref="Sheet.Frame"/> variant
  /// (the north variant, else the first, when the sheet names none) with its rotation turned about the principal
  /// cell's centre. Points are in blocks from the principal cell's minimum corner, the frame the boxes use;
  /// uv is in fractions of the shape's texture size (16 when it names none), the face rotation in degrees.</summary>
  /// <param name="sheet">The block's sheet; its golden names the blocktype and <c>drawn</c> the patterns per stage.</param>
  /// <param name="stage">A stage of <c>sheet.Drawn</c>.</param>
  /// <param name="states">The states the panel set; null or empty draws every element of the stage. A control that
  /// is a <see cref="ControlForm"/> set Shown draws its own elements in place of the other forms' of its place, from
  /// the stage that draws the plain form. Any other control set Shown or Hidden changes nothing. A control set Open draws
  /// in the last frame of its open clip: the clip of a blocktype clip action whose state is the control's id, its id
  /// followed by <c>open</c>, or <c>open</c> when the block has one door control; else a clip named <c>&lt;id&gt;open</c> or
  /// <c>&lt;id&gt;-open</c>; else <c>open</c> when the block has one door control; else the one clip named to end in
  /// <c>open</c> that moves an element of the control. One with none of these draws as Shown
  /// and is listed in <c>noOpenPose</c>.</param>
  /// <param name="controls">The block's controls; their door kinds pick the open clips, their parts the forms. Null finds no lone door
  /// and no form.</param>
  /// <param name="fitted">The refit choice by slot, as <see cref="Sheet.Fit"/> takes it: at the finished stage the
  /// chosen parts are drawn, at every stage the other parts of a named slot are left out. Null or empty draws the
  /// stage's patterns as they are.</param>
  /// <param name="built">The refits on the machine, whose stages add and take off elements; null for none.</param>
  /// <returns><c>{stage, variant, noOpenPose: [id], quads: [{path, face, points[4][3], normal[3], uv[4], rotation, texture}]}</c>,
  /// <c>variant</c> the full code drawn. A quad's
  /// <c>texture</c> is the value its key resolves to, the key itself when the block and the shape assign none; the
  /// value is what the tex route takes.</returns>
  /// <exception cref="BoxOpException">The stage is outside the sheet, the sheet's frame is no variant of its golden,
  /// the block names no shape file, or <paramref name="fitted"/> names a slot or choice the sheet has not.</exception>
  public JObject Mesh(
    Sheet sheet,
    int stage,
    IReadOnlyDictionary<string, ControlState>? states = null,
    IReadOnlyCollection<ControlInfo>? controls = null,
    IReadOnlyDictionary<string, string>? fitted = null,
    Built? built = null
  ) {
    if (stage < 0 || stage >= sheet.Drawn.Count)
      throw new BoxOpException(
        $"stage {stage} is outside 0..{sheet.Drawn.Count - 1}"
      );
    BlockIndex idx = index.Value;
    IReadOnlyList<Variant> family = idx.VariantsOf(
      Path.Combine(exmods, sheet.Golden)
    );
    Variant variant = sheet.Frame is { } frame
      ? family.FirstOrDefault(v => v.Code == frame)
        ?? throw new BoxOpException($"{sheet.Golden} holds no variant {frame}")
      : BlockIndex.Facing(family, "north")
        ?? family.FirstOrDefault()
        ?? throw new BoxOpException($"{sheet.Golden} holds no blocktype");
    ResolvedBlock block = idx.ResolveVariant(variant);
    string file =
      block.ShapePath
      ?? throw new BoxOpException($"{variant.Code} names no shape file");
    (string[] add, string[] drop, string[] keep) = sheet.Fit(fitted);
    string[] staged = [.. sheet.Drawn[stage].Select(p => (string)p!)];
    (string[] formAdd, string[] formDrop, string[] formKeep) = ControlForm.Fit(
      controls ?? [],
      states,
      staged
    );
    (string[] onAdd, string[] onDrop) = built?.Drawn() ?? ([], []);
    string[] patterns =
    [
      .. staged,
      .. stage == sheet.FinishedStage ? add : [],
      .. formAdd,
      .. onAdd,
    ];
    LoadedShape shape = ShapeFile.Load(file, patterns);
    JObject raw = JObject.Parse(File.ReadAllText(file));
    double uw = (double?)raw["textureWidth"] ?? 16,
      uh = (double?)raw["textureHeight"] ?? 16;

    Mat4d model =
      Mat4d.Translate(8, 8, 8)
      * Mat4d.RotateByXyz(block.RotateX, block.RotateY, block.RotateZ)
      * Mat4d.Translate(-8, -8, -8);
    string[] open =
    [
      .. (states ?? new Dictionary<string, ControlState>())
        .Where(p => p.Value == ControlState.Open)
        .Select(p => p.Key),
    ];
    var poses = new Dictionary<string, Pose>();
    var noPose = new List<string>();
    foreach (string id in open) {
      if (OpenClip(id, controls ?? [], variant.Raw, shape) is { } clip)
        foreach (
          var (name, pose) in Poses.PoseAt(
            shape,
            clip.Code ?? clip.Name!,
            clip.QuantityFrames - 1
          )
        )
          poses[name] = pose;
      else
        noPose.Add(id);
    }
    Dictionary<string, Mat4d> world = Renderer.WorldMatricesD(
      shape,
      poses,
      model
    );
    var quads = new JArray();
    foreach (Node leaf in shape.Leaves()) {
      if (RefitSlot.Under(leaf.Path, onDrop))
        continue;
      if (RefitSlot.Under(leaf.Path, drop) && !RefitSlot.Under(leaf.Path, keep))
        continue;
      if (
        RefitSlot.Under(leaf.Path, formDrop)
        && !RefitSlot.Under(leaf.Path, formKeep)
      )
        continue;
      foreach (Renderer.QuadD q in Renderer.FaceQuadsD(leaf, world[leaf.Path]))
        quads.Add(
          new JObject {
            ["path"] = q.Path,
            ["face"] = q.Face,
            ["points"] = new JArray(
              q.Points.Select(p => Triple(p.X / 16, p.Y / 16, p.Z / 16))
            ),
            ["normal"] = Triple(q.Normal.X, q.Normal.Y, q.Normal.Z),
            ["uv"] = new JArray(
              Round(q.Uv[0] / uw),
              Round(q.Uv[1] / uh),
              Round(q.Uv[2] / uw),
              Round(q.Uv[3] / uh)
            ),
            ["rotation"] = q.Rotation,
            ["texture"] = TextureValue(q.Texture, block, shape),
          }
        );
    }
    return new JObject {
      ["stage"] = stage,
      ["variant"] = variant.Code,
      ["noOpenPose"] = new JArray(noPose),
      ["quads"] = quads,
    };
  }

  /// <summary>The bounds of each drawn element at a stage, from the quads of <see cref="Mesh"/> with no state set.</summary>
  /// <param name="sheet">The block's sheet.</param>
  /// <param name="stage">A stage of <c>sheet.Drawn</c>.</param>
  /// <param name="controls">The block's controls.</param>
  /// <exception cref="BoxOpException">As <see cref="Mesh"/>.</exception>
  public IReadOnlyList<DrawnPiece> Drawn(
    Sheet sheet,
    int stage,
    IReadOnlyCollection<ControlInfo>? controls = null
  ) {
    var bounds = new Dictionary<string, double[]>();
    foreach (JToken q in (JArray)Mesh(sheet, stage, null, controls)["quads"]!) {
      string path = (string)q["path"]!;
      if (!bounds.TryGetValue(path, out double[]? b))
        bounds[path] = b = [
          .. Enumerable.Repeat(double.MaxValue, 3),
          .. Enumerable.Repeat(double.MinValue, 3),
        ];
      foreach (JToken p in (JArray)q["points"]!)
        for (int a = 0; a < 3; a++) {
          double v = (double)p[a]! * 16;
          b[a] = Math.Min(b[a], v);
          b[a + 3] = Math.Max(b[a + 3], v);
        }
    }
    return [.. bounds.Select(p => new DrawnPiece(p.Key, p.Value))];
  }

  private static Animation? OpenClip(
    string id,
    IReadOnlyCollection<ControlInfo> controls,
    JObject blocktype,
    LoadedShape shape
  ) {
    bool lone = controls.Count(c => c.Kind == "door") == 1;
    Animation? Find(string? name) =>
      name == null
        ? null
        : shape.Animations.FirstOrDefault(a =>
          string.Equals(a.Code, name, StringComparison.OrdinalIgnoreCase)
          || string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)
        );
    bool Names(string? state) =>
      state != null
      && (
        state.Equals(id, StringComparison.OrdinalIgnoreCase)
        || state.Equals(id + "open", StringComparison.OrdinalIgnoreCase)
        || (lone && state.Equals("open", StringComparison.OrdinalIgnoreCase))
      );
    JToken[] actions =
    [
      .. (blocktype["attributes"]?["clipActions"] as JArray ?? [])
        .Where(a => Names((string?)a["state"]))
        .OrderByDescending(a => (double?)a["when"] ?? 0),
    ];
    foreach (JToken action in actions)
      if (Find((string?)action["clip"]) is { } byAction)
        return byAction;
    return Find(id + "open")
      ?? Find(id + "-open")
      ?? (lone ? Find("open") : null)
      ?? Moving(controls.FirstOrDefault(c => c.Id == id), shape);
  }

  // The one clip named to end in "open" that turns the control's own elements; null when none or several do.
  private static Animation? Moving(ControlInfo? control, LoadedShape shape) {
    HashSet<string> own =
    [
      .. (control?.Elements ?? []).Select(e => e[(e.LastIndexOf('/') + 1)..]),
    ];
    Animation[] found =
    [
      .. shape.Animations.Where(a =>
        (a.Code ?? a.Name)?.EndsWith("open", StringComparison.OrdinalIgnoreCase)
          == true
        && (a.KeyFrames ?? []).Any(k =>
          k.Elements?.Keys.Any(own.Contains) == true
        )
      ),
    ];
    return found.Length == 1 ? found[0] : null;
  }

  /// <summary>The PNG a texture value of <see cref="Mesh"/> names.</summary>
  /// <param name="key">A <c>domain:path</c> or bare texture value.</param>
  /// <returns>The file, null when the value is absolute, climbs out of a texture folder or names no PNG.</returns>
  public string? TexturePath(string key) {
    if (
      key.Length == 0
      || key.StartsWith('/')
      || key.Contains("..")
      || key.Contains('\\')
      || (key.Length > 1 && key[1] == ':')
    )
      return null;
    return Textures.Resolve(key, null, roots)
      ?? index.Value.ResolveTexture(key);
  }

  private static string TextureValue(
    string key,
    ResolvedBlock block,
    LoadedShape shape
  ) =>
    block.Textures.TryGetValue(key, out TextureRef? mine) && !mine.Unassigned
      ? mine.Base
    : shape.Textures.TryGetValue(key, out string? own) ? own
    : key;

  private static JArray Triple(double x, double y, double z) =>
    [Round(x), Round(y), Round(z)];

  private static double Round(double v) => Math.Round(v, 5);
}
