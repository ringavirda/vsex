using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's leaves, blast valve and cleaning door on the motion layer: the frames they show and the poses they draw
/// against the game's animator.</summary>
public class HollowFireMotionTests {
  private const float Dt = 1f / 60f;

  private static readonly string[] CockParts = ["Cock/CockPlug"];

  private static readonly string[] Parts =
  [
    .. CockParts,
    "Frame/CleanDoorLeaf",
    "Door/West/LeverW",
    "Door/West/ChainW",
    "Door/West/HandChainW",
    "Door/West/DoorW",
    "Door/East/LeverE",
    "Door/East/ChainE",
    "Door/East/HandChainE",
    "Door/East/DoorE",
  ];

  // Fails when a clip moves at another pace than the animator played it, a throw caught mid way does not go back
  // from where the part stands, a part is posed elsewhere than the animator poses it, or an animator draws the fire.
  [Fact]
  public void The_leaves_cock_and_cleaning_door_are_thrown_as_the_animator_threw_them() {
    var (rig, twin) = Stand(open: false);
    var motion = Layer(twin);
    var game = new Animated(rig);
    var thrown = new Dictionary<string, float> {
      ["westclosed"] = 29f,
      ["eastclosed"] = 29f,
      ["cockclosed"] = 10f,
      ["cleanclosed"] = 29f,
    };
    var on = new Dictionary<int, System.Action[]> {
      [5] = [rig.Fire.ToggleWest],
      [20] = [rig.Fire.ToggleWest],
      [100] = [rig.Fire.ToggleEast, rig.Fire.ToggleCock],
      [110] = [rig.Fire.ToggleCock],
      [180] = [rig.Fire.ToggleWest, rig.Fire.ToggleEast, rig.Fire.ToggleCock],
      [200] = [rig.Fire.ToggleStopping],
      [210] = [rig.Fire.ToggleStopping],
      [220] = [rig.Fire.ToggleStopping],
    };

    for (int i = 0; i < 260; i++) {
      if (on.TryGetValue(i, out System.Action[]? acts)) {
        foreach (System.Action act in acts)
          act();
        twin.Sync();
        Throw(thrown, "west", rig.Fire.WestLifted);
        Throw(thrown, "east", rig.Fire.EastLifted);
        Throw(thrown, "cock", rig.Fire.CockOpen);
        Throw(thrown, "clean", rig.Fire.StoppingOut);
      }
      twin.Frames(Dt, 1);
      foreach (string clip in thrown.Keys.ToList())
        thrown[clip] = Math.Min(Last(clip), thrown[clip] + 30f * Dt);

      Shows(motion, game, thrown, $"step {i}");
    }
    Assert.Null(twin.Animator);
  }

  // Fails when the blast valve's plug, its handle or its discs pass into the brickwork at any frame of a throw.
  [Theory]
  [InlineData("cockopen")]
  [InlineData("cockclosed")]
  public void The_blast_valve_is_thrown_clear_of_the_brickwork(string clip) {
    var drawn = HollowFireBuildTests.Drawn();
    var plug = drawn.Where(e => e.Path.StartsWith("Cock/CockPlug/")).ToList();
    var masonry = drawn.Where(e => e.Path.StartsWith("Masonry/")).ToList();
    Assert.NotEmpty(plug);
    Assert.NotEmpty(masonry);
    var game = new Animated(HollowFireBlockTests.Stand(8));

    for (int frame = 0; frame <= (int)Last(clip); frame++) {
      game.Pose(new Dictionary<string, float> { [clip] = frame });
      foreach (var part in plug) {
        Vector3[] posed =
        [
          .. part.Corners.Select(c => game.Place("CockPlug", c)),
        ];
        foreach (var brick in masonry)
          Assert.False(
            Meet(posed, brick.Corners),
            $"{clip} frame {frame}: {part.Path} meets {brick.Path}"
          );
      }
    }
  }

