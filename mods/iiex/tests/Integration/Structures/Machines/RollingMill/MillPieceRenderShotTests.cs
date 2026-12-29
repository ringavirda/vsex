using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The piece in the rolling mill's rolls, composed into the mill's own shape so <c>exmod render</c> can draw it
/// offline: a real pass is run to mid-pass and each segment is placed by <see cref="MillPieceLayout.Place"/>, the code the
/// renderer draws with.</summary>
public class MillPieceRenderShotTests {
  private static string OutDir =>
    Environment.GetEnvironmentVariable("EXMOD_MILLPIECE_OUT")
    ?? Path.Combine(AppContext.BaseDirectory, "millpiece-renders");

  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockPos Pos
  ) Mill() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockRollingMill(),
      "iiex:forming-rollingmill-n",
      1,
      ("type", "rollingmill"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");
    var pos = new BlockPos(0, 0, 0);
    var mill = new BlockEntityRollingMill();
    world.Place(pos, block, mill);
    world.Attach(mill);
    world.AddNode(pos, "mpshaft");
    ReflectionHelpers.SetProperty(mill, "NetworkSystem", world.Networks);
    return (world, mill, pos);
  }

  private static bool ClickFeed(
    TestWorld world,
    BlockEntityRollingMill mill,
    TestPlayer player
  ) {
    var block = (BlockRollingMill)mill.Block;
    var sel = new BlockSelection {
      Position = mill.Pos.Copy(),
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
      SelectionBoxId =
        mill.FeedSide == "north"
          ? BlockRollingMill.DeckNorthControl
          : BlockRollingMill.DeckSouthControl,
    };
    return ((IFillerInteractionTarget)block).OnFillerInteractStart(
      world.World,
      player.Player,
      sel,
      mill.InputDeck
    );
  }

  internal static JObject LoadShape(string code) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          code[(code.IndexOf(':') + 1)..] + ".json"
        )
      )
    );

  internal static JObject? FindElement(JArray elements, string name) {
    foreach (JObject element in elements.OfType<JObject>()) {
      if ((string?)element["name"] == name)
        return element;
      if (
        element["children"] is JArray children
        && FindElement(children, name) is { } found
      )
        return found;
    }
    return null;
  }

  internal static IEnumerable<JObject> Descendants(JObject element) {
    yield return element;
    if (element["children"] is JArray children)
      foreach (JObject child in children.OfType<JObject>())
        foreach (JObject below in Descendants(child))
          yield return below;
  }

  internal static double[] Vec(JToken? token, double fallback) =>
    token is JArray a
      ? [(double)a[0], (double)a[1], (double)a[2]]
      : [fallback, fallback, fallback];

  internal static double[] Scale(JObject e) =>
    [
      (double?)e["scaleX"] ?? 1d,
      (double?)e["scaleY"] ?? 1d,
      (double?)e["scaleZ"] ?? 1d,
    ];

  // The element's own matrix as the game builds it: T(origin) . S . T(from - origin).
  internal static double[] Through(JObject e, double[] p) {
    double[] from = Vec(e["from"], 0d);
    double[] origin = Vec(e["rotationOrigin"], 0d);
    double[] scale = Scale(e);
    return
    [
      .. Enumerable
        .Range(0, 3)
        .Select(i => origin[i] + scale[i] * (p[i] + from[i] - origin[i])),
    ];
  }

  // The corners of every element with volume under <e>, in the shape's frame.
  internal static IEnumerable<double[]> Corners(
    JObject e,
    System.Func<double[], double[]> outer
  ) {
    System.Func<double[], double[]> self = p => outer(Through(e, p));
    double[] from = Vec(e["from"], 0d);
    double[] to = Vec(e["to"], 0d);
    double[] size = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
    if (size.Any(s => s > 0d))
      foreach (int mask in Enumerable.Range(0, 8))
        yield return self([
          (mask & 1) == 0 ? 0d : size[0],
          (mask & 2) == 0 ? 0d : size[1],
          (mask & 4) == 0 ? 0d : size[2],
        ]);
    if (e["children"] is JArray children)
      foreach (JObject child in children.OfType<JObject>())
        foreach (double[] corner in Corners(child, self))
          yield return corner;
  }

  internal static (double[] Min, double[] Max) Bounds(JObject wrapper) {
    List<double[]> corners = [.. Corners(wrapper, p => p)];
    return (
      [.. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]))],
      [.. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]))]
    );
  }

  private static IEnumerable<string> LeafPaths(JObject e, string prefix) {
    string path = prefix + (string)e["name"]!;
    if (e["children"] is not JArray { Count: > 0 } children) {
      yield return path;
      yield break;
    }
    foreach (JObject child in children.OfType<JObject>())
      foreach (string leaf in LeafPaths(child, path + "/"))
        yield return leaf;
  }

  // The subtree ItemStockPiece.MeshFor draws for the piece, copied out of the form's shape file.
  internal static JObject MeshElements(WorkPiece piece, out JObject shape) {
    ProcessRoute? route = ProcessRouteRegistry.Shared.Route(piece.Form.Name);
    if (StockMesh.ElementFor(route, piece) is { } drawn) {
      shape = LoadShape(route!.Shape!);
      return (JObject)
        FindElement((JArray)shape["elements"]!, drawn)!.DeepClone();
    }

    shape = LoadShape(piece.Form.Shape!);
    JObject baseElement = (JObject)
      FindElement((JArray)shape["elements"]!, piece.Form.BaseElement!)!
        .DeepClone();
    Vec3f scale = StockMesh.ScaleOf(piece);
    return new JObject {
      ["name"] = "Scale",
      ["from"] = new JArray(0, 0, 0),
      ["to"] = new JArray(0, 0, 0),
      ["rotationOrigin"] = new JArray(8, 0, 8),
      ["scaleX"] = scale.X,
      ["scaleY"] = scale.Y,
      ["scaleZ"] = scale.Z,
      ["faces"] = new JObject(),
      ["children"] = new JArray(baseElement),
    };
  }

  private static JObject Wrapper(
    string name,
    PiecePlacement at,
    JObject mesh
  ) =>
    new() {
      ["name"] = name,
      ["from"] = new JArray(at.X - 8f, at.Y, at.Z - 8f),
      ["to"] = new JArray(at.X - 8f, at.Y, at.Z - 8f),
      ["rotationOrigin"] = new JArray(at.X, at.Y, at.Z),
      ["scaleZ"] = at.StretchZ,
      ["faces"] = new JObject(),
      ["children"] = new JArray(mesh),
    };

  internal static void MergeTextures(JObject into, JObject from) {
    Assert.Equal((int)into["textureWidth"]!, (int)from["textureWidth"]!);
    Assert.Equal((int)into["textureHeight"]!, (int)from["textureHeight"]!);
    var textures = (JObject)into["textures"]!;
    foreach (JProperty key in ((JObject)from["textures"]!).Properties())
      if (textures[key.Name] is { } existing)
        Assert.Equal((string?)existing, (string?)key.Value);
      else
        textures[key.Name] = key.Value;
  }

  private static void AssertNoRotation(JObject mesh) {
    foreach (JObject e in Descendants(mesh))
      foreach (string axis in new[] { "rotationX", "rotationY", "rotationZ" })
        Assert.True(
          ((double?)e[axis] ?? 0d) == 0d,
          $"{(string?)e["name"]} carries {axis}"
        );
  }

  // Fails when Place returns a stretch of 1: the entry's far end then misses the roll line.
  [Fact]
  public void MidPassShot_PlacesBothSegmentsAgainstTheRollLine() {
    var (world, mill, _) = Mill();

    var setItem = world.RegisterItem("iiex:rollset-grooved");
    ExItemDef def = RollSetItemDefinitions.Definitions("iiex").Single();
    setItem.Attributes = new JsonObject(
      ((JObject)def.ToJson()["attributesByType"]!)["*-grooved"]!
    );
    Assert.True(mill.TryFitRollSet(new ItemStack(setItem), out _));

    var stack = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
    WorkPiece.Fresh(Stock.Bloom).ToStack(stack);
    stack.Collectible.SetTemperature(world.World, stack, 1100f);
    var player = TestPlayer.Create(world);
    player.GameMode = EnumGameMode.Creative;
    player.Hold(stack);
    Assert.True(ClickFeed(world, mill, player));
    Assert.True(mill.IsRolling);

    const float speed = 2f;
    float radius = mill.RollSet!.RollRadius;
    Assert.False(
      mill.AdvancePass(mill.PassLength / 2f / (speed * radius), speed)
    );
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    var (_, client, _) = Mill();
    client.FromTreeAttributes(tree, world.World);

    MillPieceDraw draw = Assert.IsType<MillPieceDraw>(client.PieceDraw);
    var (entrySpan, exitSpan) = MillPieceLayout.Spans(
      MillPieceLayout.Segments(draw.Remaining, draw.Length, draw.Entry.Length),
      draw.FeedFar
    );
    Assert.True(entrySpan.Length > 0.5f);
    Assert.True(exitSpan.Length > 0.5f);

    PiecePlacement entryAt = MillPieceLayout
      .Place(entrySpan, draw.Entry.Length, draw.GrooveX, draw.BedY)
      .GetValueOrDefault();
    PiecePlacement exitAt = MillPieceLayout
      .Place(exitSpan, draw.Exit.Length, draw.GrooveX, draw.BedY)
      .GetValueOrDefault();
    Assert.NotEqual(default, entryAt);
    Assert.NotEqual(default, exitAt);

    JObject entryMesh = MeshElements(draw.Entry, out JObject entryShape);
    JObject exitMesh = MeshElements(draw.Exit, out JObject exitShape);
    AssertNoRotation(entryMesh);
    AssertNoRotation(exitMesh);
    JObject entry = Wrapper("MillPieceEntry", entryAt, entryMesh);
    JObject exit = Wrapper("MillPieceExit", exitAt, exitMesh);

    JObject shape = LoadShape("iiex:forming/rollingmill");
    ((JArray)shape["elements"]!).Add(entry);
    ((JArray)shape["elements"]!).Add(exit);
    MergeTextures(shape, entryShape);
    MergeTextures(shape, exitShape);

    var (entryMin, entryMax) = Bounds(entry);
    var (exitMin, exitMax) = Bounds(exit);
    Assert.Equal(draw.BedY, entryMin[1], 0.01);
    Assert.Equal(draw.BedY, exitMin[1], 0.01);
    Assert.Equal(draw.GrooveX, (entryMin[0] + entryMax[0]) / 2d, 0.01);
    Assert.Equal(draw.GrooveX, (exitMin[0] + exitMax[0]) / 2d, 0.01);
    Assert.False(draw.FeedFar);
    Assert.Equal(MillPieceLayout.RollLineZ, entryMax[2], 0.01);
    Assert.Equal(MillPieceLayout.RollLineZ, exitMin[2], 0.01);
    Assert.True(entryMin[2] < MillPieceLayout.RollLineZ);
    Assert.True(exitMax[2] > MillPieceLayout.RollLineZ);

    string family = mill.RollSet.Family;
    string[] stand = UndrawnLips.Shown(
      mill.Block,
      world.World,
      RollingMillLayout.ElementsFor(family)
    )!;
    string gapClip = MillPose.GapClip(
      RollingMillLayout.DrawGap(family, mill.RollGap, raised: false)
    );
    string[] leaves = [.. LeafPaths(entry, ""), .. LeafPaths(exit, "")];

    Directory.CreateDirectory(OutDir);
    string json = shape.ToString(Newtonsoft.Json.Formatting.Indented);
    File.WriteAllText(Path.Combine(OutDir, "millpiece-midpass.json"), json);
    File.WriteAllText(
      Path.Combine(OutDir, "millpiece-midpass-outlined.json"),
      json
    );
    File.WriteAllLines(
      Path.Combine(OutDir, "millpiece-midpass.args"),
      [
        string.Join(',', stand) + ",MillPieceEntry/*,MillPieceExit/*",
        gapClip,
        string.Join(' ', leaves),
      ]
    );
  }

  // The mill's shape with the piece placed at the draw's segments, and each cycle key carrying the gap clip's pose so one
  // clip frame shows the rolls turned and the top roll lowered to the piece.
  private static JObject Composed(MillPieceDraw draw, string gapClip) {
    var (entrySpan, exitSpan) = MillPieceLayout.Spans(
      MillPieceLayout.Segments(draw.Remaining, draw.Length, draw.Entry.Length),
      draw.FeedFar
    );
    JObject entryMesh = MeshElements(draw.Entry, out JObject entryShape);
    JObject exitMesh = MeshElements(draw.Exit, out JObject exitShape);
    AssertNoRotation(entryMesh);
    AssertNoRotation(exitMesh);
    JObject shape = LoadShape("iiex:forming/rollingmill");
    var elements = (JArray)shape["elements"]!;
    if (
      MillPieceLayout.Place(
        entrySpan,
        draw.Entry.Length,
        draw.GrooveX,
        draw.BedY
      ) is { } entryAt
    )
      elements.Add(Wrapper("MillPieceEntry", entryAt, entryMesh));
    if (
      MillPieceLayout.Place(
        exitSpan,
        draw.Exit.Length,
        draw.GrooveX,
        draw.BedY
      ) is { } exitAt
    )
      elements.Add(Wrapper("MillPieceExit", exitAt, exitMesh));
    MergeTextures(shape, entryShape);
    MergeTextures(shape, exitShape);

    JObject[] clips = [.. ((JArray)shape["animations"]!).OfType<JObject>()];
    JObject cycle = clips.Single(c => (string?)c["code"] == MillPose.Cycle);
    JObject gap = clips.Single(c => (string?)c["code"] == gapClip);
    var gapKey = (JObject)gap["keyframes"]![0]!["elements"]!;
    foreach (JObject key in (JArray)cycle["keyframes"]!)
      foreach (JProperty element in gapKey.Properties())
        key["elements"]![element.Name] = element.Value.DeepClone();
    return shape;
  }

  // Fails when the feed side follows the solved speed: behind one reversing junction the piece then travels against the
  // surfaces of both rolls in the frames written, or its entry side stays put while the rolls turn the other way.
  [Theory]
  [InlineData("we")]
  [InlineData("ns")]
  public void SenseShots_MoveThePieceWithTheDrawnRolls(string orientation) {
    var (world, mill, line, _) = RollingMillSenseTests.Stand(
      orientation,
      1,
      1,
      false
    );
    using (world) {
      line.Tick(40);
      mill.SyncDrive();
      var setItem = world.RegisterItem("iiex:rollset-grooved");
      ExItemDef def = RollSetItemDefinitions.Definitions("iiex").Single();
      setItem.Attributes = new JsonObject(
        ((JObject)def.ToJson()["attributesByType"]!)["*-grooved"]!
      );
      Assert.True(mill.TryFitRollSet(new ItemStack(setItem), out _));
      var stack = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
      WorkPiece.Fresh(Stock.Bloom).ToStack(stack);
      stack.Collectible.SetTemperature(world.World, stack, 1100f);
      var player = TestPlayer.Create(world);
      player.GameMode = EnumGameMode.Creative;
      player.Hold(stack);
      var sel = new BlockSelection {
        Position = mill.Pos.Copy(),
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
        SelectionBoxId = mill.FeedsFrom(BlockRollingMill.DeckNorthControl)
          ? BlockRollingMill.DeckNorthControl
          : BlockRollingMill.DeckSouthControl,
      };
      Assert.True(
        ((IFillerInteractionTarget)mill.Block).OnFillerInteractStart(
          world.World,
          player.Player,
          sel,
          mill.InputDeck
        )
      );
      Assert.True(mill.IsRolling);
      float speed = Math.Abs(line.NodeSpeed());
      Assert.False(
        mill.AdvancePass(
          mill.PassLength / 10f / (speed * mill.RollSet!.RollRadius),
          speed
        )
      );
      var tree = new TreeAttribute();
      mill.ToTreeAttributes(tree);
      var (clientWorld, client, _, _) = RollingMillSenseTests.Stand(
        orientation,
        1,
        1,
        false
      );
      using (clientWorld) {
        client.FromTreeAttributes(tree, clientWorld.World);
        string gap = MillPose.GapClip(
          RollingMillLayout.DrawGap(
            mill.RollSet.Family,
            mill.RollGap,
            raised: false
          )
        );
        Directory.CreateDirectory(OutDir);
        var renders = new List<string>();
        double angle = line.ClientAngle(mill);
        float remaining = client.PieceDraw!.Remaining;
        for (int shot = 0; shot < 3; shot++) {
          if (shot > 0) {
            double was = angle;
            line.Tick();
            angle = line.ClientAngle(mill);
            float moved = RollingMillSenseTests.FramesMoved(mill, was, angle);
            (int bottom, int top) = RollingMillSenseTests.Surfaces(mill, moved);
            Assert.Equal(1, bottom);
            Assert.Equal(1, top);
            client.StepDrawn(
              client.ShapeAngleRad((float)angle)
                - client.ShapeAngleRad((float)was),
              0f
            );
            Assert.True(
              client.PieceDraw!.Remaining < remaining,
              $"{remaining} -> {client.PieceDraw.Remaining} at {angle - was} rad of the run, radius {mill.RollSet!.RollRadius}"
            );
            remaining = client.PieceDraw.Remaining;
          }
          float frame = MillPose.CycleFrame(
            client.ShapeAngleRad((float)BEBehaviorTurningParts.Wrap(angle))
          );
          string name = $"millsense-{orientation}-{shot}";
          File.WriteAllText(
            Path.Combine(OutDir, name + ".json"),
            Composed(client.PieceDraw!, gap)
              .ToString(Newtonsoft.Json.Formatting.Indented)
          );
          renders.Add(
            $"{name}.json --views east --anim cycle --frames {frame.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} # feed {(client.PieceDraw.FeedFar ? "far" : "near")} remaining {remaining:0.##}"
          );
        }
        File.WriteAllLines(
          Path.Combine(OutDir, $"millsense-{orientation}.renders"),
          renders
        );
      }
    }
  }

  // Fails when the span guard in Place is dropped: a sliver then draws, and a mesh of no length divides by zero.
  [Fact]
  public void Place_SkipsAZeroSpan() {
    Assert.Null(
      MillPieceLayout.Place(new SegmentSpan(8f, 0.005f), 5f, 8f, 10.75f)
    );
    Assert.Null(MillPieceLayout.Place(new SegmentSpan(8f, 2f), 0f, 8f, 10.75f));

    PiecePlacement at = MillPieceLayout
      .Place(new SegmentSpan(6f, 2.5f), 5f, 7.4f, 10.75f)
      .GetValueOrDefault();
    Assert.Equal(new PiecePlacement(7.4f, 10.75f, 6f, 0.5f), at);
  }
}
