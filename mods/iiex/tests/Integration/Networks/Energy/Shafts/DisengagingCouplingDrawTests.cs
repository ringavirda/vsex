using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The halves of the disengaging coupling are drawn turning with the runs at their ports, on every facing and both
/// hands, across the exchange of a hand and after a reload, and the jaws stand at rest whenever the coupling is engaged
/// and not overrunning.
/// </summary>
public class DisengagingCouplingDrawTests {
  private sealed class DrivenShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float Drive { get; set; }

    public int DriveSense => Drive < 0f ? -1 : 1;

    /// <summary>Torque lost for each rad/s of speed, Nm; 0 gives the same torque at every speed.</summary>
    public float Falloff { get; set; }

    public float DriveTorque(float speed) =>
      Math.Max(0f, Math.Abs(Drive) - Falloff * Math.Abs(speed));
  }

  private static readonly BlockPos At = new(0, 64, 0);

  public static IEnumerable<object[]> Cases() {
    foreach (string side in new[] { "n", "e", "s", "w" })
      foreach (string hand in new[] { "drawn", "mirror" })
        yield return [side, hand];
  }

  // way is the drive's sense; at is the port the drive enters by, -1 or 1.
  public static IEnumerable<object[]> TurnCases() {
    foreach (object[] c in Cases())
      foreach (int way in new[] { 1, -1 })
        foreach (int at in new[] { -1, 1 })
          yield return [.. c, way, at];
  }

  private sealed record Scene(
    TestWorld World,
    BlockEntityDisengagingCoupling Be,
    BlockEntityCastIronShaft Driver,
    BlockEntityCastIronShaft Driven,
    BlockPos DriverPos,
    BlockPos DrivenPos,
    float Sense
  ) : IDisposable {
    public ClientTwin? CouplingTwin { get; set; }

    public void Dispose() => World.Dispose();
  }

  // A producer for a drive, a plain shaft (no producer) for null.
  private static BlockEntityCastIronShaft Shaft(float? drive) =>
    drive is { } d
      ? new DrivenShaft { Drive = d }
      : new BlockEntityCastIronShaft();

  private static void Drive(BlockEntityCastIronShaft shaft, float drive) =>
    ((DrivenShaft)shaft).Drive = drive;

  // +1 for the drawn hand, -1 for the mirror.
  private static int HandOf(Block block) =>
    block.Variant["hand"] == "mirror" ? -1 : 1;

  private static BlockCastIronShaft ShaftBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{orientation}",
      orientation == "ns" ? 701 : 702,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  private static Scene Build(
    string side,
    string hand,
    float? driverDrive,
    float? drivenDrive
  ) {
    TestLang.Init();
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");

    ExBlockDef def = BlockDisengagingCoupling.Definitions("iiex").Single();
    ExBlockDef filler = ExDefinitions
      .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
      .Single();
    foreach (var variant in DefinitionCodes.Expand(filler))
      world.DefineBlock(filler, variant);
    Block block = null!;
    foreach (var variant in DefinitionCodes.Expand(def)) {
      Block defined = world.DefineBlock(def, variant);
      if (variant.Code.EndsWith($"-disengagingcoupling-{side}-{hand}"))
        block = defined;
    }
    world.Accessor.SetBlock(block.Id, At);
    var be = (BlockEntityDisengagingCoupling)world.GetBlockEntity(At)!;

    var coupling = (BlockDisengagingCoupling)block;
    BlockPos driverPos = At.AddCopy(coupling.PortFace(At, -1));
    BlockPos drivenPos = At.AddCopy(coupling.PortFace(At, 1));
    string axis = side is "n" or "s" ? "ns" : "we";
    BlockEntityCastIronShaft driver = Shaft(driverDrive);
    BlockEntityCastIronShaft driven = Shaft(drivenDrive);
    world.Place(driverPos, ShaftBlock(axis), driver);
    world.Place(drivenPos, ShaftBlock(axis), driven);
    world.AddNode(driverPos, "mpshaft");
    world.AddNode(drivenPos, "mpshaft");
    world.Initialize(be);
    return new Scene(
      world,
      be,
      driver,
      driven,
      driverPos,
      drivenPos,
      block.Shape.rotateY is 0f or 90f ? 1f : -1f
    );
  }

  private static void Tick(Scene scene, int times) {
    var run = (MpShaftNetwork)scene.World.NetworkAt(scene.DriverPos)!;
    for (int i = 0; i < times; i++)
      run.OnTick(scene.World.Accessor, 0.2f, scene.World.Networks);
  }

  // The client's run named by the least node key of the shaft's group on the server.
  private static MpRunAngles.Run ClientRun(Scene scene, BlockPos shaft) {
    MpShaftStore store = ((MpShaftNetwork)scene.World.NetworkAt(shaft)!).Store;
    int group = store.GroupOf(store.IndexOf(NodeKey.Centre(shaft)));
    NodeKey anchor = store
      .Nodes.Where(n => store.GroupOf(n.Value) == group)
      .Select(n => n.Key)
      .OrderBy(k => (k.Pos.X, k.Pos.Y, k.Pos.Z, k.Slot))
      .First();
    if (
      !MpRunAngles
        .For(scene.World.ClientApi)
        .TryGet(anchor, out MpRunAngles.Run run)
    )
      throw new InvalidOperationException("no client run holds the shaft");
    return run;
  }

  // The angle in degrees of the shaft's client run.
  private static double ShaftDeg(Scene scene, BlockPos shaft) =>
    ClientRun(scene, shaft).Angle * 180d / Math.PI;

  private static double Mod(double deg) => deg - Math.Floor(deg / 360d) * 360d;

  // Degrees between two angles, whole turns left out.
  private static double Gap(double a, double b) =>
    Math.Abs(Mod(a - b + 180d) - 180d);

  private static void SameTurn(double expected, double actual, string what) {
    double gap = Gap(expected, actual);
    Assert.True(
      gap < 0.5d,
      $"{what}: expected {expected:F2}, drawn {actual:F2}"
    );
  }

  // The line turns until the coupling has taken it, then the coupling's server tick takes the hand of the take.
  private static void Settle(Scene scene) {
    Tick(scene, 60);
    scene.World.FireBlockEntityTicks(0.25f);
  }

  // Ticks the line with its run angles published to the client; the client advances its runs by the same time.
  private static void Ticked(Scene scene, int ticks) {
    var angles = MpRunAngles.For(scene.World.ClientApi);
    MpRunAngles.SetServerSend(p => angles.Receive(p, 0));
    try {
      for (int i = 0; i < ticks; i++) {
        Tick(scene, 1);
        angles.Advance(0.2f, 0);
      }
    } finally {
      MpRunAngles.SetServerSend(null);
    }
  }

  // Ticks the line, publishes its run angles to the client and stands the client twin of the coupling.
  private static ClientTwin Publish(Scene scene, int ticks = 12) {
    TestWorld world = scene.World;
    Ticked(scene, ticks);
    ClientTwin twin = ClientTwin.Stand(world, scene.Be)[0];
    scene.CouplingTwin = twin;
    Sync(scene);
    return twin;
  }

  // The coupling's chunk unloaded and loaded again: a new block entity read from the bytes the old one saved, the line's
  // graph kept as a chunk unload keeps it.
  private static BlockEntityDisengagingCoupling Loaded(Scene scene) {
    TestWorld world = scene.World;
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    scene.Be.ToTreeAttributes(tree);
    var read = new Vintagestory.API.Datastructures.TreeAttribute();
    read.FromBytes(tree.ToBytes());
    Block block = scene.Be.Block;
    world.Unload(At);
    var be = (BlockEntityDisengagingCoupling)
      world.Api.ClassRegistry.CreateBlockEntity(block.EntityClass);
    be.CreateBehaviors(block, world.World);
    world.Place(At, block, be);
    be.FromTreeAttributes(read, world.World);
    world.Initialize(be);
    return be;
  }

  // The coupling's server tick sets its overrun state, then its tree reaches the client twin.
  private static void Sync(Scene scene) {
    ClientTwin twin = scene.CouplingTwin!;
    scene.World.FireBlockEntityTicks(0.25f);
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    twin.Server.ToTreeAttributes(tree);
    twin.Twin.FromTreeAttributes(tree, twin.Twin.Api.World);
  }

  private static void Render(ClientTwin twin) => twin.Frames(0.05f, 4);

  // Client frames with the run angles advancing as the shaft renderer advances them.
  private static void Frames(Scene scene, ClientTwin twin, int n) {
    var angles = MpRunAngles.For(scene.World.ClientApi);
    for (int i = 0; i < n; i++) {
      angles.Advance(0.05f, 0);
      twin.Frames(0.05f, 1);
    }
  }

  private static BEBehaviorMotion Motion(ClientTwin twin) =>
    twin.Twin.GetBehavior<BEBehaviorMotion>()!;

  private static string[] Clips(ClientTwin twin) =>
    [.. (Motion(twin).Motion?.Clips ?? []).Select(c => c.Clip).Order()];

  // Turn in degrees about the shape's z of an element, taken back through the facing's sense.
  private static double Drawn(Scene scene, ClientTwin twin, string element) {
    Matrix4x4 m = Motion(twin).PoseOf(element);
    return scene.Sense * Math.Atan2(m.M12, m.M11) * 180d / Math.PI;
  }

  private static float LeverDeg(ClientTwin twin) {
    Matrix4x4 m = Motion(twin).PoseOf("Lever");
    return MathF.Atan2(m.M23, m.M22) * GameMath.RAD2DEG;
  }

  // The jaws' slide along the axis, in voxels.
  private static float MaleZ(ClientTwin twin) =>
    Motion(twin).PoseOf("Male").M43;

  private static string Axis(Scene scene) =>
    scene.Be.Block.Variant["side"] is "n" or "s" ? "ns" : "we";

  // The rotation part of the column-major 4x4 at an offset of m.
  private static double[,] Rotation(float[] m, int at = 0) {
    var r = new double[3, 3];
    for (int c = 0; c < 3; c++)
      for (int row = 0; row < 3; row++)
        r[row, c] = m[at + 4 * c + row];
    return r;
  }

  private static double[,] Product(double[,] a, double[,] b) {
    var r = new double[3, 3];
    for (int i = 0; i < 3; i++)
      for (int j = 0; j < 3; j++)
        for (int k = 0; k < 3; k++)
          r[i, j] += a[i, k] * b[k, j];
    return r;
  }

  private static double[,] Transposed(double[,] a) {
    var r = new double[3, 3];
    for (int i = 0; i < 3; i++)
      for (int j = 0; j < 3; j++)
        r[i, j] = a[j, i];
    return r;
  }

  // Degrees of the world rotation r about world +z (ns) or +x (we).
  private static double About(double[,] r, string axis) =>
    axis == "ns"
      ? Math.Atan2(r[1, 0], r[0, 0]) * 180d / Math.PI
      : Math.Atan2(r[2, 1], r[1, 1]) * 180d / Math.PI;

  // World turn of the shaft as BEBehaviorTurningParts composes it from its run angle and store ratio, taken against
  // the same matrix at angle 0.
  private static double ShaftWorldDeg(Scene scene, BlockPos shaft) {
    var net = (MpShaftNetwork)scene.World.NetworkAt(shaft)!;
    int node = net.Store.IndexOf(NodeKey.Centre(shaft));
    double theta = ClientRun(scene, shaft).Angle * net.Store.RatioOf(node);
    var part = new TurningPart(["*"]);
    var rot = new Vec3f(0f, Axis(scene) == "ns" ? 0f : 90f, 0f);
    double[,] turned = Rotation(
      BEBehaviorTurningParts.Compose(new Vec3f(), rot, part, theta)
    );
    double[,] rest = Rotation(
      BEBehaviorTurningParts.Compose(new Vec3f(), rot, part, 0d)
    );
    return About(Product(turned, Transposed(rest)), Axis(scene));
  }

  // World turn of an element: the block's rotateY times the element's pose, against the same with the pose at rest.
  private static double WorldDeg(Scene scene, ClientTwin twin, string element) {
    Matrix4x4 p = Motion(twin).PoseOf(element);
    double[,] turned =
    {
      { p.M11, p.M21, p.M31 },
      { p.M12, p.M22, p.M32 },
      { p.M13, p.M23, p.M33 },
    };
    float[] m = Mat4f.Create();
    Mat4f.RotateY(m, m, twin.Twin.Block.Shape.rotateY * GameMath.DEG2RAD);
    double[,] y = Rotation(m);
    double[,] world = Product(y, turned);
    return About(Product(world, Transposed(y)), Axis(scene));
  }

  // The line driven from port at, taken by the coupling and drawn by its client twin.
  private static (Scene, ClientTwin) Turning(
    string side,
    string hand,
    int way,
    int at
  ) {
    float drive = 1000f * way;
    Scene scene = Build(
      side,
      hand,
      at < 0 ? drive : null,
      at < 0 ? null : drive
    );
    // the line settles near 18 rad/s, so a few frames turn a half by less than a revolution
    ((DrivenShaft)(at < 0 ? scene.Driver : scene.Driven)).Falloff = 50f;
    Ticked(scene, 60);
    scene.World.FireBlockEntityTicks(0.25f);
    ClientTwin twin = Publish(scene);
    Frames(scene, twin, 3);
    return (scene, twin);
  }

  // Fails when a half is not drawn turning as the shaft at its port (mutant: the coupling draws every facing in the
  // sense of north).
  [Theory]
  [MemberData(nameof(TurnCases))]
  public void Engaged_halves_turn_with_the_shafts_in_the_world(
    string side,
    string hand,
    int way,
    int at
  ) {
    (Scene built, ClientTwin twin) = Turning(side, hand, way, at);
    using Scene scene = built;
    double first = ShaftWorldDeg(scene, scene.DriverPos);
    // two samples, so the sense of the turn and not only one angle is compared
    for (int sample = 0; sample < 2; sample++) {
      double driver = ShaftWorldDeg(scene, scene.DriverPos);
      double driven = ShaftWorldDeg(scene, scene.DrivenPos);
      SameTurn(driver, WorldDeg(scene, twin, "Driver"), "Driver");
      SameTurn(driven, WorldDeg(scene, twin, "Driven"), "Driven");
      SameTurn(driver, WorldDeg(scene, twin, "DriverShaft"), "DriverShaft");
      SameTurn(driven, WorldDeg(scene, twin, "DrivenShaft"), "DrivenShaft");
      Frames(scene, twin, 4);
    }
    Assert.True(
      Gap(first, ShaftWorldDeg(scene, scene.DriverPos)) > 1d,
      "the line turns"
    );
    Assert.DoesNotContain("overrun", Clips(twin));
    Assert.Equal(0f, MaleZ(twin), 3);
  }

  // Fails when the half on the thrown-out port is drawn on the live run once the released run has coasted down.
  [Theory]
  [MemberData(nameof(TurnCases))]
  public void A_coupling_thrown_while_turning_stops_its_driven_half(
    string side,
    string hand,
    int way,
    int at
  ) {
    (Scene built, ClientTwin twin) = Turning(side, hand, way, at);
    using Scene scene = built;
    BlockPos live = at < 0 ? scene.DriverPos : scene.DrivenPos;
    BlockPos released = at < 0 ? scene.DrivenPos : scene.DriverPos;
    float Speed(BlockPos shaft) {
      MpShaftStore store = (
        (MpShaftNetwork)scene.World.NetworkAt(shaft)!
      ).Store;
      return store.NodeSpeed(store.IndexOf(NodeKey.Centre(shaft)));
    }
    Assert.True(Math.Abs(Speed(released)) > 1f, "turns before the throw");

    Assert.True(scene.World.Player().UseControl(At, "lever"));
    for (int i = 0; i < 20000 && Speed(released) != 0f; i++)
      Ticked(scene, 1);
    scene.World.FireBlockEntityTicks(0.25f);
    Ticked(scene, 12);
    Sync(scene);
    Frames(scene, twin, 3);

    // "Driver" is the half on port 0 and "Driven" the half on port 1, whichever side the line enters.
    string turning = at < 0 ? "Driver" : "Driven";
    string standing = at < 0 ? "Driven" : "Driver";
    double stood = WorldDeg(scene, twin, standing);
    double turned = WorldDeg(scene, twin, turning);
    Frames(scene, twin, 10);

    Assert.True(Math.Abs(Speed(live)) > 1f, "the driving side runs on");
    Assert.Equal(0f, Speed(released));
    Assert.True(
      Gap(turned, WorldDeg(scene, twin, turning)) > 1d,
      "the half on the driving port turns"
    );
    SameTurn(stood, WorldDeg(scene, twin, standing), $"{standing} stands");
  }

  // Fails when the lever and the frame take a turn offset, or the Driven half reads the driver node while thrown out.
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_thrown_coupling_turns_the_driver_and_leaves_the_driven_half(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, null);
    Assert.True(scene.World.Player().UseControl(At, "lever"));
    Tick(scene, 60);
    ClientTwin twin = Publish(scene);
    Render(twin);
    Render(twin);

    double driver = ShaftDeg(scene, scene.DriverPos);
    double driven = ShaftDeg(scene, scene.DrivenPos);
    Assert.True(Mod(driver) > 1d, "the driver run has turned");
    SameTurn(driver, Drawn(scene, twin, "Driver"), "Driver");
    SameTurn(driven, Drawn(scene, twin, "Driven"), "Driven");
    double before = Drawn(scene, twin, "Driven");
    Tick(scene, 12);
    Render(twin);
    SameTurn(before, Drawn(scene, twin, "Driven"), "Driven stands");
    Assert.Equal(1f, Motion(twin).Played("disengage"));
    Assert.DoesNotContain("overrun", Clips(twin));
    Assert.Equal(0d, Drawn(scene, twin, "Lever"), 3);
    Assert.True(Motion(twin).PoseOf("Frame").IsIdentity, "the frame stands");
  }

  // Fails when an overrun clip is left running once the line locks again.
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_line_that_locks_after_an_overrun_draws_the_jaws_at_rest(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, 0f);
    Settle(scene);
    Drive(scene.Driven, 3000f);
    Tick(scene, 30);
    ClientTwin twin = Publish(scene);
    Render(twin);
    Assert.Contains("overrun", Clips(twin));

    Drive(scene.Driven, 0f);
    Tick(scene, 300);
    Ticked(scene, 12);
    Sync(scene);
    Render(twin);
    Render(twin);

    Assert.DoesNotContain("overrun", Clips(twin));
    Assert.Equal(0f, Motion(twin).Played("disengage"));
    Assert.Equal(0f, MaleZ(twin), 3);
    Assert.Equal(0f, LeverDeg(twin), 3);
    SameTurn(
      Drawn(scene, twin, "Driver"),
      Drawn(scene, twin, "Driven"),
      "Driven"
    );
  }

  // Fails when an engaged coupling keeps a clip running or asks for its cell to be redrawn as its frames pass.
  [Theory]
  [MemberData(nameof(Cases))]
  public void An_engaged_coupling_asks_for_no_redraw_for_twenty_frames(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, null);
    Settle(scene);
    ClientTwin twin = Publish(scene);
    Render(twin);
    int redraws = 0;
    scene
      .World.ClientApi.World.BlockAccessor.When(x =>
        x.MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<Action>())
      )
      .Do(_ => redraws++);

    for (int frame = 0; frame < 20; frame++) {
      twin.Frames(0.05f, 1);
      Assert.Equal(["disengage"], Clips(twin));
    }
    Assert.Equal(0, redraws);
    Assert.Equal(0f, MaleZ(twin), 3);
  }

  // Fails when the client keeps the halves of the hand it was placed in after the server takes the other: the twin then
  // redraws its cell every frame, or its halves stop turning with their nodes.
  [Theory]
  [MemberData(nameof(Cases))]
  public void An_exchanged_coupling_draws_the_taken_hand_turning_with_its_nodes(
    string side,
    string hand
  ) {
    int turn = side is "s" or "e" ? -1 : 1;
    int way = -(hand == "mirror" ? -1 : 1) * turn;
    using Scene scene = Build(side, hand, 1000f * way, null);
    ClientTwin twin = Publish(scene, 6);
    Render(twin);
    scene.World.FireBlockEntityTicks(0.25f);
    Block taken = scene.Be.Block;
    Assert.Equal(-(hand == "mirror" ? -1 : 1), HandOf(taken));
    twin.Twin.OnExchanged(taken);
    Ticked(scene, 60);
    Sync(scene);
    Render(twin);
    Render(twin);
    int redraws = 0;
    scene
      .World.ClientApi.World.BlockAccessor.When(x =>
        x.MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<Action>())
      )
      .Do(_ => redraws++);

    for (int frame = 0; frame < 20; frame++) {
      twin.Frames(0.05f, 1);
      Assert.Equal(["disengage"], Clips(twin));
    }
    Assert.Equal(0, redraws);
    Assert.Equal(HandOf(taken), HandOf(scene.Be.Block));
    Assert.Equal(HandOf(taken), HandOf(twin.Twin.Block));
    Assert.Equal(0f, MaleZ(twin), 3);
    double driver = ShaftDeg(scene, scene.DriverPos);
    double driven = ShaftDeg(scene, scene.DrivenPos);
    Assert.True(Mod(driver) > 1d && Mod(driver) < 359d, "the run has turned");
    SameTurn(driver, driven, "the shafts agree");
    SameTurn(driver, Drawn(scene, twin, "Driver"), "Driver");
    SameTurn(driven, Drawn(scene, twin, "Driven"), "Driven");
  }

  // Fails when the loaded coupling's clips change as its frames pass or its cell is redrawn. The line takes the drawn hand on n and w and the mirror on s and e, so each drawing reloads.
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_loaded_coupling_draws_its_engaged_pose_and_turns_with_its_nodes(
    string side,
    string hand
  ) {
    using Scene saved = Build(side, hand, 1000f, null);
    Settle(saved);
    Scene scene = saved with { Be = Loaded(saved) };
    Tick(scene, 30);
    scene.World.FireBlockEntityTicks(0.25f);
    Assert.Equal(HandOf(saved.Be.Block), HandOf(scene.Be.Block));
    ClientTwin twin = Publish(scene);
    Render(twin);
    string[] active = Clips(twin);
    int redraws = 0;
    scene
      .World.ClientApi.World.BlockAccessor.When(x =>
        x.MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<Action>())
      )
      .Do(_ => redraws++);

    for (int frame = 0; frame < 20; frame++) {
      twin.Frames(0.05f, 1);
      Assert.Equal(active, Clips(twin));
    }
    Assert.Equal(0, redraws);
    Assert.Equal(["disengage"], active);
    Assert.False(scene.Be.Thrown);
    Assert.Equal(0f, MaleZ(twin), 3);
    double driver = ShaftDeg(scene, scene.DriverPos);
    double driven = ShaftDeg(scene, scene.DrivenPos);
    Assert.True(Mod(driver) > 1d && Mod(driver) < 359d, "the run has turned");
    SameTurn(driver, driven, "the shafts agree");
    SameTurn(driver, Drawn(scene, twin, "Driver"), "Driver");
    SameTurn(driven, Drawn(scene, twin, "Driven"), "Driven");
  }

  // Fails when the Driven compensation is dropped or the clip frame ignores the relative turn.
  [Theory]
  [MemberData(nameof(Cases))]
  public void An_overrunning_coupling_locks_the_clip_to_the_relative_turn(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, 0f);
    Settle(scene);
    Drive(scene.Driven, 3000f);
    Tick(scene, 30);
    ClientTwin twin = Publish(scene);
    Render(twin);

    double driver = ShaftDeg(scene, scene.DriverPos);
    double driven = ShaftDeg(scene, scene.DrivenPos);
    Assert.True(
      Math.Abs(Mod(driven - driver + 180d) - 180d) > 1d,
      "the driven side has run ahead"
    );
    MotionClip clip = Motion(twin)
      .Motion!.Clips.Single(c => c.Clip == "overrun");
    double expected = Mod(
      HandOf(scene.Be.Block) * scene.Sense * (driven - driver)
    );
    Assert.True(
      Math.Abs(clip.Frame - expected) < 0.6d
        || Math.Abs(Math.Abs(clip.Frame - expected) - 360d) < 0.6d,
      $"frame {clip.Frame} expected {expected}"
    );
    SameTurn(driver, Drawn(scene, twin, "Driver"), "Driver");
    SameTurn(driven, Drawn(scene, twin, "Driven"), "Driven total");
  }

  // Fails when the jaws chatter before the lever is back home (mutant: the overrun clip is drawn while the lever
  // travels).
  [Theory]
  [MemberData(nameof(Cases))]
  public void An_overrun_shows_only_once_the_lever_is_home(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, null);
    Settle(scene);
    ClientTwin twin = Publish(scene);
    Render(twin);
    void Overrun() {
      var tree = new Vintagestory.API.Datastructures.TreeAttribute();
      scene.Be.ToTreeAttributes(tree);
      tree.SetFloat(BlockEntityDisengagingCoupling.OverrunState, 1f);
      twin.Twin.FromTreeAttributes(tree, twin.Twin.Api.World);
    }
    scene.Be.ToggleThrown();
    Sync(scene);
    twin.Frames(0.05f, 20);

    scene.Be.ToggleThrown();
    Overrun();
    twin.Frames(0.05f, 1);
    Assert.True(Motion(twin).Played("disengage") > 0f, "the lever travels");
    Assert.DoesNotContain("overrun", Clips(twin));
    twin.Frames(0.05f, 20);

    Assert.Equal(0f, Motion(twin).Played("disengage"));
    Assert.Contains("overrun", Clips(twin));
  }

  // Fails when the lever snaps to its end instead of travelling for ThrowSeconds, out and back in.
  [Theory]
  [MemberData(nameof(Cases))]
  public void The_lever_plays_its_throw_at_the_drawn_length(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, null);
    Settle(scene);
    ClientTwin twin = Publish(scene);
    Render(twin);
    float Throw() {
      Assert.True(scene.World.Player().UseControl(At, "lever"));
      Tick(scene, 2);
      Sync(scene);
      twin.Frames(1f / 60f, 1);
      float first = LeverDeg(twin);
      twin.Frames(1f / 60f, 40);
      return first;
    }

    float outFirst = Throw();
    float outLast = LeverDeg(twin);
    float inFirst = Throw();

    Assert.InRange(outFirst, -2f, 0f);
    Assert.Equal(-18f, outLast, 1);
    Assert.InRange(inFirst, -18f, -16f);
    Assert.Equal(0f, LeverDeg(twin), 1);
  }

  // Fails when an engage starts the lever from frame 0 instead of its thrown frame (mutant: MoveTo starts from the
  // first frame).
  [Theory]
  [MemberData(nameof(Cases))]
  public void Engaging_moves_the_lever_from_its_thrown_frame_toward_0_without_restarting(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, null);
    Settle(scene);
    ClientTwin twin = Publish(scene);
    Render(twin);
    const float dt = 1f / 60f;
    // The lever's 18 degrees span the clip's 19 frames.
    float Frame() {
      twin.Frames(dt, 1);
      return LeverDeg(twin) / -18f * 19f;
    }

    scene.Be.ToggleThrown();
    Sync(scene);
    for (int i = 0; i < 40; i++)
      Frame();
    Assert.Equal(19f, Frame(), 1);

    scene.Be.ToggleThrown();
    Sync(scene);
    float step = 19f / BlockEntityDisengagingCoupling.ThrowSeconds * dt;
    var frames = new List<float> { Frame() };
    for (int i = 0; i < 40; i++)
      frames.Add(Frame());

    string seen = string.Join(" ", frames.Select(f => f.ToString("F2")));
    Assert.True(frames[0] > 19f - 2f * step, $"first frame {seen}");
    for (int i = 1; i < frames.Count; i++)
      Assert.True(
        frames[i] <= frames[i - 1] + 0.01f
          && frames[i - 1] - frames[i] <= 1.5f * step,
        $"frame {i}: {seen}"
      );
    int travel = (int)
      MathF.Ceiling(BlockEntityDisengagingCoupling.ThrowSeconds / dt);
    Assert.Equal(0f, frames[travel + 1], 2);
    Assert.Equal(0f, Motion(twin).Played("disengage"));
  }

  // Fails when a coupling loaded thrown shows its lever engaged until it travels, or shows it anywhere but thrown.
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_coupling_loaded_thrown_shows_its_lever_thrown_at_once(
    string side,
    string hand
  ) {
    using Scene saved = Build(side, hand, 1000f, null);
    Settle(saved);
    saved.Be.ToggleThrown();
    Scene scene = saved with { Be = Loaded(saved) };
    Assert.True(scene.Be.Thrown);

    ClientTwin twin = ClientTwin.Stand(scene.World, scene.Be)[0];

    Assert.Equal(1f, Motion(twin).Played("disengage"));
    Assert.Equal(-18f, LeverDeg(twin), 1);
  }

  // Fails when the drawing's lips are drawn with the parts (mutant: the setup hides nothing), or when a half, the jaws
  // or the lever stays in the still body (mutant: nothing sources the halves and no clip keys them).
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_coupling_drawn_by_motion_parts_leaves_out_the_lips(
    string side,
    string hand
  ) {
    using Scene scene = Build(side, hand, 1000f, null);
    scene.World.ClientTesselates = true;
    scene
      .World.ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    ClientTwin twin = ClientTwin.Stand(scene.World, scene.Be)[0];
    BEBehaviorMotion motion = Motion(twin);
    motion.Refresh();
    Assert.True(
      motion.OnTesselation(
        Substitute.For<ITerrainMeshPool>(),
        scene.World.DrawTesselator
      )
    );
    MotionRenderer
      .For(scene.World.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);

    string[] lips = BlockDisengagingCoupling.HiddenLips(scene.Be.Block);
    Assert.NotEmpty(lips);
    Assert.Equal(lips, motion.Shown!.Hidden);
    string[] drawn = [.. motion.Shown!.Parts.Select(p => p.Element)];
    Assert.Contains("Driver", drawn);
    Assert.Contains("Male", drawn);
    Assert.Contains("Driven", drawn);
    Assert.Contains("Lever", drawn);
  }
}