  // Fails when a leaf, a lever, a chain or the valve passes into the flue's hood or its irons at any frame of a throw.
  [Theory]
  [InlineData("westopen", "Door/West/")]
  [InlineData("westclosed", "Door/West/")]
  [InlineData("eastopen", "Door/East/")]
  [InlineData("eastclosed", "Door/East/")]
  [InlineData("cockopen", "Cock/CockPlug/")]
  [InlineData("cockclosed", "Cock/CockPlug/")]
  public void The_leaves_levers_and_valve_clear_the_hood(
    string clip,
    string group
  ) {
    var drawn = HollowFireBuildTests.Drawn();
    var moving = drawn
      .Where(e => e.Path.StartsWith(group))
      .Select(e =>
        (
          e.Path,
          e.Corners,
          Part: Parts.SingleOrDefault(p => e.Path.StartsWith(p + "/"))
        )
      )
      .Where(e => e.Part != null)
      .ToList();
    var flue = drawn
      .Where(e =>
        e.Path.StartsWith("Masonry/Flue/")
        || e.Path.StartsWith("Frame/FlueIrons/")
      )
      .Select(e =>
        (
          e.Path,
          e.Corners,
          Low: e.Corners.Aggregate(Vector3.Min),
          High: e.Corners.Aggregate(Vector3.Max)
        )
      )
      .ToList();
    Assert.NotEmpty(moving);
    Assert.NotEmpty(flue);
    var game = new Animated(HollowFireBlockTests.Stand(8));

    for (int frame = 0; frame <= (int)Last(clip); frame++) {
      game.Pose(new Dictionary<string, float> { [clip] = frame });
      foreach (var part in moving) {
        string element = part.Part!.Split('/')[^1];
        Vector3[] posed = [.. part.Corners.Select(c => game.Place(element, c))];
        Vector3 low = posed.Aggregate(Vector3.Min),
          high = posed.Aggregate(Vector3.Max);
        foreach (var hood in flue)
          Assert.False(
            low.X < hood.High.X
              && low.Y < hood.High.Y
              && low.Z < hood.High.Z
              && hood.Low.X < high.X
              && hood.Low.Y < high.Y
              && hood.Low.Z < high.Z
              && Meet(posed, hood.Corners),
            $"{clip} frame {frame}: {part.Path} meets {hood.Path}"
          );
      }
    }
  }

  // Whether two boxes, their corners ordered by bits, overlap by more than 0.01 voxel: no face normal of either and
  // no cross of their edges separates them.
  private static bool Meet(Vector3[] a, Vector3[] b) {
    Vector3[] Edges(Vector3[] box) =>
      [box[1] - box[0], box[2] - box[0], box[4] - box[0]];
    Vector3[] ea = Edges(a),
      eb = Edges(b);
    IEnumerable<Vector3> normals = new[] { ea, eb }.SelectMany(e =>
      new[]
      {
        Vector3.Cross(e[0], e[1]),
        Vector3.Cross(e[1], e[2]),
        Vector3.Cross(e[2], e[0]),
      }
    );
    foreach (
      Vector3 axis in normals.Concat(
        ea.SelectMany(x => eb.Select(y => Vector3.Cross(x, y)))
      )
    ) {
      if (axis.LengthSquared() < 1e-6f)
        continue;
      Vector3 unit = Vector3.Normalize(axis);
      float[] pa = [.. a.Select(c => Vector3.Dot(c, unit))],
        pb = [.. b.Select(c => Vector3.Dot(c, unit))];
      if (Math.Min(pa.Max(), pb.Max()) - Math.Max(pa.Min(), pb.Min()) <= 0.01f)
        return false;
    }
    return true;
  }

  // Fails when a fire whose leaves, valve and cleaning door are open on the server comes up shut on a new client, or a later tree
  // that moves neither throws one again.
  [Fact]
  public void A_fire_left_open_stands_open_on_a_new_client() {
    var (rig, twin) = Stand(open: true);
    var game = new Animated(rig);
    var open = new Dictionary<string, float> {
      ["westopen"] = 29f,
      ["eastopen"] = 29f,
      ["cockopen"] = 10f,
      ["cleanopen"] = 29f,
    };

    twin.Frames(Dt, 1);
    Shows(Layer(twin), game, open, "on arrival");
    twin.Sync();
    twin.Frames(Dt, 1);
    Shows(Layer(twin), game, open, "after a tree with no change");
  }

