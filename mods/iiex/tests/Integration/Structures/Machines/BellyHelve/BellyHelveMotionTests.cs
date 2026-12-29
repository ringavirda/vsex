using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the belly helve's elements are drawn, from the shape and the motion layer's poses.</summary>
internal static class BellyHelvePoses {
  private static readonly Lazy<(
    Shape Shape,
    Dictionary<ShapeElement, string> Paths
  )> Loaded = new(Load);

  private static (Shape, Dictionary<ShapeElement, string>) Load() {
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "bellyhelve.json"
        )
      )
    )!;
    var elements = shape.CollectAndResolveReferences(null, "bellyhelve");
    shape.CacheInvTransforms();
    shape.ResolveAndFindJoints(
      null,
      "bellyhelve",
      elements,
      "CamRing",
      "Helve",
      "Hammer"
    );
    var paths = new Dictionary<ShapeElement, string>();
    void Walk(IEnumerable<ShapeElement>? level, string under) {
      foreach (ShapeElement element in level ?? []) {
        paths[element] = under + element.Name;
        Walk(element.Children, under + element.Name + "/");
      }
    }
    Walk(shape.Elements, "");
    return (shape, paths);
  }

  internal static ClientAnimator Animator(Shape shape) =>
    new(() => 1, shape.Animations, shape.Elements, shape.JointsById);

  internal static Shape Shape => Loaded.Value.Shape;

  internal static ShapeElement Element(string name) =>
    Loaded.Value.Paths.Keys.First(e => e.Name == name);

  internal static BEBehaviorMotion Motion(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorMotion>()!;

  /// <summary>The column-major matrix, in blocks, from the element's own frame to where it is drawn.</summary>
  internal static float[] Placed(ClientTwin twin, ShapeElement element) {
    Matrix4x4 pose = Motion(twin).PoseOf(Loaded.Value.Paths[element]);
    pose.Translation /= 16f;
    float[] model = Mat4f.Create();
    Mat4f.Invert(model, element.inverseModelTransform);
    float[] placed = Mat4f.Create();
    Mat4f.Mul(
      placed,
      [
        pose.M11,
        pose.M12,
        pose.M13,
        pose.M14,
        pose.M21,
        pose.M22,
        pose.M23,
        pose.M24,
        pose.M31,
        pose.M32,
        pose.M33,
        pose.M34,
        pose.M41,
        pose.M42,
        pose.M43,
        pose.M44,
      ],
      model
    );
    return placed;
  }

  /// <summary>Has the client make meshes; call before a twin stands.</summary>
  internal static void Tesselates(TestWorld world) =>
    MotionMills.Drawable(world);

  /// <summary>Has the chunk take the twin's still body, after which the parts reach the renderer.</summary>
  internal static void Draw(ClientTwin twin) => twin.DrawMotion();

  /// <summary>The client's atlas, so the work on the pad makes a mesh.</summary>
  internal static void StubWorkMesh(TestWorld world) {
    IBlockTextureAtlasAPI atlas = world.ClientApi.BlockTextureAtlas;
    atlas
      .GetPosition(Arg.Any<Block>(), Arg.Any<string>(), Arg.Any<bool>())
      .Returns(new TextureAtlasPosition { atlasTextureId = 1 });
    atlas.Size.Returns(new Size2i(1024, 1024));
  }
}

