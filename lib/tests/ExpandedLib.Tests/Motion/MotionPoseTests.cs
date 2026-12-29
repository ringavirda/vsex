using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Motion;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Motion;

/// <summary>Where a shape's clips put its elements, worked by hand on a plain arm and checked against the game's own
/// animator on a shape with every kind of key.</summary>
public sealed class MotionPoseTests {
  // An arm along x with a hand 10 voxels out, nothing turned at rest.
  private const string Plain = """
    {
      "elements": [
        {
          "name": "Arm", "from": [0, 0, 0], "to": [10, 1, 1],
          "children": [ { "name": "Hand", "from": [10, 0, 0], "to": [11, 1, 1] } ]
        },
        { "name": "Post", "from": [3, 0, 5], "to": [4, 9, 6], "rotationOrigin": [1, 2, 3], "rotationY": 33 }
      ],
      "animations": [
        {
          "code": "Reach", "quantityframes": 8,
          "keyframes": [
            { "frame": 0, "elements": {
              "Arm": { "rotationX": 0, "rotationY": 0, "rotationZ": 0 },
              "Hand": { "offsetX": 0, "offsetY": 0, "offsetZ": 0 } } },
            { "frame": 4, "elements": {
              "Arm": { "rotationX": 0, "rotationY": 0, "rotationZ": 90 },
              "Hand": { "offsetX": 2, "offsetY": 0, "offsetZ": 0 } } }
          ]
        },
        {
          "code": "lift", "quantityframes": 8,
          "keyframes": [
            { "frame": 2, "elements": { "Arm": { "offsetX": 0, "offsetY": 0, "offsetZ": 0 } } },
            { "frame": 6, "elements": { "Arm": { "offsetX": 0, "offsetY": 8, "offsetZ": 0 } } }
          ]
        },
        {
          "code": "spin", "quantityframes": 8,
          "keyframes": [
            { "frame": 0, "elements": { "Arm": { "rotationZ": 350, "rotShortestDistanceZ": true } } },
            { "frame": 4, "elements": { "Arm": { "rotationZ": 10, "rotShortestDistanceZ": true } } }
          ]
        },
        {
          "name": "Push Out", "quantityframes": 8,
          "keyframes": [ { "frame": 0, "elements": { "Arm": { "offsetX": 6 }, "Gone": { "offsetX": 1 } } } ]
        },
        {
          "code": "swell", "quantityframes": 8,
          "keyframes": [ { "frame": 0, "elements": { "Arm": { "stretchY": 2 } } } ]
        }
      ]
    }
    """;

  // An arm and its hand, each carried 8 voxels along x by a clip of its own.
  private const string Carried = """
    {
      "elements": [
        {
          "name": "Arm", "from": [0, 0, 0], "to": [2, 2, 2],
          "children": [ { "name": "Hand", "from": [2, 0, 0], "to": [4, 2, 2] } ]
        }
      ],
      "animations": [
        {
          "code": "carry", "quantityframes": 8,
          "keyframes": [
            { "frame": 0, "elements": { "Arm": { "offsetX": 0 } } },
            { "frame": 4, "elements": { "Arm": { "offsetX": 8 } } }
          ]
        },
        {
          "code": "reach", "quantityframes": 8,
          "keyframes": [
            { "frame": 0, "elements": { "Hand": { "offsetX": 0 } } },
            { "frame": 4, "elements": { "Hand": { "offsetX": 8 } } }
          ]
        }
      ]
    }
    """;

  // Fails when the clips of a parent and its child are measured one at a time.
  [Fact]
  public void A_swept_box_adds_what_each_clip_takes_the_part() {
    ShapeMotion motion = ShapeMotion.From(
      JsonConvert.DeserializeObject<Shape>(Carried)!
    );

    Cuboidf swept = motion.Swept(
      new Cuboidf(0.125f, 0f, 0f, 0.25f, 0.125f, 0.125f),
      "Arm/Hand",
      [
        [MotionState.At("carry", 0f), MotionState.At("carry", 4f)],
        [MotionState.At("reach", 0f), MotionState.At("reach", 4f)],
      ]
    );

    Assert.Equal(1.25f, swept.X2, 4);
    Assert.Equal(0.125f, swept.X1, 4);
  }

  // Fails when an element moved by two sources keeps only the farther of them.
  [Fact]
  public void A_swept_box_adds_two_sources_that_move_one_element() {
    ShapeMotion motion = ShapeMotion.From(
      JsonConvert.DeserializeObject<Shape>(Carried)!
    );
    List<MotionState> carry =
    [
      MotionState.At("carry", 0f),
      MotionState.At("carry", 4f),
    ];

    Cuboidf swept = motion.Swept(
      new Cuboidf(0f, 0f, 0f, 0.125f, 0.125f, 0.125f),
      "Arm",
      [carry, carry]
    );

    Assert.Equal(1.125f, swept.X2, 4);
  }

