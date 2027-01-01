using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Structures.Casting.Beds;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A pour of a shipped pattern through the straight tap of its shipped filling, from a canal at the flask's face: what the
/// mould takes, what the client draws in the cuts, and what comes out.
/// </summary>
public class TapPourTests {
  private const float Hot = 1400f;

  private sealed record Pour(
    CastingCellScenes Rig,
    ClientTwin Twin,
    FeedSide Side
  ) {
    public BlockEntitySandCastingCell Cell => Rig.Cell;
    public MoldSpec Spec => Rig.Cell.Spec!;
    public BEBehaviorMoltenCell Metal =>
      Rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;
    public int Full => Spec.Pieces * Spec.UnitsPerPiece + Spec.Share;

    // The cuts of the spec the client draws metal in, as indices of its feeds, with the height it stands at.
    public Dictionary<int, float> Drawn() {
      Twin.Sync();
      var drawn = new Dictionary<int, float>();
      foreach (
        object cut in (System.Collections.IEnumerable)
          ReflectionHelpers.GetField(Twin.Twin, "_cutRenderers")!
      ) {
        var (feed, box, surface) = ((int, Cuboidf, MoltenSurfaceRenderer))cut;
        if (surface.FillRatio > 0f && surface.MetalStack != null)
          drawn[feed] = box.Y1 + surface.FillRatio * (box.Y2 - box.Y1);
      }
      return drawn;
    }

    public void Tick(int units) {
      if (units > 0)
        Rig.CanalAt(Side)
          .PushMetalRaw(units, CastingCellScenes.Metal, Hot, Rig.World.World);
      Rig.Tick();
    }
  }

  private static bool Ours(AssetLocation l) =>
    l.Path.StartsWith("shapes/casting/");

  private static string FileOf(AssetLocation l) =>
    Path.Combine(RepoPaths.Assets("iiex"), l.Path);

  internal static void ServeShipped(ICoreAPI api) {
    api.Assets.Exists(Arg.Is<AssetLocation>(l => Ours(l)))
      .Returns(c => File.Exists(FileOf(c.Arg<AssetLocation>())));
    api.Assets.TryGet(Arg.Is<AssetLocation>(l => Ours(l)), Arg.Any<bool>())
      .Returns(c => {
        string file = FileOf(c.Arg<AssetLocation>());
        if (!File.Exists(file))
          return null;
        var asset = Substitute.For<IAsset>();
        asset
          .ToObject<Shape>(Arg.Any<JsonSerializerSettings>())
          .Returns(_ =>
            JsonConvert.DeserializeObject<Shape>(File.ReadAllText(file))
          );
        return asset;
      });
  }

  private static CastingCellScenes Flask(string station) =>
    station switch {
      "longflask" => CastingCellScenes.RammedFullLongFlask(),
      "pitflask" => CastingCellScenes.RammedFullPitFlask(),
      _ => CastingCellScenes.RammedFullFloorFlask(),
    };

  private static ItemStack Hammer() =>
    new(
      new Item {
        Code = new AssetLocation("game:hammer-iron"),
        ItemId = 903,
        Tool = EnumTool.Hammer,
      }
    );

