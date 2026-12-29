using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling hearth and damper on the motion layer: the poses they draw against the game's animator
/// run on the same clock.</summary>
public class PuddlingMotionTests {
  private const float Dt = 1f / 60f;

  private static readonly string[] Door =
  [
    "Stage9/Lever",
    "Stage10/Door",
    "Stage10/Door/SmallDoor",
    "Stage10/Chain",
    "Stage10/HandChain",
  ];

  internal static readonly Vector3[] Points =
  [
    Vector3.Zero,
    new(16, 0, 0),
    new(0, 16, 0),
    new(0, 0, 16),
  ];

  private static readonly string[] DamperParts =
  [
    "ChimneyCap",
    "Lever",
    "Link",
  ];

  // Fails when a throw of a machine is keyed otherwise than the throw back, so a turn between them jumps.
  [Theory]
  [InlineData("puddlinghearth")]
  [InlineData("puddlingtop")]
  [InlineData("coldblasttop")]
  [InlineData("cupolatop")]
  public void The_two_throws_mirror_each_other(string file) =>
    Assert.Empty(ClipLaws.Mirrored(Read(file), "open", "closed"));

  // Fails when a leaf is drawn at another frame than the animator's, or a leaf caught mid swing jumps.
  [Fact]
  public void The_main_door_is_drawn_as_the_animator_swung_it() {
    using var world = new TestWorld();
    var (furnace, twin) = ChargeDoorClipTests.ColdHearth(world);
    var game = new Game("puddlinghearth");
    game.Rest("closed");
    Run(twin, game, Door, 100);

    furnace.ToggleMain();
    twin.Sync();
    game.Throw("open", "closed");
    float swing = Run(twin, game, Door, 100);

    furnace.ToggleMain();
    twin.Sync();
    game.Throw("closed", "open");
    swing = Math.Max(swing, Run(twin, game, Door, 100));

    furnace.ToggleMain();
    twin.Sync();
    game.Throw("open", "closed");
    Run(twin, game, Door, 20);
    TurnsBack(
      twin,
      Door,
      () => {
        furnace.ToggleMain();
        twin.Sync();
      },
      swing
    );
    Arrived(twin, "puddlinghearth", "closed", Door);
  }

  // Fails when the small door comes in or goes out at another rate than the animator eased it.
  [Fact]
  public void The_small_door_is_drawn_as_the_animator_swung_it() {
    using var world = new TestWorld();
    var (furnace, twin) = ChargeDoorClipTests.ColdHearth(world);
    var game = new Game("puddlinghearth");
    game.Rest("closed");
    Run(twin, game, Door, 100);

    furnace.ToggleSmall();
    twin.Sync();
    game.Start("open-small");
    Run(twin, game, Door, 120);

    furnace.ToggleSmall();
    twin.Sync();
    game.Stop("open-small");
    // The shutting fade runs on the game's clock and may stand half a frame off it.
    Run(twin, game, Door, 120, 0.02f);
  }

  // Fails when a bar held in the hole strikes at another rate or weight than the animator played it, or is not
  // taken into the drawn parts.
  [Theory]
  [InlineData(false, "rabbling", "Rabble")]
  [InlineData(true, "paddle", "Paddle")]
  public void A_held_bar_strokes_as_the_animator_played_it(
    bool drawingOut,
    string clip,
    string bar
  ) {
    using var world = new TestWorld();
    var (furnace, twin) = ChargeDoorClipTests.ColdHearth(world);
    var game = new Game("puddlinghearth");
    twin.Frames(Dt, 60);

    if (drawingOut)
      furnace.BeginDraw("one");
    else
      furnace.HoldWork(false);
    twin.Sync();
    game.Start(clip);
    // The first stroke, up to where the game's clip reaches its end; on the game's clock, within half a frame.
    Run(twin, game, ["Tools/" + bar], 75, 0.02f);

    Assert.Contains(
      twin.Twin.GetBehavior<BEBehaviorMotion>()!.Shown!.Parts,
      p => p.Path == "Tools/" + bar
    );
  }

  // Fails when the damper is thrown over another time than the animator threw it, or a throw caught mid way
  // jumps.
  [Fact]
  public void The_damper_is_drawn_as_the_animator_threw_it() {
    using var world = new TestWorld();
    ChargeDoorClipTests.ColdHearth(world);
    ExBlockDef def = BlockPuddlingTop.Definitions("iiex").Single();
    Block block = world.DefineBlock(def, DefinitionCodes.Expand(def).First());
    var pos = new BlockPos(20, 64, 0);
    world.Accessor.SetBlock(block.Id, pos);
    var damper = (BlockEntityPuddlingTop)world.GetBlockEntity(pos)!;
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          damper.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).CurrentCompletedStage =
      damper
        .GetBehavior<ExRightClickConstructable>()!
        .Construction.Stages.Length - 1;
    ClientTwin twin = ClientTwin.Stand(world, damper)[0];
    var game = new Game("puddlingtop");
    game.Rest("closed");
    Run(twin, game, DamperParts, 100);

    damper.Toggle();
    twin.Sync();
    game.Throw("open", "closed");
    float swing = Run(twin, game, DamperParts, 100);

    damper.Toggle();
    twin.Sync();
    game.Throw("closed", "open");
    swing = Math.Max(swing, Run(twin, game, DamperParts, 100));