  // Keys that skip keyframes, a first key past frame 0, turned and scaled elements, a name used twice.
  private const string Machine = """
    {
      "elements": [
        {
          "name": "Base", "from": [2, 0, 2], "to": [14, 4, 14], "rotationY": 20,
          "children": [
            {
              "name": "Arm", "from": [1, 6, 0], "to": [3, 12, 2], "rotationOrigin": [1, 2, 3], "rotationX": 15,
              "children": [
                {
                  "name": "Hand", "from": [4, 1, 0.5], "to": [6, 3, 2], "rotationOrigin": [5, 1, 1],
                  "rotationZ": 30, "scaleY": 1.5,
                  "children": [ { "name": "Nail", "from": [1, 1, 1], "to": [2, 2, 2], "rotationY": -40 } ]
                }
              ]
            },
            { "name": "Twin", "from": [0, 9, 0], "to": [1, 10, 1], "rotationX": 70 }
          ]
        },
        { "name": "Twin", "from": [7, 1, 3], "to": [8, 2, 4], "rotationOrigin": [8, 0, 0] }
      ],
      "animations": [
        {
          "code": "swing", "quantityframes": 20,
          "keyframes": [
            { "frame": 4, "elements": {
              "Arm": { "rotationX": 10, "rotationY": 0, "rotationZ": -25 },
              "Hand": { "stretchX": 1, "stretchY": 1.25, "stretchZ": 0.5 } } },
            { "frame": 9, "elements": {
              "Arm": { "offsetX": 1, "offsetY": -3, "offsetZ": 0.5 },
              "Hand": { "offsetX": 0, "offsetY": 2, "offsetZ": 0 },
              "Twin": { "rotationX": 0, "rotationY": 80, "rotationZ": 0 } } },
            { "frame": 15, "elements": {
              "Arm": { "rotationX": 60, "rotationY": 35, "rotationZ": 5 },
              "Hand": { "offsetX": 3, "offsetY": -1, "offsetZ": 1, "stretchX": 2, "stretchY": 1, "stretchZ": 1 } } }
          ]
        },
        {
          "code": "spin", "quantityframes": 12,
          "keyframes": [
            { "frame": 0, "elements": {
              "Arm": { "rotationX": 340, "rotationY": 10, "rotationZ": 200,
                "rotShortestDistanceX": true, "rotShortestDistanceY": true, "rotShortestDistanceZ": true },
              "Hand": { "rotationX": 0, "rotationY": 350, "rotationZ": 0, "rotShortestDistanceY": true,
                "stretchX": 1, "stretchY": 1, "stretchZ": 1 } } },
            { "frame": 3, "elements": { "Hand": { "stretchX": 1, "stretchY": 2, "stretchZ": 1 } } },
            { "frame": 7, "elements": {
              "Arm": { "rotationX": 20, "rotationY": 300, "rotationZ": 10,
                "rotShortestDistanceX": true, "rotShortestDistanceY": true, "rotShortestDistanceZ": true },
              "Hand": { "rotationX": 0, "rotationY": 15, "rotationZ": 0, "rotShortestDistanceY": true } } }
          ]
        },
        {
          "code": "hold", "quantityframes": 10, "onAnimationEnd": "Hold",
          "keyframes": [
            { "frame": 0, "elements": { "Hand": { "offsetX": 0, "offsetY": 0, "offsetZ": 0 } } },
            { "frame": 9, "elements": { "Hand": { "offsetX": 0, "offsetY": 5, "offsetZ": 0 } } }
          ]
        },
        {
          "code": "inner", "version": 1, "quantityframes": 6,
          "keyframes": [
            { "frame": 0, "elements": {
              "Arm": { "rotationX": 0, "rotationY": 0, "rotationZ": 0 },
              "Hand": { "stretchX": 1, "stretchY": 1, "stretchZ": 1 } } },
            { "frame": 3, "elements": {
              "Arm": { "rotationX": 0, "rotationY": 50, "rotationZ": 20 },
              "Hand": { "stretchX": 1, "stretchY": 3, "stretchZ": 1 } } }
          ]
        }
      ]
    }
    """;

  private static readonly ShapeMotion Arm = ShapeMotion.From(Read(Plain));

  internal static Shape Read(string json) =>
    JsonConvert.DeserializeObject<Shape>(json)!;

  internal static Shape PlainShape() => Read(Plain);