  // The flask with every piece of the pattern bedded, its cope shut, rammed and wedged over a closed one, a canal at the
  // side's cell, and the client's copy of it.
  private static Pour Ready(string type, string station, FeedSide side) {
    CastingCellScenes rig = Flask(station);
    ServeShipped(rig.World.Api);
    ServeShipped(rig.World.ClientApi);
    var flask = rig.Cell as BlockEntitySandCastingLongFlask;
    rig.CanalAt(side);
    ItemStack pattern = rig.ShippedPatternStack(type);
    MoldSpec? spec = CastingWork
      .SpecsOf(pattern.Collectible)
      .FirstOrDefault(s => s.Station == $"iiex:{station}");
    bool closed = spec?.Mould == MouldKind.Closed;
    if (closed)
      flask!.FitCope();
    do {
      rig.Interact(pattern);
      Assert.Null(rig.LastError);
      while (
        rig.Cell.Spec!.Core is { } core && rig.Cell.Cores < rig.Cell.Pressed
      ) {
        rig.Interact(rig.CoreStack(core));
        Assert.Null(rig.LastError);
      }
    } while (rig.Cell.Pressed < rig.Cell.Spec!.Pieces);
    Assert.Equal(side, rig.Cell.FeedSide);
    if (closed) {
      Assert.True(flask!.OnCopeInteract(rig.Player, null, CopeBox.Cope));
      ItemStack sand = rig.SandStack();
      rig.Player.InventoryManager.ActiveHotbarSlot.Itemstack = sand;
      Assert.True(flask.OnCopeInteract(rig.Player, sand, CopeBox.Cope));
      Assert.True(flask.OnCopeInteract(rig.Player, Hammer(), CopeBox.Cramp, 1));
      Assert.True(flask.OnCopeInteract(rig.Player, Hammer(), CopeBox.Cramp, 2));
      Assert.True(flask.Wedged);
      Assert.False(flask.CopeOpen);
      Assert.Equal(SandLevel.Full, flask.CopeSand);
    }
    rig.Cell.Block.EntityClass = "testflask";
    rig.World.RegisterBlockEntityFactory(
      "testflask",
      () => {
        var twin = (BlockEntitySandCastingCell)
          Activator.CreateInstance(rig.Cell.GetType())!;
        var molten = new BEBehaviorMoltenCell(twin);
        twin.Behaviors.Add(molten);
        molten.ConfigureFromFiller(
          null,
          null,
          new JsonObject(JToken.Parse("{}"))
        );
        return twin;
      }
    );
    return new Pour(rig, ClientTwin.Stand(rig.World, rig.Cell)[0], side);
  }

  private static bool IsClosed(Pour pour) =>
    pour.Spec.Mould == MouldKind.Closed;

  // Height in voxels of the canal's bed at the flask's face, in the principal cell's frame.
  private static float CanalBed(Pour pour) =>
    16f * pour.Cell.LaunderFaces[0].Offset.Y
    + ((BlockMoltenCanal)pour.Rig.CanalAt(pour.Side).Block)
      .MetalSurface
      .Fill!
      .From;

  private static int FirstOf(Pour pour, MoldFeedKind kind) =>
    pour.Spec.Feeds.ToList().FindIndex(f => f.Kind == kind);

  // Shuts off, cools and opens the mould and shakes the casting out with an empty hand.
  private static void ShakeOut(Pour pour) {
    pour.Rig.CoolToHardened();
    if (IsClosed(pour)) {
      var flask = (BlockEntitySandCastingLongFlask)pour.Cell;
      flask.OnCopeInteract(pour.Rig.Player, Hammer(), CopeBox.Cramp, 1);
      flask.OnCopeInteract(pour.Rig.Player, Hammer(), CopeBox.Cramp, 2);
      flask.OnCopeInteract(pour.Rig.Player, null, CopeBox.Cope);
      Assert.True(flask.CopeOpen);
    }
    pour.Rig.InteractEmptyHanded();
    Assert.Null(pour.Rig.LastError);
  }

  private static int Castings(Pour pour, MoldSpec spec) =>
    pour
      .Rig.Harvested.Where(s => s.Collectible.Code.Equals(spec.Output.Code))
      .Sum(s => s.StackSize);

