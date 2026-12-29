using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;
using static ExpandedLib.Helpers.CollectibleViews;

namespace IronIndustryExpanded.Tests;

/// <summary>Every item and block of iiex and the samples that can be too hot for a bare hand has both tongs'
/// transforms and lies in the jaws.</summary>
[Collection(SharedIiex.Name)]
public class TongFitGuards : IDisposable {
  // The furthest a piece's nearest element may stand from the jaws, in voxels; a hollow casting is gripped beside its
  // bore.
  private const double JawGap = 2;

  // The nearest a piece may come to the hand, in voxels along the tongs; the hand is near 0 and -x runs out.
  private const double HandReach = -2.5;

  private const string WoodTongs = "game:tongs";
  private const string MetalTongs = "game:tongsmetal-standard-iron";

  private static readonly string[] Samples =
  [
    "twintubblower",
    "burdenmaker",
    "rivetedpipes",
    "smokestack",
    "sashweights",
    "washerpunch",
    "bbm",
  ];

  private static TestWorld World =>
    GameWorlds.Get(
      [RepoPaths.Mod("iiex"), .. Samples.Select(RepoPaths.Mod)],
      variant: nameof(TongFitGuards)
    );

  public void Dispose() {
    GameWorlds.Release();
    ItemViewsCollection.Reseed();
  }

  // Fails when a hot piece loses a tongs transform or its transform carries it out of the jaws.
  [SkippableFact]
  public void Every_hot_piece_has_both_transforms_and_lies_in_the_jaws() {
    SkipWithoutTongs();
    TestWorld world = World;
    var index = new ViewIndex(world.Api);
    var jaws = new Dictionary<(string, string), (Vec3d, Vec3d)>();
    var findings = new List<string>();
    int measured = 0;

    foreach (CollectibleObject c in Premise.NotEmpty(Hot(world), "hot pieces")) {
      // A work item is drawn from its voxels, not from a shape that could be measured.
      ViewBox? box = c is ItemWorkItem ? null : BoxOf(world.Api, c, index);
      foreach (
        (string tongs, string key) in new[]
        {
          (WoodTongs, TongViews.WoodKey),
          (MetalTongs, TongViews.MetalKey),
        }
      ) {
        if (c.Attributes?[key].Exists != true) {
          findings.Add($"{c.Code} has no {key}");
          continue;
        }
        if (c is ItemWorkItem)
          continue;

        ModelTransform tf = c.Attributes[key].AsObject<ModelTransform>();
        // A large piece shows nothing in the tongs, as in the hand.
        if (tf.ScaleXYZ.X == 0)
          continue;
        measured++;
        string opening = c.Attributes[TongViews.OpeningKey].AsString("narrow");
        if (!jaws.TryGetValue((tongs, opening), out var between))
          jaws[(tongs, opening)] = between = Jaws(world, tongs, opening);
        double gap = box.Drawn.Min(e => Gap(between, Bounds(Placed(tf, e))));
        double reach = box.Drawn.Max(e => Bounds(Placed(tf, e)).Hi.X);
        if (gap > JawGap)
          findings.Add($"{c.Code} {key} lies {gap:F2} beside the jaws");
        if (reach > HandReach)
          findings.Add($"{c.Code} {key} reaches the hand at {reach:F2}");
      }
    }

    Premise.NotEmpty(Enumerable.Repeat(0, measured), "pieces seen in tongs");
    Assert.Empty(findings);
  }

  // Fails when Compute moves a piece off where the game's own transform holds it. A tool head's bound is wide: the game
  // grips it by one end.
  [SkippableTheory]
  [InlineData("ingot-iron", 1.25, 1)]
  [InlineData("metalbit-iron", 1, 1)]
  [InlineData("pickaxehead-iron", 9, 10)]
  [InlineData("axehead-iron", 11, 12)]
  [InlineData("hammerhead-iron", 6, 6)]
  public void A_computed_pose_stays_near_the_games_own(
    string code,
    double wood,
    double metal
  ) {
    SkipWithoutTongs();
    TestWorld world = World;
    Item item = world.World.GetItem(new AssetLocation("game", code));
    ViewBox box = BoxOf(world.Api, item, new ViewIndex(world.Api))!;
    var computed = TongViews.Compute(box, false);
    Vec3d[] corners = [.. box.Drawn.SelectMany(e => e)];

    foreach (
      (ModelTransform mine, string key, double bound) in new[]
      {
        (computed.Wood, TongViews.WoodKey, wood),
        (computed.Metal, TongViews.MetalKey, metal),
      }
    ) {
      ModelTransform theirs = item.Attributes[key].AsObject<ModelTransform>();
      double apart = Centre(Bounds(Placed(mine, corners)))
        .DistanceTo(Centre(Bounds(Placed(theirs, corners))));
      Assert.True(apart <= bound, $"{key}: {apart:F2} apart");
    }
  }

  private static void SkipWithoutTongs() =>
    Skip.IfNot(
      Directory.Exists(
        Path.Combine(
          VsAssemblyResolver.InstallPath
            ?? throw new InvalidOperationException("No game install found."),
          "assets",
          "survival",
          "shapes",
          "item",
          "tool",
          "tongs"
        )
      ),
      "the game install has no tongs shapes"
    );

