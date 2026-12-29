using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Common;

namespace ExpandedLib.Tests;

/// <summary>A three-cell megablock along the north x axis with a moving "turret" that rests in cell 0 and
/// runs the clip "feed" into cells 1 and 2, a moving "tailstock" at rest in cell 2, and a fixed "bed".</summary>
internal sealed class PartScene : System.IDisposable {
  public static readonly BlockPos PrincipalPos = new(10, 5, 10);

  private static readonly ConcurrentDictionary<string, string> Files = new();
  private static int _next;

  // The moving boxes are in voxels of the principal cell.
  private const string Layout = """
    {
      "schema": 1,
      "controls": [
        { "id": "turret", "kind": "handle" },
        { "id": "tailstock", "kind": "handle" },
        { "id": "bed", "kind": "part" }
      ],
      "moving": {
        "turret": { "element": "Turret", "source": "clip", "control": "turret", "sweeps": true,
          "boxes": { "selection": [[4, 2, 4, 12, 10, 12]] } },
        "tailstock": { "element": "Tailstock", "source": "clip", "control": "tailstock",
          "boxes": { "selection": [[40, 2, 4, 44, 10, 12]] } }
      },
      "cells": [
        { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 16, 16] }] },
        { "at": [1, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 16, 16] }] },
        { "at": [2, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 16, 16] }] }
      ]
    }
    """;

  private const string ShapeJson = """
    {
      "elements": [
        { "name": "Turret", "from": [4, 2, 4], "to": [12, 10, 12] },
        { "name": "Tailstock", "from": [40, 2, 4], "to": [44, 10, 12] }
      ],
      "animations": [
        { "code": "feed", "name": "feed", "quantityframes": 11, "onAnimationEnd": "Hold", "keyframes": [
          { "frame": 0, "elements": { "Turret": { "offsetX": 0 } } },
          { "frame": 10, "elements": { "Turret": { "offsetX": 24 } } } ] },
        { "code": "swing", "name": "swing", "quantityframes": 11, "onAnimationEnd": "Hold", "keyframes": [
          { "frame": 0, "elements": { "Turret": { "offsetX": 0 } } },
          { "frame": 5, "elements": { "Turret": { "offsetX": 24 } } },
          { "frame": 10, "elements": { "Turret": { "offsetX": 0 } } } ] }
      ]
    }
    """;

  public readonly TestWorld TestWorld = new();
  public readonly HostBlock Block = new();
  public readonly PoseEntity Entity = new();
  public readonly TestPlayer Player;
  private readonly int _angle;

  static PartScene() {
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      Files.TryGetValue(at.ToString(), out string? text)
        ? text
        : repository?.Invoke(at);
  }

  public PartScene(int angle = 0) {
    _angle = angle;
    string name = "p" + System.Threading.Interlocked.Increment(ref _next);
    Files[$"partscene:layouts/{name}.json"] = Layout;
    TestBlocks.Configure(
      Block,
      "partscene:lathe",
      50,
      ("side", ExOrientation.SideFromAngle(angle))
    );
    Block.Attributes = new JsonObject(
      new JObject { ["layout"] = "partscene:" + name }
    );
    Block.Shape = new CompositeShape {
      Base = new AssetLocation("partscene:block/" + name),
      rotateY = angle,
    };
    var file = new AssetLocation($"partscene:shapes/block/{name}.json");
    TestWorld
      .Api.Assets.TryGet(file, Arg.Any<bool>())
      .Returns(new Asset(Encoding.UTF8.GetBytes(ShapeJson), file, null));
    TestWorld.Place(PrincipalPos, Block, Entity);
    foreach (int x in new[] { 1, 2 })
      TestWorld.PlaceFiller(Cell(x), null, PrincipalPos);
    TestWorld.World.Side.Returns(EnumAppSide.Server);
    BlockLayouts.Check(TestWorld.Api);
    Player = TestWorld.Player();
  }

  public IBlockAccessor Accessor => TestWorld.Accessor;
  public IWorldAccessor Server => TestWorld.World;

  public BlockPos Cell(int northX) {
    Vec3i r = ExOrientation.RotateOffset(northX, 0, 0, _angle);
    return PrincipalPos.AddCopy(r.X, r.Y, r.Z);
  }

  public Cuboidf[] Selection(int northX) =>
    northX == 0
      ? ControlBoxes.Selection(Block, Accessor, PrincipalPos)!
      : Accessor
        .GetBlock(Cell(northX))
        .GetSelectionBoxes(Accessor, Cell(northX));

  public IWorldAccessor Client() {
    var world = Substitute.For<IWorldAccessor>();
    world.Side.Returns(EnumAppSide.Client);
    world.BlockAccessor.Returns(Accessor);
    return world;
  }

  public BlockSelection Sel(int northX, string? id, double hx = 0.5) =>
    new() {
      Position = Cell(northX).Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(hx, 0.5, 0.5),
      SelectionBoxId = id,
    };

  public void Dispose() => TestWorld.Dispose();

  internal sealed class HostBlock : Block, IFillerHost {
    public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);
  }

  internal sealed class PoseEntity
    : BlockEntity,
      IMotionSource,
      IControlStates,
      IControlBoxSource {
    public (string Clip, float Frame)? Pose;
    public (string Clip, float Frame)? Before;
    public bool Moved;
    public readonly Dictionary<string, ControlState> States = [];
    public readonly Dictionary<string, Cuboidf[]> Extras = [];

    public IReadOnlyList<Cuboidf> ControlBoxesOf(string controlId) =>
      Extras.TryGetValue(controlId, out Cuboidf[]? boxes) ? boxes : [];

    public MotionState? Motion => Posed(Pose);

    public MotionState? PreviousMotion => Posed(Moved ? Before : Pose);

    private static MotionState? Posed((string Clip, float Frame)? pose) =>
      pose is { } at ? MotionState.At(at.Clip, at.Frame) : null;

    public ControlState? StateOf(string controlId) =>
      States.TryGetValue(controlId, out ControlState state) ? state : null;
  }
}