  // Fails when a pattern's tap does not touch the cut after it, a cut is drawn on the other side than its canal, the metal stands
  // over the wrong bed, the mould takes more or less than its pieces and head, or a full mould gives fewer castings than pieces.
  [Theory]
  [InlineData("castbellyhelvestandard", "longflask", FeedSide.Left)]
  [InlineData("castbellyhelvestandard", "longflask", FeedSide.Right)]
  [InlineData("castshapertoolhead", "longflask", FeedSide.Left)]
  [InlineData("castshapertoolhead", "longflask", FeedSide.Right)]
  [InlineData("castpuddlingchimneytop", "longflask", FeedSide.Left)]
  [InlineData("castpuddlingchimneytop", "longflask", FeedSide.Right)]
  [InlineData("castslab", "longflask", FeedSide.Left)]
  [InlineData("castslab", "longflask", FeedSide.Right)]
  [InlineData("castgratebars", "floorflask", FeedSide.Left)]
  [InlineData("castgratebars", "floorflask", FeedSide.Right)]
  [InlineData("castgratebars", "pitflask", FeedSide.Left)]
  [InlineData("castgratebars", "pitflask", FeedSide.Right)]
  [InlineData("castboltcutterbed", "longflask", FeedSide.Left)]
  [InlineData("castboltcutterbed", "longflask", FeedSide.Right)]
  [InlineData("castboltcutterhead", "longflask", FeedSide.Left)]
  [InlineData("castboltcutterhead", "longflask", FeedSide.Right)]
  [InlineData("castboltcuttertapcarriage", "floorflask", FeedSide.Left)]
  [InlineData("castboltcuttertapcarriage", "floorflask", FeedSide.Right)]
  [InlineData("castnailmachinebasedeck", "longflask", FeedSide.Left)]
  [InlineData("castnailmachinebasewalls", "longflask", FeedSide.Right)]
  [InlineData("castrivetmachinebed", "longflask", FeedSide.Left)]
  [InlineData("castrivetmachineheadgear", "floorflask", FeedSide.Right)]
  [InlineData("castshearsoleplates", "longflask", FeedSide.Left)]
  [InlineData("castshearsoleplates", "longflask", FeedSide.Right)]
  [InlineData("castshearbladestandard", "longflask", FeedSide.Left)]
  [InlineData("castshearbladestandard", "longflask", FeedSide.Right)]
  [InlineData("castshearsideframes", "longflask", FeedSide.Left)]
  [InlineData("castshearsideframes", "longflask", FeedSide.Right)]
  [InlineData("castshearlever", "longflask", FeedSide.Left)]
  [InlineData("castshearlever", "longflask", FeedSide.Right)]
  [InlineData("castlatheheadstock", "longflask", FeedSide.Left)]
  [InlineData("castlatheheadstock", "longflask", FeedSide.Right)]
  [InlineData("castlathebrackets", "floorflask", FeedSide.Left)]
  [InlineData("castlathebrackets", "floorflask", FeedSide.Right)]
  [InlineData("castlathebrackets", "pitflask", FeedSide.Left)]
  [InlineData("castlathebrackets", "pitflask", FeedSide.Right)]
  [InlineData("castdrillpressheadfittings", "floorflask", FeedSide.Left)]
  [InlineData("castdrillpressheadfittings", "floorflask", FeedSide.Right)]
  [InlineData("castflywheelstandardsole", "longflask", FeedSide.Left)]
  [InlineData("castflywheelstandardsole", "longflask", FeedSide.Right)]
  [InlineData("castlongflaskcopewest", "longflask", FeedSide.Left)]
  [InlineData("castlongflaskcopewest", "longflask", FeedSide.Right)]
  [InlineData("castchequerplates", "longflask", FeedSide.Left)]
  [InlineData("castchequerplates", "longflask", FeedSide.Right)]
  [InlineData("castwallbox", "longflask", FeedSide.Left)]
  [InlineData("castwallbox", "longflask", FeedSide.Right)]
  public void A_canal_fills_the_mould_through_the_tap(
    string type,
    string station,
    FeedSide side
  ) {
    Pour pour = Ready(type, station, side);
    MoldSpec spec = pour.Spec;
    int tap = FirstOf(pour, MoldFeedKind.Tap);
    int sprue = FirstOf(pour, MoldFeedKind.Sprue);
    int next = spec
      .Feeds.ToList()
      .FindIndex(f => f.Kind is MoldFeedKind.Runner or MoldFeedKind.Gate);
    Assert.Equal(IsClosed(pour), sprue >= 0);
    Assert.Empty(pour.Drawn());

    int ticks = 0;
    for (; ticks < 400 && pour.Metal.CellAmount < pour.Full; ticks++) {
      pour.Tick(50);
      if (pour.Metal.CellAmount < spec.UnitsPerPiece) {
        (int[] order, int[] from) = MoldFeedRun.Run(spec.Feeds, 0);
        Assert.Equal(
          IsClosed(pour) ? [tap, sprue, next] : [tap, next],
          order.Take(IsClosed(pour) ? 3 : 2)
        );
        Assert.Equal(IsClosed(pour) ? sprue : tap, from[next]);
      }
      Dictionary<int, float> drawn = pour.Drawn();
      Assert.Contains(tap, drawn);
      Assert.Equal(IsClosed(pour), !drawn.ContainsKey(next));
      if (IsClosed(pour))
        Assert.True(drawn[tap] >= drawn[sprue]);
      Assert.All(
        drawn.Values,
        level => Assert.True(level <= CanalBed(pour) + 0.001f)
      );
    }

    Assert.Equal(pour.Full, pour.Metal.CellAmount);
    Assert.Equal(pour.Full, pour.Metal.MaxUnitCapacity);
    Assert.Equal(
      MoldFeedRun.Top(spec) - MoldFeedRun.Freeboard,
      pour.Drawn()[tap],
      0.001f
    );
    Assert.All(
      spec.Feeds[tap].Boxes,
      b => Assert.Equal(side == FeedSide.Right, b.X1 > 16f)
    );

    ShakeOut(pour);
    Assert.Equal(spec.Pieces, Castings(pour, spec));
  }