  // What can be hot in the hand: what a fire or a smith heats, and what a casting or a furnace hands out hot.
  private static List<CollectibleObject> Hot(TestWorld world) {
    string[] molded =
    [
      .. world
        .World.Blocks.Where(b => b?.Code != null)
        .SelectMany(ExMoldDrops.Templates)
        .Where(t => t.Code != null)
        .Select(t => t.Code.Path.Replace("{metal}", "*")),
    ];
    AssetLocation[] cast =
    [
      .. JobRegistry
        .Shared.Jobs.Where(j =>
          JobRegistry.Shared.Machine(j.Machine)?.Work == CastingWork.SchemaId
        )
        .SelectMany(j => j.Outputs)
        .Select(o => new AssetLocation(o.Code)),
    ];
    return
    [
      .. world
        .World.Blocks.Cast<CollectibleObject>()
        .Concat(world.World.Items)
        .Where(c =>
          c?.Code != null
          && !c.IsMissing
          && c.Code.Domain is not ("game" or "exlib")
          && (
            c.CombustibleProps?.MeltingPoint
              > GlobalConstants.TooHotToTouchTemperature
            || c.Attributes?["forgable"].AsBool() == true
            || c.GetCollectibleInterface<IAnvilWorkable>() != null
            || c is ItemStockPiece or BlockSmeltedContainer
            || molded.Any(p => WildcardUtil.Match(p, c.Code.Path))
            || cast.Any(o => WildcardUtil.Match(o, c.Code))
          )
        ),
    ];
  }

  // The box of the two jaws as the tongs hang in the left hand. A selection draws the elements on its path too, so the
  // arms drawn alone are taken back out.
  private static (Vec3d, Vec3d) Jaws(
    TestWorld world,
    string code,
    string opening
  ) {
    Item tongs = world.World.GetItem(new AssetLocation(code));
    bool wood = code == WoodTongs;
    AssetLocation shape = wood
      ? tongs.Shape.Base
      : new AssetLocation(
        "game",
        tongs.Attributes["shapeByOpening"][opening]["base"].AsString()
      );
    string[] arms = wood
      ? ["origin/HandleB", "origin/HandleA"]
      : ["HandleTop/Pivot14/Handle4", "HandleTop/HandleBottom/Pivot19/handle2"];
    string[] jaws = wood
      ? ["origin/HandleB/HandleBfore", "origin/HandleA/diagonalA"]
      :
      [
        "HandleTop/Pivot14/Handle4/Jaw1A17/*",
        "HandleTop/HandleBottom/Pivot19/handle2/Jaw1A12/*",
      ];
    IReadOnlyList<Vec3d[]> Drawn(string[] keep) =>
      ItemBox(
        world.Api,
        new CompositeShape { Base = shape, SelectiveElements = keep },
        true
      )!.Drawn;
    IReadOnlyList<Vec3d[]> back = Drawn(arms);
    return Bounds([
      .. Drawn(jaws)
        .Where(e =>
          !back.Any(o => o.Zip(e).All(z => z.First.DistanceTo(z.Second) < 1e-6))
        )
        .SelectMany(e => Placed(tongs.TpOffHandTransform, e)),
    ]);
  }

  // The points in the left hand's frame, in voxels, as the game draws a transform on them.
  private static Vec3d[] Placed(ModelTransform tf, Vec3d[] points) {
    double[,] turn = Rotation(
      new Vec3d(tf.Rotation.X, tf.Rotation.Y - 180, tf.Rotation.Z)
    );
    var origin = new Vec3d(tf.Origin.X, tf.Origin.Y, tf.Origin.Z);
    return
    [
      .. points.Select(p =>
      {
        Vec3d turned = Mul(turn, p / 16 - origin);
        return new Vec3d(
          16 * (origin.X + tf.ScaleXYZ.X * (tf.Translation.X + turned.X)),
          16 * (origin.Y + tf.ScaleXYZ.Y * (tf.Translation.Y + turned.Y)),
          16 * (origin.Z + tf.ScaleXYZ.Z * (tf.Translation.Z + turned.Z))
        );
      }),
    ];
  }

  private static (Vec3d Lo, Vec3d Hi) Bounds(Vec3d[] p) =>
    (
      new Vec3d(p.Min(v => v.X), p.Min(v => v.Y), p.Min(v => v.Z)),
      new Vec3d(p.Max(v => v.X), p.Max(v => v.Y), p.Max(v => v.Z))
    );

  private static Vec3d Centre((Vec3d Lo, Vec3d Hi) box) =>
    (box.Lo + box.Hi) / 2;

  private static double Gap((Vec3d Lo, Vec3d Hi) a, (Vec3d Lo, Vec3d Hi) b) =>
    new Vec3d(
      Math.Max(0, Math.Max(a.Lo.X - b.Hi.X, b.Lo.X - a.Hi.X)),
      Math.Max(0, Math.Max(a.Lo.Y - b.Hi.Y, b.Lo.Y - a.Hi.Y)),
      Math.Max(0, Math.Max(a.Lo.Z - b.Hi.Z, b.Lo.Z - a.Hi.Z))
    ).Length();
}