    damper.Toggle();
    twin.Sync();
    game.Throw("open", "closed");
    Run(twin, game, DamperParts, 20);
    TurnsBack(
      twin,
      DamperParts,
      () => {
        damper.Toggle();
        twin.Sync();
      },
      swing
    );
    Arrived(twin, "puddlingtop", "closed", DamperParts);
  }

  /// <returns>The furthest a point of the parts moved between two of the frames, in voxels.</returns>
  internal static float Run(
    ClientTwin twin,
    Game game,
    string[] parts,
    int frames,
    float tolerance = 0.01f
  ) {
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    Vector3[] was = Places(motion, parts);
    float furthest = 0f;
    for (int i = 0; i < frames; i++) {
      twin.Frames(Dt, 1);
      game.Step();
      foreach (string part in parts) {
        Matrix4x4 expected = game.Pose(part.Split('/')[^1]);
        Matrix4x4 drawn = motion.PoseOf(part);
        foreach (Vector3 point in Points) {
          Vector3 wanted = Vector3.Transform(point, expected);
          Vector3 at = Vector3.Transform(point, drawn);
          Assert.True(
            Vector3.Distance(wanted, at) < tolerance,
            $"{part} at frame {i}: the animator puts {point} at {wanted}, we at {at}"
          );
        }
      }
      Vector3[] now = Places(motion, parts);
      furthest = Math.Max(furthest, Moved(was, now));
      was = now;
    }
    return furthest;
  }

  // Turns a throw back: in no frame, the turn's own included, may a point move further than in the swing left to
  // run.
  internal static void TurnsBack(
    ClientTwin twin,
    string[] parts,
    Action turn,
    float swing
  ) {
    BEBehaviorMotion motion = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    Vector3[] was = Places(motion, parts);
    turn();
    for (int i = 0; i < 100; i++) {
      twin.Frames(Dt, 1);
      Vector3[] now = Places(motion, parts);
      float moved = Moved(was, now);
      Assert.True(
        moved < swing + 0.02f,
        $"a point moved {moved} voxels at frame {i} of the turn, {swing} in the swing"
      );
      was = now;
    }
  }

  // The parts stand on the last frame of a clip.
  internal static void Arrived(
    ClientTwin twin,
    string file,
    string clip,
    string[] parts,
    string folder = "furnace"
  ) {
    var game = new Game(file, folder);
    game.Rest(clip);
    Run(twin, game, parts, 1);
  }

  private static Vector3[] Places(BEBehaviorMotion motion, string[] parts) =>
    [
      .. parts.SelectMany(part =>
      {
        Matrix4x4 pose = motion.PoseOf(part);
        return Points.Select(p => Vector3.Transform(p, pose));
      }),
    ];

  private static float Moved(Vector3[] from, Vector3[] to) =>
    from.Zip(to, Vector3.Distance).Max();

  private static Shape Read(string file, string folder = "furnace") =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", folder, file + ".json")
      )
    )!;

  // The game's animator over a shape, fed the clips as the hearth and damper once ran them.
  internal sealed class Game {
    private readonly ClientAnimator _animator;
    private readonly IDictionary<string, ShapeElement> _elements;
    private readonly Dictionary<string, AnimationMetaData> _playing = [];

    // The frame of each clip thrown by hand, moved on each step.
    private readonly Dictionary<string, float> _thrown = [];

    internal Game(string file, string folder = "furnace") {
      Shape shape = Read(file, folder);
      _elements = shape.CollectAndResolveReferences(null, file);
      shape.ResolveAndFindJoints(
        null,
        file,
        (Dictionary<string, ShapeElement>)_elements
      );
      _animator = new ClientAnimator(
        () => 1,
        shape.Animations,
        shape.Elements,
        shape.JointsById
      );
    }

    // One clip in, the other off, run to the end at 30 frames a second whatever the animator's own clock says.
    internal void Throw(string clip, string other) {
      _playing.Remove(other);
      _thrown.Remove(other);
      _playing.Remove(clip);
      Add(clip, 0.001f, 6000f);
      _thrown[clip] = 0f;
    }

    // A clip standing on its last frame.
    internal void Rest(string clip) {
      Add(clip, 0.001f, 6000f);
      _thrown[clip] = 29f;
    }

    internal void Start(string clip) => Add(clip, 1.5f, 6f);

    internal void Stop(string clip) => _playing.Remove(clip);

    internal void Step() {
      foreach (string clip in _thrown.Keys.ToList())
        _thrown[clip] = Math.Min(29f, _thrown[clip] + 30f * Dt);
      Hold();
      _animator.OnFrame(_playing, Dt);
      Hold();
      _animator.OnFrame(_playing, 0f);
    }

    internal Matrix4x4 Pose(string element) {
      ElementPose pose = All(_animator.RootPoses)
        .First(p => p.ForElement == _elements[element]);
      // voxels in, voxels out
      return Matrix4x4.CreateScale(1f / 16f)
        * Matrix(_elements[element].inverseModelTransform!)
        * Matrix(pose.AnimModelMatrix)
        * Matrix4x4.CreateScale(16f);
    }

    private void Add(string clip, float speed, float ease) =>
      _playing[clip] = new AnimationMetaData {
        Code = clip,
        Animation = clip,
        AnimationSpeed = speed,
        EaseInSpeed = ease,
        EaseOutSpeed = ease,
      }.Init();

    private void Hold() {
      foreach (var (clip, frame) in _thrown)
        if (_animator.GetAnimationState(clip) is { } state) {
          state.CurrentFrame = frame;
          state.EasingFactor = 1f;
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
}