  // Fails when a part loses its pit entry or a canal side of it, presses or pours another count there than its entry names, or no
  // longer fills, cools and shakes out at the flask it was cast at before.
  [Theory]
  [InlineData("castwallbox", "pitflask", FeedSide.Left, 2)]
  [InlineData("castwallbox", "pitflask", FeedSide.Right, 2)]
  [InlineData("castwallbox", "longflask", FeedSide.Left, 10)]
  [InlineData("castwallbox", "longflask", FeedSide.Right, 10)]
  [InlineData("castwallboxmain", "pitflask", FeedSide.Left, 2)]
  [InlineData("castwallboxmain", "pitflask", FeedSide.Right, 2)]
  [InlineData("castwallboxmain", "floorflask", FeedSide.Left, 2)]
  [InlineData("castwallboxmain", "floorflask", FeedSide.Right, 2)]
  [InlineData("castrollingmillapron", "pitflask", FeedSide.Left, 4)]
  [InlineData("castrollingmillapron", "pitflask", FeedSide.Right, 2)]
  [InlineData("castrollingmillapron", "longflask", FeedSide.Left, 2)]
  [InlineData("castrollingmillapron", "longflask", FeedSide.Right, 2)]
  [InlineData("casttakeoffstandard", "pitflask", FeedSide.Left, 1)]
  [InlineData("casttakeoffstandard", "pitflask", FeedSide.Right, 1)]
  [InlineData("casttakeoffstandard", "longflask", FeedSide.Left, 1)]
  [InlineData("casttakeoffstandard", "longflask", FeedSide.Right, 1)]
  [InlineData("castbeam", "pitflask", FeedSide.Left, 1)]
  [InlineData("castbeam", "pitflask", FeedSide.Right, 1)]
  [InlineData("castbeam", "longflask", FeedSide.Left, 1)]
  [InlineData("castbeam", "longflask", FeedSide.Right, 1)]
  [InlineData("castbellyhelvestandard", "pitflask", FeedSide.Left, 1)]
  [InlineData("castbellyhelvestandard", "pitflask", FeedSide.Right, 1)]
  [InlineData("castbellyhelvestandard", "longflask", FeedSide.Left, 3)]
  [InlineData("castbellyhelvestandard", "longflask", FeedSide.Right, 3)]
  [InlineData("castbellyhelvestock", "pitflask", FeedSide.Left, 1)]
  [InlineData("castbellyhelvestock", "pitflask", FeedSide.Right, 1)]
  [InlineData("castbellyhelvestock", "floorflask", FeedSide.Left, 1)]
  [InlineData("castbellyhelvestock", "floorflask", FeedSide.Right, 1)]
  [InlineData("castbellyhelveanvil", "pitflask", FeedSide.Left, 1)]
  [InlineData("castbellyhelveanvil", "pitflask", FeedSide.Right, 1)]
  [InlineData("castbellyhelveanvil", "floorflask", FeedSide.Left, 1)]
  [InlineData("castbellyhelveanvil", "floorflask", FeedSide.Right, 1)]
  public void A_part_stood_in_the_pit_pours_its_count_there_and_where_it_did_before(
    string type,
    string station,
    FeedSide side,
    int pieces
  ) {
    Pour pour = Ready(type, station, side);
    MoldSpec spec = pour.Spec;
    Assert.Equal(pieces, spec.Pieces);

    for (
      int ticks = 0;
      ticks < 400 && pour.Metal.CellAmount < pour.Full;
      ticks++
    )
      pour.Tick(50);

    Assert.Equal(pour.Full, pour.Metal.CellAmount);
    ShakeOut(pour);
    Assert.Equal(pieces, Castings(pour, spec));
  }