  // Fails when a leaf, the valve or the cleaning door clicked back mid swing jumps.
  [Theory]
  [InlineData("west")]
  [InlineData("east")]
  [InlineData("cock")]
  [InlineData("clean")]
  public void A_part_clicked_back_mid_swing_goes_from_where_it_stands(
    string what
  ) {
    var (rig, twin) = Stand(open: false);
    System.Action toggle =
      what == "west" ? rig.Fire.ToggleWest
      : what == "east" ? rig.Fire.ToggleEast
      : what == "cock" ? rig.Fire.ToggleCock
      : rig.Fire.ToggleStopping;
    void Click() {
      toggle();
      twin.Sync();
    }
    BEBehaviorMotion motion = Layer(twin);
    twin.Frames(Dt, 1);
    Click();
    Vector3[] was = Places(motion);
    float swing = 0f;
    for (int i = 0; i < 90; i++) {
      twin.Frames(Dt, 1);
      Vector3[] now = Places(motion);
      swing = Math.Max(swing, was.Zip(now, Vector3.Distance).Max());
      was = now;
    }
    Click();
    twin.Frames(Dt, what == "cock" ? 8 : 25);

    PuddlingMotionTests.TurnsBack(twin, Parts, Click, swing);
  }

  // Fails when a wrench turn leaves the parts drawn for the old side (mutant: Refresh dropped from OnExchanged).
  [Fact]
  public void A_turned_fire_is_drawn_anew() {
    var (rig, twin) = Stand(open: false);
    DrawnCell.Of(twin);
    twin.Frames(Dt, 3);
    var before = Layer(twin).Parts.ToList();
    Block turned = rig.World.World.GetBlock(
      new AssetLocation("iiex:furnace-hollowfire-e")
    )!;

    twin.Twin.OnExchanged(turned);
    DrawnCell.Of(twin);
    twin.Frames(Dt, 3);

    var after = Layer(twin).Parts.ToList();
    Assert.NotEmpty(before);
    Assert.NotEmpty(after);
    Assert.Empty(after.Intersect(before));
  }

  private static (HollowFireBlockTests.Rig, ClientTwin) Stand(bool open) {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand(8);
    ChargeDoorClipTests.Watch(rig.World);
    if (open) {
      rig.Fire.ToggleWest();
      rig.Fire.ToggleEast();
      rig.Fire.ToggleCock();
      rig.Fire.ToggleStopping();
    }
    return (rig, ClientTwin.Stand(rig.World, rig.Fire)[0]);
  }

