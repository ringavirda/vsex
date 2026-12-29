using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Testing;

/// <summary>What a client twin draws of its shape as posed now, read from its animator or, without one, from the
/// parts of its <see cref="BEBehaviorMotion"/>.</summary>
/// <param name="Roots">The shape's root elements.</param>
/// <param name="DrawnBy">The element paths the mesh holds; null for the whole shape.</param>
/// <param name="Model">The model matrix without its translation to the camera, from the origin cell's
/// corner.</param>
/// <param name="Matrices">16 entries a joint, translations in blocks; joint 0 stands still.</param>
/// <param name="Joint">The joint an element is drawn on.</param>
/// <param name="Names">Each joint above 0, named by the element that heads it.</param>
internal sealed record DriveDrawing(
  IReadOnlyList<ShapeElement> Roots,
  string[]? DrawnBy,
  float[] Model,
  float[] Matrices,
  System.Func<ShapeElement, int> Joint,
  Dictionary<int, string> Names
) {
  internal const string Neither =
    "is drawn by neither an animator nor motion parts, so its drive is not judged";

  /// <summary>As <see cref="ClientTwin.Stand"/>; a server with a <see cref="BEBehaviorMotion"/> has its twins
  /// stood on the game's tesselator, the chunk takes each motion twin's still body once, and each frame of any twin
  /// steps their motion.</summary>
  internal static ClientTwin[] Stand(
    TestWorld world,
    params BlockEntity[] servers
  ) {
    if (servers.All(s => s.GetBehavior<BEBehaviorMotion>() == null))
      return ClientTwin.Stand(world, servers);
    // Registered ahead of the twins, the renderer belongs to none of them; groups it has none of draw nothing.
    world.ClientApi.ObjectCache.Remove(MotionRenderer.CacheKey);
    MotionRenderer.For(world.ClientApi);
    bool tesselated = world.ClientTesselates;
    world.ClientTesselates = true;
    try {
      ClientTwin[] twins = ClientTwin.Stand(world, servers);
      // The parts reach the renderer the frame after the chunk takes the body.
      foreach (ClientTwin twin in twins)
        if (twin.Twin.GetBehavior<BEBehaviorMotion>() != null)
          DrawnCell.Of(twin);
      return twins;
    } finally {
      world.ClientTesselates = tesselated;
    }
  }

  /// <summary>What <paramref name="twin"/> draws now; null when it has neither an animator nor motion
  /// parts.</summary>
  internal static DriveDrawing? Of(TestWorld world, BlockEntity twin) {
    if (
      twin.GetBehavior<BEBehaviorAnimatable>()?.animUtil is { animator: { } animator } util
    )
      return new(
        [.. animator.RootPoses.Select(p => p.ForElement)],
        ConstructedAnimator.DrawnBy(util),
        DrivePorts.Model(twin),
        animator.TransformationMatrices,
        leaf => leaf.JointId,
        Joints(animator)
      );
    if (
      twin.GetBehavior<BEBehaviorMotion>()?.Shown
        is not { Parts.Count: > 0 } shown
      || ExMeshCache.LoadShape(
        world.ClientApi,
        ExMeshCache.ShapePathOf(twin.Block)
      )
        is not { } shape
    )
      return null;
    shape = shape.Clone();
    foreach (string name in shown.Hidden)
      shape.RemoveElementByName(name);

    var joints = new Dictionary<ShapeElement, int>(
      ReferenceEqualityComparer.Instance
    );
    var names = new Dictionary<int, string>();
    float[] matrices = new float[16 * (shown.Parts.Count + 1)];
    Put(matrices, 0, Matrix4x4.Identity);
    for (int i = 0; i < shown.Parts.Count; i++) {
      names[i + 1] = shown.Parts[i].Element;
      Put(matrices, i + 1, shown.Parts[i].Pose);
    }
    void Walk(ShapeElement[]? elements, string parent, int above) {
      foreach (ShapeElement element in elements ?? []) {
        string path = parent + element.Name;
        int own = above;
        for (int i = 0; i < shown.Parts.Count; i++)
          if (shown.Parts[i].Path == path)
            own = i + 1;
        joints[element] = own;
        Walk(element.Children, path + "/", own);
      }
    }
    Walk(shape.Elements, "", 0);

    CompositeShape drawn = twin.Block.Shape;
    float[] model = new float[16];
    Put(
      model,
      0,
      MotionPart.Turned(
        new Vec3f(drawn.rotateX, drawn.rotateY, drawn.rotateZ),
        new Vec3f(drawn.offsetX, drawn.offsetY, drawn.offsetZ)
      )
    );
    return new(
      shape.Elements,
      shown.Elements,
      model,
      matrices,
      leaf => joints[leaf],
      names
    );
  }

  // Row vectors by rows are the column vectors by columns the game's matrices are.
  private static void Put(float[] into, int at, Matrix4x4 m) =>
    new[]
    {
      m.M11,
      m.M12,
      m.M13,
      m.M14,
      m.M21,
      m.M22,
      m.M23,
      m.M24,
      m.M31,
      m.M32,
      m.M33,
      m.M34,
      m.M41,
      m.M42,
      m.M43,
      m.M44,
    }.CopyTo(into, 16 * at);

  /// <summary>Each joint above 0 the animator poses, named by the first element found on it.</summary>
  private static Dictionary<int, string> Joints(AnimatorBase animator) {
    var joints = new Dictionary<int, string>();
    void Visit(IEnumerable<ElementPose>? poses) {
      foreach (ElementPose pose in poses ?? []) {
        if (pose.ForElement is { JointId: > 0 } element)
          joints.TryAdd(element.JointId, element.Name);
        Visit(pose.ChildElementPoses);
      }
    }
    Visit(animator.RootPoses);
    return joints;
  }
}