  // Fails when the ladle's cup misses the tap, the mould overdraws the ladle, or an open pour by hand draws a cut or a
  // canal's stream.
  [Theory]
  [InlineData("castbellyhelvestandard", "longflask", FeedSide.Left)]
  [InlineData("castbellyhelvestandard", "longflask", FeedSide.Right)]
  [InlineData("castslab", "longflask", FeedSide.Left)]
  [InlineData("castgratebars", "floorflask", FeedSide.Right)]
  [InlineData("castgratebars", "pitflask", FeedSide.Left)]
  [InlineData("castboltcutterbed", "longflask", FeedSide.Right)]
  public void A_ladle_fills_the_mould_at_the_tap(
    string type,
    string station,
    FeedSide side
  ) {
    const int carried = 9000;
    Pour pour = Ready(type, station, side);
    MoldSpec spec = pour.Spec;
    Cuboidf cut = spec.Feeds[FirstOf(pour, MoldFeedKind.Tap)].Boxes[0];
    var hand = new LadlePourInTests.Hand(
      pour.Rig,
      carried,
      Hot,
      new Vec3d(cut.MidX / 16.0, cut.Y2 / 16.0, cut.MidZ / 16.0)
    );

    hand.Start();
    for (float held = 0f; held < 400f && hand.Step(held); held += 0.25f) { }

    Assert.Equal(pour.Full, pour.Metal.CellAmount);
    Assert.Equal(carried - pour.Full, hand.Units);
    pour.Tick(0);
    Assert.False(pour.Cell.Pouring);
    if (!IsClosed(pour))
      Assert.Empty(pour.Drawn());
    ShakeOut(pour);
    Assert.Equal(spec.Pieces, Castings(pour, spec));
  }

  private static int PourAt(Pour pour, Vec3d hit) {
    var metal = new ItemStack(
      pour.Rig.World.World.GetItem(new AssetLocation(CastingCellScenes.Metal))
    );
    int amount = 40;
    pour.Cell.BeginFill(hit);
    pour.Cell.ReceiveLiquidMetal(metal, ref amount, Hot);
    pour.Cell.OnPourOver();
    return 40 - amount;
  }

  // The middle of the first pressed piece, half a voxel over its foot.
  private static Vec3d OverFirstPiece(Pour pour) {
    Cuboidf box = pour.Spec.PressedBoxes(1)[0];
    return new Vec3d(
      (box.X1 + box.X2) / 32.0,
      (box.Y1 + 0.5) / 16.0,
      (box.Z1 + box.Z2) / 32.0
    );
  }

  private static bool InCup(Pour pour, Vec3d hit) =>
    (bool)ReflectionHelpers.Invoke(pour.Cell, "InCup", hit)!;

  // Fails when a shut flask takes a pour on its cope off the pouring box (mutant: the Open clause of OverPiece
  // dropped), or the box takes none (mutant: InCup dropped from BeginFill).
  [Fact]
  public void A_closed_flask_refuses_a_pour_on_its_cope_and_takes_one_in_its_box() {
    Pour pour = Ready("castbellyhelvestandard", "longflask", FeedSide.Left);
    Assert.True(IsClosed(pour));
    Vec3d cope = OverFirstPiece(pour);
    Assert.False(InCup(pour, cope));
    var taps =
      (IReadOnlyList<Cuboidf>)
        ReflectionHelpers.Invoke(pour.Cell, "TapCups", 0)!;
    Cuboidf box = taps[0];

    Assert.Equal(0, PourAt(pour, cope));
    Assert.Equal(
      40,
      PourAt(
        pour,
        new Vec3d((box.X1 + box.X2) / 2, box.Y2, (box.Z1 + box.Z2) / 2)
      )
    );
  }

  // Fails when an open flask refuses a pour begun on a piece (mutant: OverPiece dropped from BeginFill).
  [Fact]
  public void An_open_flask_takes_a_pour_begun_on_a_piece() {
    Pour pour = Ready("castgratebars", "floorflask", FeedSide.Left);
    Assert.False(IsClosed(pour));
    Vec3d piece = OverFirstPiece(pour);
    Assert.False(InCup(pour, piece));

    Assert.Equal(40, PourAt(pour, piece));
    Assert.Equal(40, pour.Metal.CellAmount);
  }
}