  private static BEBehaviorMotion Layer(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorMotion>()!;

  private static Vector3[] Places(BEBehaviorMotion motion) =>
    [
      .. Parts.SelectMany(part =>
      {
        Matrix4x4 pose = motion.PoseOf(part);
        return Points.Select(p => Vector3.Transform(p, pose));
      }),
    ];

  // The layer shows the clips at these frames and poses each part as the animator does there.
  private static void Shows(
    BEBehaviorMotion motion,
    Animated game,
    Dictionary<string, float> frames,
    string when
  ) {
    var shown = motion.Motion!.Clips;
    Assert.Equal(frames.Keys.Order(), shown.Select(c => c.Clip).Order());
    foreach (var clip in shown)
      Assert.True(
        Math.Abs(frames[clip.Clip] - clip.Frame) < 0.01f,
        $"{when}: {clip.Clip} shows frame {clip.Frame}, not {frames[clip.Clip]}"
      );
    game.Pose(frames);
    foreach (string part in Parts) {
      Matrix4x4 drawn = motion.PoseOf(part);
      foreach (Vector3 point in Points) {
        Vector3 expected = game.Place(part.Split('/')[^1], point);
        Vector3 at = Vector3.Transform(point, drawn);
        Assert.True(
          Vector3.Distance(expected, at) < 0.01f,
          $"{when}: the animator puts {part} {point} at {expected}, we at {at}"
        );
      }
    }
  }

  // Fails when the layer draws another set of parts for a stage, leaves a part in the still body too or draws none
  // of it (mutant: `motion.Drive` removed from the entity's Initialize).
  [Theory]
  [InlineData(0, 0)]
  [InlineData(4, 2)]
  [InlineData(8, 10)]
  public void The_chunk_and_the_layer_share_the_built_stages(
    int completed,
    int moving
  ) {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand(completed);
    ChargeDoorClipTests.Watch(rig.World);
    ClientTwin twin = ClientTwin.Stand(rig.World, rig.Fire)[0];
    twin.Frames(Dt, 3);
    DrawnCell cell = DrawnCell.Of(twin);
    twin.Frames(Dt, 3);
    BEBehaviorMotion motion = Layer(twin);
    Shape shape = ExMeshCache.LoadShape(
      rig.World.ClientApi,
      ExMeshCache.ShapePathOf(rig.Block)
    )!;
    rig.World.ClientApi.Tesselator.TesselateShape(
      rig.Block,
      shape,
      out MeshData built,
      selectiveElements: rig.Fire.GetBehavior<ExRightClickConstructable>()!.shape!.SelectiveElements
    );

    Assert.Equal(
      Parts.Take(moving).Order(),
      motion.Shown!.Parts.Select(p => p.Path).Order()
    );
    PooledMesh body = cell.Meshes[0];
    Assert.False(body.FromBlock);
    Assert.Equal(
      built.VerticesCount,
      body.Mesh.VerticesCount + motion.Parts.Sum(p => p.Mesh.VerticesCount)
    );
  }

  private static void Throw(
    Dictionary<string, float> thrown,
    string what,
    bool open
  ) {
    string clip = what + (open ? "open" : "closed");
    if (thrown.ContainsKey(clip))
      return;
    thrown.Remove(what + (open ? "closed" : "open"), out float at);
    thrown[clip] = Last(clip) - at;
  }

  private static float Last(string clip) =>
    clip.StartsWith("cock", StringComparison.Ordinal) ? 10f : 29f;

  private static readonly Vector3[] Points =
  [
    Vector3.Zero,
    new(16, 0, 0),
    new(0, 16, 0),
    new(0, 0, 16),
  ];

  // The game's animator over the fire's shape, stood at named frames.
  private sealed class Animated {
    private readonly Shape _shape;
    private ClientAnimator _animator = null!;
    private readonly IDictionary<string, ShapeElement> _elements;

    internal Animated(HollowFireBlockTests.Rig rig) {
      AssetLocation path = ExMeshCache.ShapePathOf(rig.Block);
      Shape shape = ExMeshCache.LoadShape(rig.World.ClientApi, path)!.Clone();
      _shape = shape;
      _elements = shape.CollectAndResolveReferences(null, path.ToString());
      shape.ResolveAndFindJoints(
        null,
        path.ToString(),
        (Dictionary<string, ShapeElement>)_elements
      );
    }

    internal void Pose(Dictionary<string, float> frames) {
      var playing = frames.Keys.ToDictionary(
        clip => clip,
        clip =>
          new AnimationMetaData {
            Code = clip,
            Animation = clip,
            AnimationSpeed = 0,
          }.Init()
      );
      _animator = new ClientAnimator(
        () => 1,
        _shape.Animations,
        _shape.Elements,
        _shape.JointsById
      );
      _animator.OnFrame(playing, 0f);
      foreach ((string clip, float frame) in frames) {
        _animator.GetAnimationState(clip).BlendedWeight = 1f;
        _animator.GetAnimationState(clip).CurrentFrame = frame;
      }
      _animator.OnFrame(playing, 0f);
    }

    // Where the element's pose puts a point given in voxels.
    internal Vector3 Place(string element, Vector3 point) {
      ElementPose pose = All(_animator.RootPoses)
        .First(p => p.ForElement == _elements[element]);
      Matrix4x4 m =
        Matrix(_elements[element].inverseModelTransform!)
        * Matrix(pose.AnimModelMatrix);
      return Vector3.Transform(point / 16f, m) * 16f;
    }
  }

  private static IEnumerable<ElementPose> All(List<ElementPose>? poses) =>
    (poses ?? []).SelectMany(p => All(p.ChildElementPoses).Prepend(p));

  private static Matrix4x4 Matrix(float[] m) =>
    new(
      m[0],
      m[1],
      m[2],
      m[3],
      m[4],
      m[5],
      m[6],
      m[7],
      m[8],
      m[9],
      m[10],
      m[11],
      m[12],
      m[13],
      m[14],
      m[15]
    );
}