  private static void At(Vector3 expected, Vector3 rest, Matrix4x4 pose) {
    Vector3 at = Vector3.Transform(rest, pose);
    Assert.True(
      Vector3.Distance(expected, at) < 0.001f,
      $"expected {expected}, stands at {at}"
    );
  }

  #region By hand

  // Fails when the parent's pose is left out (mutant: the loop ends after the element itself).
  [Fact]
  public void An_element_rides_on_its_parents_pose() =>
    At(
      new Vector3(0, 12, 0),
      new Vector3(10, 0, 0),
      Arm.Pose(MotionState.At("Reach", 4), "Hand")
    );

  // Fails when what follows the last key holds instead of running toward the first (mutant: t = 0 past the last key).
  [Theory]
  [InlineData(4, 4)]
  [InlineData(6, 8)]
  [InlineData(7, 6)]
  [InlineData(0, 4)]
  [InlineData(1, 2)]
  public void A_clip_runs_from_its_last_key_to_its_first(
    float frame,
    float height
  ) =>
    At(
      new Vector3(0, height, 0),
      Vector3.Zero,
      Arm.Pose(MotionState.At("lift", frame), "Arm")
    );

  // Fails when rotShortestDistance is not read (mutant: 350 to 10 passes 180).
  [Fact]
  public void A_turn_marked_shortest_takes_the_shorter_way() =>
    At(
      new Vector3(10, 0, 0),
      new Vector3(10, 0, 0),
      Arm.Pose(MotionState.At("spin", 2), "Arm")
    );

  // Fails when the weight is ignored, or not clamped to 0..1.
  [Theory]
  [InlineData(0.5f, 0.25f, 1.5f, 4f)]
  [InlineData(3f, -2f, 0f, 8f)]
  public void Clips_add_up_by_weight(
    float lift,
    float push,
    float x,
    float y
  ) =>
    At(
      new Vector3(x, y, 0),
      Vector3.Zero,
      Arm.Pose(
        new MotionState([
          new MotionClip("lift", 6, lift),
          new MotionClip("push out", 0, push),
        ]),
        "Arm"
      )
    );

  // Fails when a frame outside the clip is not wrapped round it.
  [Theory]
  [InlineData(12)]
  [InlineData(-4)]
  public void A_frame_outside_the_clip_wraps_round_it(float frame) =>
    At(
      new Vector3(0, 4, 0),
      Vector3.Zero,
      Arm.Pose(MotionState.At("lift", frame), "Arm")
    );

  // Fails when one of two offsets on an element is dropped, or the shift is taken after the turn.
  [Fact]
  public void Offsets_come_on_top_and_add_up() =>
    At(
      new Vector3(-9, 1, 0),
      new Vector3(1, 0, 0),
      Arm.Pose(
        new MotionState(
          [new MotionClip("lift", 6)],
          [
            new MotionOffset("Arm", new Vector3(0, 0, 60), Vector3.Zero),
            new MotionOffset("Arm", new Vector3(0, 0, 30), Vector3.UnitY),
          ]
        ),
        "Arm"
      )
    );

  // Fails when an axis a key leaves out is read as zero stretch.
  [Fact]
  public void An_axis_a_key_leaves_out_stays_at_rest() =>
    At(
      new Vector3(5, 6, 7),
      new Vector3(5, 3, 7),
      Arm.Pose(MotionState.At("swell", 0), "Arm")
    );

  // Fails when a clip is looked up by its exact case, or one with no code by anything but its name.
  [Theory]
  [InlineData("reach")]
  [InlineData("PUSH OUT")]
  public void A_clip_answers_in_any_case(string clip) =>
    Assert.NotEqual(
      Matrix4x4.Identity,
      Arm.Pose(MotionState.At(clip, 2), "Arm")
    );

  // Fails when an untouched element runs through its own rest matrices, which rounds.
  [Theory]
  [InlineData("Reach")]
  [InlineData("nosuchclip")]
  public void An_untouched_element_stands_exactly_at_rest(string clip) =>
    Assert.Equal(Matrix4x4.Identity, Arm.Pose(MotionState.At(clip, 3), "Post"));

  // Fails when a clip the shape has not is refused as an unknown element is.
  [Fact]
  public void An_unknown_clip_counts_as_rest() =>
    Assert.Equal(
      Matrix4x4.Identity,
      Arm.Pose(MotionState.At("nosuchclip", 3), "Hand")
    );

  // Fails when an unknown name is taken as untouched, in the question or in an offset.
  [Fact]
  public void An_unknown_element_is_refused_by_name() {
    var asked = Assert.Throws<ArgumentException>(() =>
      Arm.Pose(MotionState.At("Reach", 0), "Elbow")
    );
    var offset = Assert.Throws<ArgumentException>(() =>
      Arm.Pose(
        new MotionState(
          [],
          [new MotionOffset("Wrist", Vector3.Zero, Vector3.Zero)]
        ),
        "Arm"
      )
    );

    Assert.Contains("'Elbow'", asked.Message);
    Assert.Contains("'Wrist'", offset.Message);
  }

