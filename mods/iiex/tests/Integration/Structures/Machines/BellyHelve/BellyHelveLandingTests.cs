using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the belly helve's head face stands as the client draws it: on the top of the work under it, or on the
/// pad's face when it is bare, at rest and through a falling blow.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelveLandingTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private const float Dt = 1f / 60f;
  private const float Speed = 1.745f;
  private const float PadFace = 26f;
  private const double Tolerance = 0.01;

  private sealed class SeededHelve : BlockEntityBellyHelve {
    protected override MpRunReading Run => new(0f, 0f);
  }

  private static void Complete(BlockEntityBellyHelve helve, TestWorld world) {
    var rcc = helve.GetBehavior<ExRightClickConstructable>()!;
    int last =
      ((ExRightClickConstruction)ReflectionHelpers.GetField(rcc, "rcc")!)
        .Stages
        .Length - 1;
    var tree = new TreeAttribute();
    helve.ToTreeAttributes(tree);
    tree.SetInt("currentStage", last);
    tree.RemoveAttribute("currentStageName");
    helve.FromTreeAttributes(tree, world.World);
    Assert.True(rcc.IsComplete);
  }

  private static void Turn(BlockEntityBellyHelve helve) =>
    (
      (BEBehaviorTurningParts)ReflectionHelpers.GetField(helve, "_turning")!
    ).SetRun(0, NodeKey.Centre(helve.Pos), 1f);

  private ClientTwin Twin(bool propped, float speed, float phase) {
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-bellyhelve-n")
    );
    var helve = new SeededHelve();
    helve.CreateBehaviors(block, _world.World);
    _world.Place(shared.Cell(), block, helve);
    _world.Initialize(helve);
    Complete(helve, _world);
    if (!propped)
      helve.TogglePropped();
    ReflectionHelpers.SetField(helve, "_speed", speed);
    Turn(helve);
    ClientTwin twin = ClientTwin.Stand(_world, helve)[0];
    Turn((BlockEntityBellyHelve)twin.Twin);
    Feed(twin, phase, 0f);
    Draw(twin, 120);
    return twin;
  }

  private static void Draw(ClientTwin twin, int frames) {
    for (int i = 0; i < frames; i++)
      Frame(twin);
  }

  private static void Frame(ClientTwin twin) {
    ((IRenderer)twin.Twin).OnRenderFrame(Dt, EnumRenderStage.Before);
    twin.Frames(Dt, 1);
  }

  private void Feed(ClientTwin twin, float angle, float speed) {
    BlockPos pos = twin.Server.Pos;
    MpRunAngles
      .For(_world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [pos.X],
          Y = [pos.Y],
          Z = [pos.Z],
          Slot = [NodeKey.Centre(pos).Slot],
          Angle = [angle],
          Speed = [speed],
        },
        0
      );
  }

  private void FedFrame(ClientTwin twin) {
    MpRunAngles.For(_world.ClientApi).Advance(Dt, 0);
    Frame(twin);
  }

  private int Blows() =>
    _world
      .ClientApi.World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "PlaySoundAt");

  private static float[] Joint(ClientTwin twin, string element) =>
    BellyHelvePoses.Placed(twin, BellyHelvePoses.Element(element));

  // The 8 corners of an element as drawn, in shape voxels. A static element takes no joint.
  private static double[][] Corners(
    ClientTwin twin,
    string element,
    bool jointed
  ) {
    ShapeElement shape = BellyHelvePoses.Element(element);
    float[] model = Mat4f.Create();
    Mat4f.Invert(model, shape.inverseModelTransform);
    float[] m = jointed ? BellyHelvePoses.Placed(twin, shape) : model;
    double[] size = [.. shape.To.Zip(shape.From, (to, from) => to - from)];
    var corners = new double[8][];
    for (int i = 0; i < 8; i++) {
      double a = (i & 1) * size[0] / 16.0;
      double b = (i >> 1 & 1) * size[1] / 16.0;
      double c = (i >> 2 & 1) * size[2] / 16.0;
      corners[i] =
      [
        .. Enumerable
          .Range(0, 3)
          .Select(r =>
            16.0 * (m[r] * a + m[4 + r] * b + m[8 + r] * c + m[12 + r])
          ),
      ];
    }
    return corners;
  }

  private static double FaceLowest(ClientTwin twin) =>
    Corners(twin, "HammerFace", true).Min(c => c[1]);

  private static double PadTop(ClientTwin twin) =>
    Corners(twin, "Pad", false).Max(c => c[1]);

  // The top, in voxels above the pad's face, of the client's work over the columns the drawn face spans.
  private static int TopUnderFace(ClientTwin twin) {
    double[][] face = Corners(twin, "HammerFace", true);
    int x0 = (int)Math.Floor(face.Min(c => c[0]));
    int x1 = (int)Math.Floor(face.Max(c => c[0]));
    int z0 = (int)Math.Floor(face.Min(c => c[2]));
    int z1 = (int)Math.Floor(face.Max(c => c[2]));
    byte[,,] voxels = ((BlockEntityBellyHelve)twin.Twin).Pad.Voxels;
    int top = 0;
    for (int x = Math.Max(x0, 0); x <= Math.Min(x1, 15); x++)
      for (int y = 0; y < 6; y++)
        for (int z = Math.Max(z0, 0); z <= Math.Min(z1, 15); z++)
          if (voxels[x, y, z] != 0)
            top = Math.Max(top, y + 1);
    return top;
  }

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private ItemStack Hot(string code, float temperature = 1400f) {
    var stack = new ItemStack(Ready(code));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  // Lays the work on the server's pad and takes blows of it (-1: to its finish), then sends it to the twin.
  private void Work(ClientTwin twin, string kind, int blows) {
    foreach (
      string code in new[]
      {
        Shingling.WorkItemCode,
        PigBreaking.WorkItemCode,
        Shingling.IngotCode,
        Shingling.PlateCode,
        BlisterBreaking.WorkItemCode,
      }
    )
      Ready(code);
    BellyHelvePad pad = ((BlockEntityBellyHelve)twin.Server).Pad;
    Assert.True(
      pad.TryLay(
        kind switch {
          "ball" => Hot($"iiex:{WroughtBallItemDefinitions.Code}"),
          "pig" => Hot($"iiex:{ItemPig.Code}", 20f),
          "blister" => Hot("game:ingot-blistersteel"),
          "blooms2" => Hot(Shingling.BloomPile2Code),
          _ => Hot(Shingling.BloomPile4Code),
        }
      ),
      $"{kind} not laid"
    );
    for (int i = 0; blows < 0 ? i < 400 : i < blows; i++)
      if (pad.Strike(Shingling.StepsPerBlow) == 0 && blows < 0)
        break;
    BellyHelvePoses.StubWorkMesh(_world);
    twin.Server.MarkDirty(true);
    Assert.True(twin.Sync());
    Draw(twin, 3);
  }

  // Fails when the landing is a fixed height, reads the whole grid, solves the near edge alone, follows the form's
  // box in place of the voxels, or is set once.
  [Theory]
  [InlineData("bare", 0, 0)]
  [InlineData("ball", 0, 4)]
  [InlineData("ball", 11, 2)]
  [InlineData("ball", -1, 2)]
  [InlineData("blooms2", 0, 2)]
  [InlineData("blooms2", 1, 2)]
  [InlineData("blooms2", -1, 2)]
  [InlineData("blooms4", 0, 4)]
  [InlineData("blooms4", 5, 4)]
  [InlineData("blooms4", 10, 3)]
  [InlineData("blooms4", -1, 1)]
  [InlineData("pig", 0, 1)]
  [InlineData("pig", 5, 1)]
  [InlineData("blister", 0, 2)]
  public void The_head_face_rests_on_the_top_under_it(
    string kind,
    int blows,
    int layers
  ) {
    ClientTwin twin = Twin(propped: false, 0f, BlockEntityBellyHelve.LiftArc);
    if (kind != "bare")
      Work(twin, kind, blows);

    Assert.Equal(PadFace, PadTop(twin), Tolerance);
    Assert.Equal(layers, TopUnderFace(twin));
    double lowest = FaceLowest(twin);
    Assert.Equal(PadFace + layers, lowest, Tolerance);
  }

  // Fails when the face keeps the height of the ball as laid (mutant: the landing set once), or the ball lies at another
  // height than its shape is drawn.
  [Fact]
  public void The_head_face_follows_a_ball_down_from_its_drawn_height() {
    ClientTwin twin = Twin(propped: false, 0f, BlockEntityBellyHelve.LiftArc);
    Work(twin, "ball", 0);
    int laid = (int)Math.Ceiling(Shingling.LumpBoxes.Max(b => b.Y2));
    Assert.Equal(laid, TopUnderFace(twin));

    BellyHelvePad pad = ((BlockEntityBellyHelve)twin.Server).Pad;
    var tops = new SortedSet<int>();
    int left = 1;
    for (int blow = 0; left != 0 && blow < 400; blow++) {
      left = pad.Strike(Shingling.StepsPerBlow);
      twin.Server.MarkDirty(true);
      Assert.True(twin.Sync());
      Draw(twin, 3);
      int top = TopUnderFace(twin);
      tops.Add(top);
      Assert.Equal(PadFace + top, FaceLowest(twin), Tolerance);
    }

    Assert.Equal(0, left);
    Assert.Equal(laid, tops.Max);
    Assert.True(tops.Count > 2, $"tops {string.Join(", ", tops)}");
  }

  // Fails when the landing is used only at rest (the fall ends 2 voxels high and steps down), or the bare pad's blow is
  // silent.
  [Theory]
  [InlineData("bare", 0, 0)]
  [InlineData("blooms4", 5, 4)]
  public void A_blow_lands_on_the_top_and_sounds(
    string kind,
    int blows,
    int layers
  ) {
    SoundRig.Wire(_world, new Vec3d(0, 0, 0));
    ClientTwin twin = Twin(
      propped: false,
      Speed,
      BlockEntityBellyHelve.LiftArc
    );
    if (kind != "bare")
      Work(twin, kind, blows);
    Feed(twin, BlockEntityBellyHelve.LiftArc, Speed);
    FedFrame(twin);
    int before = Blows();
    double top = PadFace + layers;
    double soundFrame = double.NaN;
    double beforeSound = double.NaN;
    double last = double.NaN;
    double lowest = double.PositiveInfinity;

    for (int frame = 1; frame <= 30; frame++) {
      int heard = Blows();
      Feed(twin, BlockEntityBellyHelve.LiftArc + Speed * Dt * frame, Speed);
      FedFrame(twin);
      double y = FaceLowest(twin);
      lowest = Math.Min(lowest, y);
      if (Blows() > heard) {
        soundFrame = y;
        beforeSound = last;
      }
      last = y;
    }

    Assert.True(lowest >= top - Tolerance, $"the face reaches {lowest:F3}");
    Assert.Equal(1, Blows() - before);
    Assert.Equal(top, soundFrame, Tolerance);
    Assert.True(
      beforeSound - top <= 1.8,
      $"the face is {beforeSound - top:F3} above the top the frame before"
    );
  }

  // Fails when the landing moves the propped beam: the Helve and Hammer matrices differ between a bare pad and a pig
  // laid, or the face is not at the prop's height.
  [Fact]
  public void The_propped_beam_stands_where_it_did_on_any_work() {
    ClientTwin twin = Twin(propped: true, 0f, BlockEntityBellyHelve.LiftArc);
    float[] helve = Joint(twin, "Helve");
    float[] hammer = Joint(twin, "Hammer");
    Assert.Equal(36.56, FaceLowest(twin), 0.05);

    Work(twin, "pig", 0);

    Assert.Equal(helve, Joint(twin, "Helve"));
    Assert.Equal(hammer, Joint(twin, "Hammer"));
    Assert.Equal(36.56, FaceLowest(twin), 0.05);
  }
}
