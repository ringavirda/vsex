using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every clip of iiex's shipped shapes puts each keyed element where the game's own animator
/// puts it, at every whole and half frame, measured at the element's far corner.</summary>
public class MotionPoseLaw(ITestOutputHelper output) {
  /// <summary>Voxels the two may stand apart.</summary>
  private const float Tolerance = 0.01f;

  // Fails when a half frame is posed as the whole frame before it, or the pose leaves any other rule of the
  // game's animator that a shipped clip uses.
  [Fact]
  public void Every_clip_stands_where_the_games_animator_puts_it() {
    int shapes = 0,
      clips = 0;
    var findings = new List<string>();
    foreach (
      string file in LoopingAnimations.ShapeFiles(RepoPaths.Assets("iiex"))
    ) {
      Shape shape = JsonUtil.ToObject<Shape>(
        File.ReadAllText(Path.Combine(RepoPaths.Root, file)),
        "iiex"
      );
      if (shape.Animations is not { Length: > 0 })
        continue;
      shapes++;
      clips += shape.Animations.Length;
      // Read before the game resolves the shape in place.
      Compare(file, shape, ShapeMotion.From(shape), findings);
    }
    output.WriteLine($"{shapes} shapes, {clips} clips");

    Premise.NotEmpty(Enumerable.Range(0, clips), "shipped clips");
    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  // Fails when the comparison passes a motion that stands elsewhere than the game's animator.
  [Fact]
  [PlantedDefect(typeof(MotionPoseLaw), nameof(Compare))]
  public void A_motion_read_from_other_keys_is_reported() {
    static Shape Arm(int lift) =>
      JsonUtil.ToObject<Shape>(
        $$"""
        {
          "elements": [ { "name": "Arm", "from": [0, 0, 0], "to": [4, 1, 1] } ],
          "animations": [ { "code": "lift", "quantityframes": 4, "keyframes": [
            { "frame": 0, "elements": { "Arm": { "offsetX": 0, "offsetY": 0, "offsetZ": 0 } } },
            { "frame": 2, "elements": { "Arm": { "offsetX": 0, "offsetY": {{lift}}, "offsetZ": 0 } } }
          ] } ]
        }
        """,
        "iiex"
      );
    var findings = new List<string>();

    Compare("arm", Arm(2), ShapeMotion.From(Arm(3)), findings);

    Assert.StartsWith(
      "arm: Arm in 'lift' at frame 0.5:",
      Assert.Single(findings)
    );
  }

  /// <summary>Adds the first frame of each clip and element at which <paramref name="motion"/> and the
  /// game's animator on <paramref name="shape"/> differ; <paramref name="shape"/> is resolved in place.</summary>
  public static void Compare(
    string file,
    Shape shape,
    ShapeMotion motion,
    List<string> findings
  ) {
    Dictionary<string, ShapeElement> elements =
      shape.CollectAndResolveReferences(null, file);
    shape.CacheInvTransforms();
    shape.ResolveAndFindJoints(null, file, elements);

    string[] keyed =
    [
      .. shape
        .Animations.SelectMany(a => a.KeyFrames)
        .SelectMany(k => k.Elements.Keys)
        .Distinct()
        .Where(elements.ContainsKey),
    ];
    foreach (Animation clip in shape.Animations) {
      var animator = new ClientAnimator(
        () => 1,
        shape.Animations,
        shape.Elements,
        shape.JointsById
      );
      // Speed 0 leaves the frame where it is set here.
      var held = new Dictionary<string, AnimationMetaData> {
        [clip.Code] = new AnimationMetaData {
          Code = clip.Code,
          Animation = clip.Code,
          AnimationSpeed = 0,
          BlendMode = EnumAnimationBlendMode.Add,
        }.Init(),
      };
      animator.OnFrame(held, 0f);
      RunningAnimation running = animator.GetAnimationState(clip.Code);
      Dictionary<ShapeElement, ElementPose> poses = All(animator.RootPoses)
        .ToDictionary(p => p.ForElement);
      var differing = new HashSet<string>();
      for (int half = 0; half < clip.QuantityFrames * 2; half++) {
        float frame = half / 2f;
        running.CurrentFrame = frame;
        running.BlendedWeight = 1;
        animator.OnFrame(held, 0f);
        Assert.Equal(1, animator.ActiveAnimationCount);
        MotionState state = MotionState.At(clip.Code, frame);

        foreach (string name in keyed) {
          ShapeElement element = elements[name];
          Matrix4x4 inverse = Matrix(element.inverseModelTransform!);
          Assert.True(Matrix4x4.Invert(inverse, out Matrix4x4 rest));
          Vector3 corner = Vector3.Transform(FarCorner(element), rest);
          Vector3 expected =
            Vector3.Transform(
              corner,
              inverse * Matrix(poses[element].AnimModelMatrix)
            ) * 16f;
          Vector3 ours = Vector3.Transform(
            corner * 16f,
            motion.Pose(state, name)
          );
          if (
            Vector3.Distance(expected, ours) > Tolerance
            && differing.Add(name)
          )
            findings.Add(
              $"{file}: {name} in '{clip.Code}' at frame {frame}: the game {expected}, we {ours}"
            );
        }
      }
    }
  }

  /// <summary>The corner of <paramref name="element"/> opposite its <c>From</c>, in the element's own
  /// frame, blocks.</summary>
  internal static Vector3 FarCorner(ShapeElement element) =>
    new(
      (float)(element.To![0] - element.From![0]) / 16f,
      (float)(element.To[1] - element.From[1]) / 16f,
      (float)(element.To[2] - element.From[2]) / 16f
    );

  internal static IEnumerable<ElementPose> All(List<ElementPose>? poses) =>
    (poses ?? []).SelectMany(p => All(p.ChildElementPoses).Prepend(p));

  internal static Matrix4x4 Matrix(float[] m) =>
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