  #endregion

  #region Against the game

  // Fails when a clip's last frame does not hold (hold), the version is ignored (inner), the shorter way is read off
  // the rotation key alone (spin), or the first of two elements with one name takes the keys (swing).
  [Theory]
  [InlineData("swing")]
  [InlineData("spin")]
  [InlineData("hold")]
  [InlineData("inner")]
  public void A_clip_stands_where_the_games_animator_puts_it(string clip) {
    var game = new Game();
    int frames = game
      .Shape.Animations.Single(a => a.Code == clip)
      .QuantityFrames;
    for (float frame = 0; frame < frames; frame += 0.5f)
      game.Same(new MotionState([new MotionClip(clip, frame)]));
  }

  // Fails when the weight is ignored, or taken on a turn that goes the shorter way.
  [Fact]
  public void Blended_clips_stand_where_the_games_animator_puts_them() {
    var game = new Game();
    for (float frame = 0; frame < 10; frame += 0.5f)
      game.Same(
        new MotionState([
          new MotionClip("swing", frame * 2, 0.35f),
          new MotionClip("spin", frame, 0.6f),
        ])
      );
  }

  // Fails when a turn on top is applied outside the element's own rotation.
  [Theory]
  [InlineData("swing")]
  [InlineData("inner")]
  public void A_turn_on_top_stands_where_the_games_animator_puts_it(
    string clip
  ) =>
    new Game().Same(
      new MotionState(
        [new MotionClip(clip, 2.5f)],
        [new MotionOffset("Arm", new Vector3(12, -34, 56), Vector3.Zero)]
      )
    );

  /// <summary>The fixture machine in the game's animator and in ours.</summary>
  private sealed class Game {
    private readonly Dictionary<string, ShapeElement> _elements;
    private readonly ClientAnimator _animator;
    private readonly ShapeMotion _motion = ShapeMotion.From(Read(Machine));

    internal Shape Shape { get; } = Read(Machine);

    internal Game() {
      _elements = Shape.CollectAndResolveReferences(null, "machine");
      Shape.ResolveAndFindJoints(null, "machine", _elements);
      _animator = new ClientAnimator(
        () => 1,
        Shape.Animations,
        Shape.Elements,
        Shape.JointsById
      );
    }

    /// <summary>Asserts every element of the shape stands alike in both, at a far corner on each axis.</summary>
    internal void Same(MotionState state) {
      // Speed 0 leaves the frame and the weight as they are set here.
      var held = state.Clips.ToDictionary(
        c => c.Clip,
        c =>
          new AnimationMetaData {
            Code = c.Clip,
            Animation = c.Clip,
            AnimationSpeed = 0,
            BlendMode = EnumAnimationBlendMode.Add,
          }.Init()
      );
      _animator.OnFrame(held, 0f);
      foreach (MotionClip clip in state.Clips) {
        RunningAnimation running = _animator.GetAnimationState(clip.Clip);
        running.CurrentFrame = clip.Frame;
        running.BlendedWeight = clip.Weight;
      }
      foreach (MotionOffset offset in state.Offsets) {
        ElementPose pose = PoseOf(offset.Element);
        pose.degOffX = offset.Degrees.X;
        pose.degOffY = offset.Degrees.Y;
        pose.degOffZ = offset.Degrees.Z;
      }
      _animator.OnFrame(held, 0f);
      Assert.Equal(state.Clips.Count, _animator.ActiveAnimationCount);

      foreach ((string name, ShapeElement element) in _elements) {
        Matrix4x4 game =
          Matrix(element.inverseModelTransform!)
          * Matrix(PoseOf(name).AnimModelMatrix);
        Matrix4x4 ours = _motion.Pose(state, name);
        foreach (
          Vector3 point in new[]
          {
            Vector3.Zero,
            new Vector3(16, 0, 0),
            new Vector3(0, 16, 0),
            new Vector3(0, 0, 16),
          }
        ) {
          Vector3 expected = Vector3.Transform(point / 16f, game) * 16f;
          Vector3 at = Vector3.Transform(point, ours);
          Assert.True(
            Vector3.Distance(expected, at) < 0.001f,
            $"{name} in {string.Join(", ", state.Clips)}: the game puts {point} at {expected}, we at {at}"
          );
        }
      }
    }

    private ElementPose PoseOf(string name) =>
      All(_animator.RootPoses).Single(p => p.ForElement == _elements[name]);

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

  #endregion
}