/// <summary>The belly helve on the motion layer: the poses it draws against the game's animator, the work it carries
/// and what it redraws.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelveMotionTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private const float Dt = 1f / 60f;
  private const float Speed = 1.745f;

  private sealed class SeededHelve : BlockEntityBellyHelve {
    // As the run turns: negative works a helve that faces s or w.
    public float RunRadS = Speed;

    protected override MpRunReading Run =>
      new(RunRadS, 0f) { DrawnSpeedRadS = RunRadS };
  }

  private ClientTwin Twin(bool propped, string facing = "n") {
    Block block = _world.World.GetBlock(
      new AssetLocation($"iiex:forming-bellyhelve-{facing}")
    );
    var helve = new SeededHelve {
      RunRadS = facing is "n" or "e" ? Speed : -Speed,
    };
    helve.CreateBehaviors(block, _world.World);
    _world.Place(shared.Cell(), block, helve);
    _world.Initialize(helve);
    var rcc = helve.GetBehavior<ExRightClickConstructable>()!;
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    tree.SetInt(
      "currentStage",
      ((ExRightClickConstruction)ReflectionHelpers.GetField(rcc, "rcc")!)
        .Stages
        .Length - 1
    );
    tree.RemoveAttribute("currentStageName");
    helve.FromTreeAttributes(tree, _world.World);
    if (!propped)
      helve.TogglePropped();
    ReflectionHelpers.SetField(helve, "_speed", Speed);
    Turn(helve);
    BellyHelvePoses.Tesselates(_world);
    ClientTwin twin = ClientTwin.Stand(_world, helve)[0];
    Turn((BlockEntityBellyHelve)twin.Twin);
    BellyHelvePoses.Draw(twin);
    return twin;
  }

  private static void Turn(BlockEntityBellyHelve helve) =>
    (
      (BEBehaviorTurningParts)ReflectionHelpers.GetField(helve, "_turning")!
    ).SetRun(0, NodeKey.Centre(helve.Pos), 1f);

  private void Show(ClientTwin twin, float angle) {
    BlockPos pos = twin.Server.Pos;
    MpRunAngles angles = MpRunAngles.For(_world.ClientApi);
    angles.Receive(
      new MpRunAnglePacket {
        X = [pos.X],
        Y = [pos.Y],
        Z = [pos.Z],
        Slot = [NodeKey.Centre(pos).Slot],
        Angle = [angle],
        Speed = [0f],
      },
      0
    );
    angles.Advance(10f, 0);
  }

  private void Frame(ClientTwin twin) {
    ((IRenderer)twin.Twin).OnRenderFrame(Dt, EnumRenderStage.Before);
    MotionRenderer
      .For(_world.ClientApi)
      .OnRenderFrame(Dt, EnumRenderStage.Before);
    foreach (MotionPart part in BellyHelvePoses.Motion(twin).Parts)
      part.Moved();
  }

  private static void Toggle(ClientTwin twin) {
    ((BlockEntityBellyHelve)twin.Server).TogglePropped();
    var tree = new TreeAttribute();
    twin.Server.ToTreeAttributes(tree);
    twin.Twin.FromTreeAttributes(tree, twin.World.World);
    ReflectionHelpers.SetField(twin.Twin, "_speed", Speed);
  }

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

  private static Dictionary<string, ElementPose> Posed(ClientAnimator animator) {
    var posed = new Dictionary<string, ElementPose>();
    void Walk(IEnumerable<ElementPose>? level) {
      foreach (ElementPose pose in level ?? []) {
        posed[pose.ForElement.Name] = pose;
        Walk(pose.ChildElementPoses);
      }
    }
    Walk(animator.RootPoses);
    return posed;
  }

  // The element's model matrix at the given degOffX on its last step, the chain above it at rest.
  private static Matrix4x4 Turned(string path, float degOffX) {
    float[] m = Mat4f.Create();
    ShapeElement[] level = BellyHelvePoses.Shape.Elements;
    string[] names = path.Split('/');
    for (int i = 0; i < names.Length; i++) {
      ShapeElement element = level.Single(e => e.Name == names[i]);
      var pose = new ElementPose();
      if (i == names.Length - 1)
        pose.degOffX = degOffX;
      m = Mat4f.Mul(
        Mat4f.Create(),
        m,
        element.GetLocalTransformMatrix(0, null, pose)
      );
      level = element.Children ?? [];
    }
    return Matrix(m);
  }

  // Fails when a part turns about another axis or element than the animator's, takes another angle than the lift, the
  // prop or the run gives, or the post's clips are swapped, run at another pace or end at once.
  [Theory]
  [InlineData("n")]
  [InlineData("s")]
  public void The_drawn_poses_are_the_animators(string facing) {
    ClientTwin twin = Twin(propped: false, facing);
    BEBehaviorMotion motion = BellyHelvePoses.Motion(twin);
    float sense = facing == "n" ? 1f : -1f;
    Shape shape = BellyHelvePoses.Shape;
    ClientAnimator animator = BellyHelvePoses.Animator(shape);
    var playing = new Dictionary<string, AnimationMetaData>();
    void Play(string clip) {
      playing.Clear();
      playing[clip] = new AnimationMetaData {
        Code = clip,
        Animation = clip,
        AnimationSpeed = 0,
        EaseInSpeed = 0,
        EaseOutSpeed = 0,
      }.Init();
    }
    Play("unprop");
    float frame = 20f;
    SoundRig.Wire(_world, new Vec3d(0, 0, 0));

    // Past the ease the beam starts in, from the prop.
    Show(twin, sense * 0.3f);
    for (int i = 0; i < 120; i++)
      Frame(twin);

    for (int i = 0; i < 200; i++) {
      if (i == 100) {
        Toggle(twin);
        Play("prop");
        frame = 0f;
      }
      float angle = 0.3f + i * 0.07f;
      Show(twin, sense * angle);
      Frame(twin);
      if (i >= 100)
        frame = Math.Min(30f, frame + Dt * 30f);

      animator.OnFrame(playing, 0f);
      RunningAnimation post = animator.GetAnimationState(playing.Keys.Single());
      post.BlendedWeight = 1f;
      post.CurrentFrame = frame;
      Dictionary<string, ElementPose> posed = Posed(animator);
      float ring = BlockEntityBellyHelve.PhaseAt(angle, 1) * GameMath.RAD2DEG;
      // The beam eases for a while after the prop is set; the frames before and long after are exact.
      string[] keyed =
        i < 100 || i >= 180
          ? ["CamRing", "Helve", "Hammer", "Post"]
          : ["CamRing", "Post"];
      float deg = BlockEntityBellyHelve.HelveDeg(
        i < 100
          ? BlockEntityBellyHelve.LiftAt(
            BlockEntityBellyHelve.PhaseAt(angle, 1),
            Speed
          )
          : BlockEntityBellyHelve.PropLift,
        BlockEntityBellyHelve.LandingDeg(0)
      );
      var turned = new Dictionary<string, Matrix4x4> {
        ["CamRing"] = Turned("CamRing", ring),
        ["Helve"] = Turned("Helve", deg),
        ["Hammer"] = Turned("Faces/Hammer", deg),
      };
      animator.OnFrame(playing, 0f);
      animator.OnFrame(playing, 0f);

      foreach (string name in keyed) {
        ElementPose of = posed[name];
        Matrix4x4 game =
          Matrix(of.ForElement.inverseModelTransform!)
          * (
            turned.TryGetValue(name, out Matrix4x4 model)
              ? model
              : Matrix(of.AnimModelMatrix)
          );
        Matrix4x4 ours = motion.PoseOf(name);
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
            Vector3.Distance(expected, at) < 0.01f,
            $"{name} at {i}: the animator puts {point} at {expected}, we at {at}"
          );
        }
      }
    }
  }

  private MotionPart Carried(ClientTwin twin) =>
    Assert.Single(BellyHelvePoses.Motion(twin).Parts, part => part.WorkItem);

  // Fails when the work is not carried, is meshed off the pad or unturned with the facing, does not state its
  // heat, is meshed again at a sync that changed nothing, or stays after the pad is emptied.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  public void The_work_rides_the_pad_and_glows(string facing) {
    ClientTwin twin = Twin(propped: true, facing);
    BellyHelvePoses.StubWorkMesh(_world);
    Frame(twin);
    int bare = BellyHelvePoses.Motion(twin).Parts.Count;
    BellyHelvePad pad = ((BlockEntityBellyHelve)twin.Server).Pad;
    Item work = _world.RegisterItem(BlisterBreaking.WorkItemCode);
    work.VariantStrict["metal"] = "blistersteel";
    var blister = new ItemStack(
      _world.RegisterItem("game:ingot-blistersteel"),
      1
    );
    blister.Collectible.SetTemperature(_world.World, blister, 900f);
    Assert.True(pad.TryLay(blister));
    void Sync() {
      twin.Server.MarkDirty(true);
      Assert.True(twin.Sync());
      ReflectionHelpers.SetField(twin.Twin, "_speed", Speed);
      Frame(twin);
      BellyHelvePoses.Draw(twin);
    }

    Sync();

    Assert.Equal(bare + 1, BellyHelvePoses.Motion(twin).Parts.Count);
    MotionPart carried = Carried(twin);
    carried.AskGlow();
    Assert.Equal(900f, carried.WorkTempC);
    float[] xyz = carried.Mesh.xyz;
    var points = Enumerable
      .Range(0, carried.Mesh.VerticesCount)
      .Select(i => new Vector3(xyz[3 * i], xyz[3 * i + 1], xyz[3 * i + 2]))
      .ToList();
    Assert.Equal(26f / 16f, points.Min(p => p.Y), 4);
    // Where the vanilla work item's mesh is drawn: turned with the block about the cell's middle, one block up.
    float turn = twin.Twin.Block.Shape.rotateY * GameMath.DEG2RAD;
    Matrix4x4 expected =
      Matrix4x4.CreateTranslation(-0.5f, 0f, -0.5f)
      * Matrix4x4.CreateRotationY(turn)
      * Matrix4x4.CreateTranslation(0.5f, 0f, 0.5f);
    foreach (Vector3 point in points)
      Assert.True(
        Vector3.Distance(
          Vector3.Transform(point, carried.InCell()),
          Vector3.Transform(point, expected)
        ) < 1e-4f
      );

    Sync();
    Assert.Same(carried, Carried(twin));

    pad.Clear();
    Sync();
    Assert.Equal(bare, BellyHelvePoses.Motion(twin).Parts.Count);
  }

  // A pad with a blister ingot at the temperature given, carried by the twin.
  private MotionPart LaidHot(float tempC, System.Action<BellyHelvePad>? then) {
    ClientTwin twin = Twin(propped: true);
    BellyHelvePoses.StubWorkMesh(_world);
    Frame(twin);
    BellyHelvePad pad = ((BlockEntityBellyHelve)twin.Server).Pad;
    Item work = _world.RegisterItem(BlisterBreaking.WorkItemCode);
    work.VariantStrict["metal"] = "blistersteel";
    var blister = new ItemStack(
      _world.RegisterItem("game:ingot-blistersteel"),
      1
    );
    blister.Collectible.SetTemperature(_world.World, blister, tempC);
    Assert.True(pad.TryLay(blister));
    then?.Invoke(pad);
    twin.Server.MarkDirty(true);
    Assert.True(twin.Sync());
    ReflectionHelpers.SetField(twin.Twin, "_speed", Speed);
    Frame(twin);
    BellyHelvePoses.Draw(twin);
    return Carried(twin);
  }

  // Fails when the slag is meshed apart from the metal, loses its glow-sub bytes or is shaded in the mesh.
  [Fact]
  public void The_slag_on_the_pad_keeps_its_glow_sub() {
    MotionPart carried = LaidHot(
      900f,
      pad => pad.Voxels[8, 2, 8] = (byte)EnumVoxelMaterial.Slag
    );

    MeshData mesh = carried.Mesh;
    byte[] sub = [.. mesh.CustomBytes.Values.Take(mesh.VerticesCount)];
    Assert.Equal(24, sub.Count(value => value == 100));
    Assert.Equal(mesh.VerticesCount - 24, sub.Count(value => value == 0));
    Assert.All(
      mesh.Rgba.Take(4 * mesh.VerticesCount),
      channel => Assert.Equal(255, channel)
    );
  }

  // Fails when the hot work is instanced, tinted or drawn by the standard shader, hot or cold: the anvil's shader is
  // never used or not told the work's heat.
  [Theory]
  [MemberData(
    nameof(HeatShaderDrawTests.Heats),
    MemberType = typeof(HeatShaderDrawTests)
  )]
  public void The_piece_on_the_helve_s_pad_goes_white(float tempC, int glow) {
    HeatShaderDrawTests.AssertWorkDrawn(LaidHot(tempC, null), tempC, glow);
  }

  // Fails when a prop toggled mid swing starts the other clip at its first frame or at the mirrored place: the post
  // jumps in one frame.
  [Theory]
  [InlineData(10)]
  [InlineData(25)]
  public void A_prop_toggled_mid_swing_turns_back_from_where_the_post_stands(
    int after
  ) {
    ClientTwin twin = Twin(propped: false, "n");
    float Post() {
      Matrix4x4 m = BellyHelvePoses.Motion(twin).PoseOf("Prop/Post");
      return MathF.Atan2(m.M23, m.M22) * GameMath.RAD2DEG;
    }
    SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    for (int i = 0; i < 120; i++)
      Frame(twin);

    float last = Post();
    float most = 0f;
    void Run(int frames) {
      for (int i = 0; i < frames; i++) {
        Frame(twin);
        float now = Post();
        most = Math.Max(most, Math.Abs(now - last));
        last = now;
      }
    }
    Toggle(twin);
    Run(after);
    Toggle(twin);
    Run(after);
    Toggle(twin);
    Run(90);

    Assert.InRange(most, 1f, 6f);
    Assert.InRange(Math.Abs(last), 100f, 110f);
  }

  // Fails when the synced bit does not reach the post's clips: "prop" is played while it is set, "unprop" while the
  // helve is knocked out.
  [Fact]
  public void The_prop_clips_follow_the_synced_bit() {
    ClientTwin twin = Twin(propped: true);
    BEBehaviorMotion motion = BellyHelvePoses.Motion(twin);
    Assert.NotNull(motion.Played("prop"));
    Assert.Null(motion.Played("unprop"));

    Toggle(twin);

    Assert.NotNull(motion.Played("unprop"));
    Assert.Null(motion.Played("prop"));
  }

  // Fails when a resting helve's beam or clip changes from frame to frame.
  [Fact]
  public void A_helve_at_rest_computes_no_pose() {
    ClientTwin twin = Twin(propped: true);
    for (int i = 0; i < 120; i++)
      Frame(twin);
    long poses = PoseCounter.Count;

    for (int i = 0; i < 10; i++)
      Frame(twin);

    Assert.NotEmpty(BellyHelvePoses.Motion(twin).Parts);
    Assert.Equal(0, PoseCounter.Count - poses);
  }

  // Fails when a frame of a turning helve, or posing what it draws, allocates.
  [Fact]
  public void A_turning_helve_allocates_nothing_in_its_frame() {
    ClientTwin twin = Twin(propped: true);
    var helve = (BlockEntityBellyHelve)twin.Twin;
    var turning = helve.GetBehavior<BEBehaviorTurningParts>()!;
    BEBehaviorMotion motion = BellyHelvePoses.Motion(twin);
    for (int i = 0; i < 120; i++)
      Frame(twin);
    MpRunAngles
      .For(_world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [helve.Pos.X],
          Y = [helve.Pos.Y],
          Z = [helve.Pos.Z],
          Slot = [NodeKey.Centre(helve.Pos).Slot],
          Angle = [0f],
          Speed = [2f],
        },
        0
      );
    var blocks = new Quiet<IBlockAccessor>().Answer("GetBlock", helve.Block);
    helve.Api = new Quiet<ICoreClientAPI>()
      .Answer("Side", EnumAppSide.Client)
      .Answer("ObjectCache", _world.ClientApi.ObjectCache)
      .Answer("Assets", _world.ClientApi.Assets)
      .Answer(
        "World",
        new Quiet<IClientWorldAccessor>()
          .Answer("BlockAccessor", blocks.Object)
          .Object
      )
      .Object;
    turning.Api = helve.Api;
    var read = typeof(BlockEntityBellyHelve)
      .GetMethod(
        "DrawnValue",
        System.Reflection.BindingFlags.NonPublic
          | System.Reflection.BindingFlags.Instance
      )!
      .CreateDelegate<System.Func<string, float?>>(helve);
    float Frames() {
      float ring = 0f;
      for (int i = 0; i < 60; i++) {
        ((IRenderer)helve).OnRenderFrame(Dt, EnumRenderStage.Before);
        ring = read("ring")!.Value + read("beam")!.Value;
      }
      return ring;
    }
    Frames();

    long before = GC.GetAllocatedBytesForCurrentThread();
    Frames();
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Assert.NotEqual(0f, turning.SpeedRadS(0));
    Assert.NotEmpty(motion.Parts);
    Assert.Equal(0, allocated);
  }
}
