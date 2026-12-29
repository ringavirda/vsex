using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The shank ladle's metal surface: its height by fill, its pose through the pour clip, and the
/// daubing's look by wet state, each read against the drawing the shapes carry.
/// </summary>
public class ShankLadleSurfaceTests {
  private static JObject Shape(string construction) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "molten",
          $"shankladle-{construction}.json"
        )
      )
    );

  private static JObject Find(JArray elements, params string[] path) {
    JObject found = null!;
    foreach (string name in path) {
      found = (JObject)elements.Single(e => (string)e["name"]! == name);
      elements = (JArray)(found["children"] ?? new JArray());
    }
    return found;
  }

  private static float[] Floats(JToken token) =>
    token.Select(v => (float)v).ToArray();

  private static float[] Apply(float[] m, float x, float y, float z) =>
    [
      m[0] * x + m[4] * y + m[8] * z + m[12],
      m[1] * x + m[5] * y + m[9] * z + m[13],
      m[2] * x + m[6] * y + m[10] * z + m[14],
    ];

  #region Height by fill

  // Fails when the level ignores the units (the surface fixed at full).
  [Theory]
  [InlineData("riveted", 0, 0.90f)]
  [InlineData("riveted", 100, 2.05f)]
  [InlineData("riveted", 300, 4.20f)]
  [InlineData("riveted", 450, 5.71f)]
  [InlineData("riveted", 600, 7.155f)]
  [InlineData("cast", 0, 1.40f)]
  [InlineData("cast", 300, 4.70f)]
  [InlineData("cast", 600, 7.655f)]
  public void The_surface_stands_at_the_drawn_level_for_its_units(
    string construction,
    int units,
    float level
  ) {
    Assert.Equal(
      level,
      ShankLadleSurface.Level(units, 600, construction),
      0.001f
    );
  }

  // Fails when units are not scaled to the capacity or not clamped to it.
  [Fact]
  public void The_level_follows_the_share_of_capacity_and_clamps() {
    Assert.Equal(
      ShankLadleSurface.Level(300, 600, "riveted"),
      ShankLadleSurface.Level(350, 700, "riveted"),
      0.001f
    );
    Assert.Equal(
      ShankLadleSurface.Level(600, 600, "riveted"),
      ShankLadleSurface.Level(900, 600, "riveted"),
      0.001f
    );
    Assert.Equal(
      ShankLadleSurface.Level(0, 600, "riveted"),
      ShankLadleSurface.Level(-5, 600, "riveted"),
      0.001f
    );
  }

  // Fails when the rest level or the cast lift drifts from the drawn Metal group and surface disc.
  [Theory]
  [InlineData("riveted")]
  [InlineData("cast")]
  public void The_rest_level_is_the_top_of_the_drawn_surface_disc(
    string construction
  ) {
    JArray elements = (JArray)Shape(construction)["elements"]!;
    JObject metal = Find(elements, "Ladle", "Bowl", "Metal");
    JObject tilt = Find(elements, "Ladle", "Bowl", "Metal", "MetalTilt");
    JObject disc = Find(
      elements,
      "Ladle",
      "Bowl",
      "Metal",
      "MetalTilt",
      "MetalSurface"
    );
    float top =
      Floats(metal["from"]!)[1]
      + Floats(tilt["from"]!)[1]
      + Floats(disc["to"]!)[1];

    Assert.Equal(top, ShankLadleSurface.RestLevel(construction), 0.001f);
    Assert.Equal(
      0f,
      ShankLadleSurface.FillOffset(600, 600, construction),
      0.001f
    );
  }

  // Fails when the fill offset is not the drop from the drawn rest level.
  [Fact]
  public void An_empty_ladle_lowers_the_surface_under_the_daubed_floor() {
    float offset = ShankLadleSurface.FillOffset(0, 600, "riveted");

    Assert.Equal(0.90f - 7.155f, offset, 0.001f);
    Assert.InRange(offset, -6.3f, 0f);
  }

  #endregion

  #region Width by fill

  private sealed record Box(
    string Path,
    Vector3 From,
    Vector3 To,
    Matrix4x4 World
  );

  private static readonly string[] ShellGroups =
  [
    "/Shell/",
    "/Band/",
    "/FootRing/",
    "/BowlBottom/",
    "/Socket/",
  ];

  private static List<Box> Boxes(string construction) {
    var boxes = new List<Box>();
    void Walk(
      JArray elements,
      string path,
      Matrix4x4 parent,
      Vector3 parentFrom
    ) {
      foreach (JObject e in elements) {
        float[] origin = Floats(e["rotationOrigin"] ?? new JArray(0, 0, 0));
        var o = new Vector3(origin[0], origin[1], origin[2]);
        float Rot(string k) => (float)(e[k] ?? 0) * MathF.PI / 180f;
        Matrix4x4 local =
          Matrix4x4.CreateTranslation(-o)
          * Matrix4x4.CreateRotationX(Rot("rotationX"))
          * Matrix4x4.CreateRotationY(Rot("rotationY"))
          * Matrix4x4.CreateRotationZ(Rot("rotationZ"))
          * Matrix4x4.CreateTranslation(o + parentFrom);
        Matrix4x4 world = local * parent;
        float[] f = Floats(e["from"]!);
        float[] t = Floats(e["to"]!);
        var from = new Vector3(f[0], f[1], f[2]);
        string name = path + "/" + (string)e["name"]!;
        boxes.Add(new Box(name, from, new Vector3(t[0], t[1], t[2]), world));
        Walk((JArray)(e["children"] ?? new JArray()), name, world, from);
      }
    }
    Walk(
      (JArray)Shape(construction)["elements"]!,
      "",
      Matrix4x4.Identity,
      Vector3.Zero
    );
    return boxes;
  }

  private static IEnumerable<Vector3> Corners(Box b) {
    foreach (float x in new[] { b.From.X, b.To.X })
      foreach (float y in new[] { b.From.Y, b.To.Y })
        foreach (float z in new[] { b.From.Z, b.To.Z })
          yield return Vector3.Transform(new Vector3(x, y, z), b.World);
  }

  private static bool Contains(Box b, Vector3 p) {
    Matrix4x4.Invert(b.World, out Matrix4x4 inverse);
    Vector3 q = Vector3.Transform(p, inverse);
    const float e = 1e-4f;
    return q.X >= b.From.X - e
      && q.X <= b.To.X + e
      && q.Y >= b.From.Y - e
      && q.Y <= b.To.Y + e
      && q.Z >= b.From.Z - e
      && q.Z <= b.To.Z + e;
  }

  // Outermost distance from the bowl's axis the shell reaches on the ray through (x, z) at height y.
  private static float ShellReach(List<Box> shell, float x, float y, float z) {
    float ax = 8f;
    float az = 7f;
    float angle = MathF.Atan2(z - az, x - ax);
    float reach = 0f;
    for (float r = 0f; r < 10f; r += 0.01f) {
      var p = new Vector3(
        ax + r * MathF.Cos(angle),
        y,
        az + r * MathF.Sin(angle)
      );
      if (shell.Any(b => Contains(b, p)))
        reach = r;
    }
    return reach;
  }

  // Fails when the disc is not narrowed to the daubed bowl: its corners stand outside the shell.
  [Theory]
  [InlineData("riveted", 0)]
  [InlineData("riveted", 25)]
  [InlineData("cast", 0)]
  [InlineData("cast", 25)]
  public void The_disc_stays_inside_the_shell_at_every_fill(
    string construction,
    int slagUnits
  ) {
    List<Box> boxes = Boxes(construction);
    var shell = boxes
      .Where(b => ShellGroups.Any(g => b.Path.Contains(g)))
      .ToList();
    var disc = boxes.Where(b => b.Path.Contains("/MetalSurface/")).ToList();
    Assert.NotEmpty(shell);
    Assert.NotEmpty(disc);

    for (int metal = 0; metal + slagUnits <= 600; metal += 25) {
      int held = metal + slagUnits;
      float[] m = ShankLadleSurface.SurfaceMatrix(held, 600, construction, 0);
      foreach (Box b in disc)
        foreach (Vector3 c in Corners(b)) {
          float[] at = Apply(m, c.X / 16f, c.Y / 16f, c.Z / 16f);
          float x = at[0] * 16f;
          float y = at[1] * 16f;
          float z = at[2] * 16f;
          float radius = MathF.Sqrt((x - 8f) * (x - 8f) + (z - 7f) * (z - 7f));
          Assert.True(
            radius <= ShellReach(shell, x, y, z) + 0.01f,
            $"{construction} {held} u: corner at {radius:F3}, y {y:F2}, outside"
          );
        }
    }
  }

  // Fails when the scale is dropped from the full ladle's pose or applied to it.
  [Theory]
  [InlineData("riveted")]
  [InlineData("cast")]
  public void The_full_disc_is_unscaled_and_the_scale_falls_with_the_level(
    string construction
  ) {
    Assert.Equal(1f, ShankLadleSurface.SurfaceScale(600, 600, construction), 4);
    Assert.True(
      ShankLadleSurface.SurfaceScale(75, 600, construction)
        < ShankLadleSurface.SurfaceScale(300, 600, construction)
    );
    Assert.Equal(
      ShankLadleSurface.SurfaceMatrix(600, 600, construction, 0),
      ShankLadleSurface.CoverMatrix(600, 600, construction, 0)
    );
  }

  // Fails when the cover beds take the disc's scale.
  [Fact]
  public void The_cover_pose_keeps_the_full_width() {
    float[] cover = ShankLadleSurface.CoverMatrix(75, 600, "riveted", 0);
    Assert.Equal(1f, cover[0], 4);
    Assert.Equal(1f, cover[10], 4);
  }

  #endregion

  #region Pour pose

  // Fails when the pour roll or its pivot leave the drawn clip: the keyframe, the Ladle origin and the tilt's counter-turn.
  [Theory]
  [InlineData("riveted")]
  [InlineData("cast")]
  public void The_pour_pose_is_the_drawn_pour_clip(string construction) {
    JObject shape = Shape(construction);
    JObject pour = (JObject)
      ((JArray)shape["animations"]!).Single(a => (string)a["code"]! == "pour");
    JObject last = (JObject)
      ((JArray)pour["keyframes"]!).Single(k => (int)k["frame"]! == 19);
    JObject ladle = Find((JArray)shape["elements"]!, "Ladle");

    Assert.Equal(
      (float)last["elements"]!["Ladle"]!["rotationZ"]!,
      ShankLadleSurface.PourRollDegrees
    );
    Assert.Equal(
      -ShankLadleSurface.PourRollDegrees,
      (float)last["elements"]!["MetalTilt"]!["rotationZ"]!
    );
    float[] pivot = Floats(ladle["from"]!);
    float[] body = Apply(
      ShankLadleSurface.BodyMatrix(construction, 19),
      pivot[0] / 16f,
      pivot[1] / 16f,
      pivot[2] / 16f
    );
    Assert.Equal(pivot[0] / 16f, body[0], 4);
    Assert.Equal(pivot[1] / 16f, body[1], 4);
  }

  // Fails when the body ignores the frame or the roll turns the other way: the lip must lower.
  [Fact]
  public void The_pour_lowers_the_lip_side_more_with_each_frame() {
    float last = float.MaxValue;
    foreach (int frame in ShankLadleSurface.PourFrames) {
      float lipY = Apply(
        ShankLadleSurface.BodyMatrix("riveted", frame),
        14f / 16f,
        8f / 16f,
        7f / 16f
      )[1];
      Assert.True(lipY <= last, $"frame {frame}");
      last = lipY;
    }
    Assert.True(last < 8f / 16f - 0.1f);
  }

  // Fails when the tilt's counter-turn is dropped: the surface then rolls with the ladle.
  [Theory]
  [InlineData(0)]
  [InlineData(10)]
  [InlineData(19)]
  public void The_surface_stays_level_through_the_pour(int frame) {
    float[] m = ShankLadleSurface.SurfaceMatrix(300, 600, "riveted", frame);
    float lip = Apply(m, 11.7f / 16f, 7.1f / 16f, 7f / 16f)[1];
    float far = Apply(m, 4.3f / 16f, 7.1f / 16f, 7f / 16f)[1];

    Assert.Equal(lip, far, 4);
  }

  // Fails when the surface is not raised to its level at rest.
  [Fact]
  public void The_surface_at_rest_stands_at_its_level() {
    float[] m = ShankLadleSurface.SurfaceMatrix(300, 600, "riveted", 0);

    Assert.Equal(4.20f / 16f, Apply(m, 8f / 16f, 7.155f / 16f, 7f / 16f)[1], 4);
  }

  // Fails when the frame is not held at the clip's last or not stepped down to a posed frame.
  [Theory]
  [InlineData(0f, 0)]
  [InlineData(0.1f, 0)]
  [InlineData(0.2f, 5)]
  [InlineData(0.5f, 15)]
  [InlineData(0.66f, 19)]
  [InlineData(30f, 19)]
  public void The_pour_frame_follows_the_lead_and_holds(
    float seconds,
    int frame
  ) {
    Assert.Equal(frame, ShankLadleSurface.PourFrame(seconds));
  }

  #endregion

  #region Look by wet state

  // Fails when the dried override is gone or also covers the wet variants.
  [Theory]
  [InlineData("riveted", "wet", "game:block/clay/fireclay")]
  [InlineData("riveted", "dried", "game:block/clay/hardened/fire1")]
  [InlineData("cast", "wet", "game:block/clay/fireclay")]
  [InlineData("cast", "dried", "game:block/clay/hardened/fire1")]
  public void The_daubing_looks_wet_or_dried_by_its_state(
    string construction,
    string daub,
    string texture
  ) {
    JObject def = BlockShankLadle.Definitions("iiex").Single().ToJson();
    string code = $"molten-shankladle-{construction}-{daub}-n";
    JObject overrides = (JObject)def["texturesByType"]!;
    string? pattern = overrides
      .Properties()
      .Select(p => p.Name)
      .FirstOrDefault(p => WildcardUtil.Match(p, code));

    string actual =
      pattern == null
        ? (string)Shape(construction)["textures"]!["daub"]!
        : (string)overrides[pattern]!["daub"]!["base"]!;

    Assert.Equal(texture, actual);
  }

  #endregion

  // Fails under: the molten surface baked as a metal piece.
  [Fact]
  public void A_hot_surface_asks_the_atlas_for_the_surface_bake() {
    var capi = Substitute.For<ICoreClientAPI>();
    capi.BlockTextureAtlas.GetOrInsertTexture(
        Arg.Any<CompositeTexture>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      )
      .Returns(call => {
        call[2] = new TextureAtlasPosition();
        return true;
      });
    BlockShankLadle ladle = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:shankladle-fireclay",
      901
    );
    ReflectionHelpers.SetField(ladle, "_baseMesh", new MeshData(4, 6));
    var metal = new ItemStack(
      new Item {
        Code = new AssetLocation("game:ingot-iron"),
        Textures = new Dictionary<string, CompositeTexture> {
          ["all"] = new(new AssetLocation("game:iron")),
        },
      }
    );

    ReflectionHelpers.Invoke(
      ladle,
      "GenMeshWithContent",
      capi,
      metal,
      1,
      0,
      8,
      null
    );

    AssetLocation asked = Assert.Single(
      capi.BlockTextureAtlas.ReceivedCalls()
        .Select(call => call.GetArguments()[0])
        .OfType<AssetLocation>()
    );
    Assert.Equal("exlib:heat/game/iron-8", asked.ToString());
  }
}
