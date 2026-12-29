using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests.Machining;

/// <summary>A mounted piece that rides its anchor's parent element as the job clip poses it, and the mount's own rotation.</summary>
public sealed class MountedCarrierTests : IDisposable {
  private static readonly string DrawFixtures = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Harness",
    "Fixtures",
    "draw"
  );

  private static readonly BlockPos Here = new(0, 64, 0);

  private static MachineKind Kind = null!;
  private static TestCuts Registry = null!;

  private sealed class RideHost : BlockEntityMachineTool {
    protected override MachineKind? Kind => MountedCarrierTests.Kind;

    private readonly ToolJobBridge _bridge = new();

    protected override JobRegistry Jobs =>
      _bridge.Of(MountedCarrierTests.Kind, Registry, Materials, Api?.World);
  }

  private readonly TestWorld _w;
  private readonly Item _blank;

  public MountedCarrierTests() {
    TestLang.Init();
    _w = new TestWorld().ClientAssets("drawfix", DrawFixtures);
    _w.ClientTesselates = true;
    _w.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    _blank = _w.RegisterItem("drawfix:blank");
    _w.RegisterItem("drawfix:turned");
    _blank.Shape = new CompositeShape {
      Base = new AssetLocation("drawfix:oneface"),
    };
    Kind = KindWith(Bed(), new MachineMount("drawfix:blank", "bed"));
    Registry = new TestCuts();
    Registry.Contribute(
      MachiningTestData.Job(
        "turn",
        "drawfix:blank",
        "drawfix:turned",
        material: "castiron"
      )
    );
  }

  public void Dispose() => _w.Dispose();

  private static MachineAnchor Bed() =>
    new("bed", new Vector3(6f, 10f, 12f), Vector3.Zero, 1f) {
      Parent = "MovableBed",
    };

  private static MachineKind KindWith(
    MachineAnchor anchor,
    params MachineMount[] mounts
  ) =>
    new(
      "drawfix:shaper",
      10f,
      0f,
      [anchor],
      [
        new MachineKindStep(
          "turn",
          CutMotion.Rotary,
          822f,
          "cutter",
          "bed",
          null
        ),
      ],
      MachineFeed.Held,
      mounts,
      null
    );

  private RideHost Stand() {
    var block = TestBlocks.Configure(new Block(), "drawfix:shaper", 9301);
    block.DrawType = EnumDrawType.JSON;
    block.Shape = new CompositeShape {
      Base = new AssetLocation("drawfix:oneface"),
    };
    var host = new RideHost();
    _w.Place(Here, block, host);
    _w.Initialize(host);
    host.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new ItemStack(
      _blank
    );
    return host;
  }

  private static float[] Apply(float[] m, Vector3 p) =>
    [
      m[0] * p.X + m[4] * p.Y + m[8] * p.Z + m[12],
      m[1] * p.X + m[5] * p.Y + m[9] * p.Z + m[13],
      m[2] * p.X + m[6] * p.Y + m[10] * p.Z + m[14],
    ];

  private static Vector3 Turn(Vector3 p, Vector3 axis, float degrees) =>
    Vector3.Transform(
      p,
      Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f)
    );

  private static Vector3 TurnAll(Vector3 p, Vector3 degrees) {
    p = Turn(p, Vector3.UnitZ, degrees.Z);
    p = Turn(p, Vector3.UnitY, degrees.Y);
    return Turn(p, Vector3.UnitX, degrees.X);
  }

  // Fails when Compose multiplies the parent pose before the block rotation, after the anchor's placement, or on the
  // wrong side of the spindle turn: the pose moves a point of the element at rest, the block turns the result.
  [Fact]
  public void The_parent_pose_sits_between_the_block_rotation_and_the_spindle_turn() {
    MachineAnchor anchor = Bed() with {
      Rotation = new Vector3(0f, 30f, 0f),
      Scale = 0.5f,
    };
    var blockTurn = new Vec3f(0f, 90f, 0f);
    var mountTurn = new Vector3(0f, 90f, 0f);
    var spindle = new MachineSpindle(EnumAxis.Z, new Vector3(8f, 8f, 0f), 0f);
    const float angle = 0.6f;
    float[] pose = Mat4f.Create();
    Mat4f.Translate(pose, pose, 0.25f, 0f, 0f);
    Mat4f.RotateY(pose, pose, 90f * MathF.PI / 180f);

    float[] m = MachineAnchors.Compose(
      anchor,
      blockTurn,
      spindle,
      angle,
      pose,
      mountTurn
    );

    foreach (
      Vector3 mesh in new[]
      {
        new Vector3(0.5f, 0.5f, 0.5f),
        new Vector3(1f, 0.5f, 0f),
        new Vector3(0.25f, 0.75f, 0.5f),
      }
    ) {
      Vector3 p = (mesh - new Vector3(0.5f)) * anchor.Scale;
      p = TurnAll(p, mountTurn);
      p = TurnAll(p, anchor.Rotation);
      p += anchor.Origin / 16f;
      Vector3 through = spindle.Through / 16f;
      p = Turn(p - through, Vector3.UnitZ, angle * 180f / MathF.PI) + through;
      float[] posed = Apply(pose, p);
      Vector3 inCell =
        TurnAll(
          new Vector3(posed[0], posed[1], posed[2]) - new Vector3(0.5f),
          new Vector3(blockTurn.X, blockTurn.Y, blockTurn.Z)
        ) + new Vector3(0.5f);

      Assert.Equal(inCell.X, Apply(m, mesh)[0], 4);
      Assert.Equal(inCell.Y, Apply(m, mesh)[1], 4);
      Assert.Equal(inCell.Z, Apply(m, mesh)[2], 4);
    }
  }

  // Fails when the carried piece has no glow or the carrier takes one (mutant: Rides hands MountedGlow to both).
  [Fact]
  public void The_carried_piece_glows_and_its_carrier_does_not() {
    Kind = KindWith(
      Bed(),
      new MachineMount("drawfix:blank", "bed", "drawfix:oneface")
    );
    RideHost host = Stand();
    ItemStack piece = host.Inventory[
      BlockEntityMachineTool.WorkSlot
    ].Itemstack!;
    piece.Collectible.SetTemperature(_w.ClientApi.World, piece, 900f);
    host.Api = _w.ClientApi;

    IReadOnlyList<MotionAttachment> carried = Carried(host);

    Assert.Equal(2, carried.Count);
    Assert.Equal(900f, carried[0].Glow!()!.Value.WorkTempC);
    Assert.Null(carried[1].Glow);
  }

  // Fails when a tool that draws no piece by motion leaves a parented mount out of its chunk mesh.
  [Fact]
  public void A_parented_anchor_without_motion_draws_its_piece_in_the_chunk_mesh() {
    Stand();

    Assert.NotEmpty(DrawnCell.Of(_w, Here).Meshes.Where(m => !m.FromBlock));
  }

  // Fails when a null SpindleAngleRad leaves the piece still while cutting, turns it while not cutting, or turns it at
  // another rate than the spindle's.
  [Fact]
  public void A_piece_with_no_driven_angle_turns_at_the_spindle_s_rate_while_cutting() {
    Kind = KindWith(Bed(), new MachineMount("drawfix:blank", "bed")) with {
      Spindle = new MachineSpindle(EnumAxis.Y, new Vector3(8f, 0f, 8f), 90f),
    };
    RideHost host = Stand();
    host.Api = _w.ClientApi;
    long now = 5000;
    _w.ClientApi.InWorldEllapsedMilliseconds.Returns(_ => now);
    System.Func<Matrix4x4> place = Carried(host)[0].Place!;
    var arm = new Vector3(16f, 0f, 8f);
    Vector3 At() => Vector3.Transform(arm, place());
    Vector3 rest = At();

    now += 1000;
    Assert.Equal(rest, At());

    ReflectionHelpers.SetField(host, "_cutting", true);
    now += 1000;
    Vector3 quarter = At();
    Vector3 through = new(8f, 0f, 8f);
    Vector3 expected = through + Turn(rest - through, Vector3.UnitY, 90f);
    Assert.Equal(expected.X, quarter.X, 3);
    Assert.Equal(expected.Z, quarter.Z, 3);

    ReflectionHelpers.SetField(host, "_cutting", false);
    now += 1000;
    Assert.Equal(quarter, At());
  }

  private static IReadOnlyList<MotionAttachment> Carried(
    BlockEntityMachineTool host
  ) =>
    (IReadOnlyList<MotionAttachment>)
      typeof(BlockEntityMachineTool)
        .GetMethod(
          "PieceAttachments",
          System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.NonPublic
        )!
        .Invoke(host, null)!;

  // Fails when MountedDraw takes the anchor's parent from nowhere, so a parented mount reads as rest.
  [Fact]
  public void The_mounted_draw_names_the_anchor_that_carries_the_parent() {
    var draw = Stand().MountedDraw()!.Value;

    Assert.Equal("MovableBed", draw.Anchor.Parent);
  }

  // Fails when the mount's rotation is dropped, or applied before the anchor's rotation instead of after.
  [Fact]
  public void A_mount_rotation_turns_the_piece_after_the_anchor_rotation() {
    MachineAnchor anchor = Bed() with { Rotation = new Vector3(90f, 0f, 0f) };
    float[] plain = MachineAnchors.Compose(
      anchor,
      new Vec3f(),
      null,
      0f,
      null,
      Vector3.Zero
    );
    float[] turned = MachineAnchors.Compose(
      anchor,
      new Vec3f(),
      null,
      0f,
      null,
      new Vector3(0f, 90f, 0f)
    );

    // The mesh point half a block along X from its centre lands at the anchor's origin plus Rx(90) * Ry(90) * (0.5, 0, 0).
    Assert.Equal(anchor.Origin.X / 16f, Through(turned)[0], 4);
    Assert.Equal(anchor.Origin.Y / 16f + 0.5f, Through(turned)[1], 4);
    Assert.Equal(anchor.Origin.Z / 16f, Through(turned)[2], 4);
    Assert.Equal(anchor.Origin.X / 16f + 0.5f, Through(plain)[0], 4);
  }

  private static float[] Through(float[] m) =>
    [
      m[0] + m[4] * 0.5f + m[8] * 0.5f + m[12],
      m[1] + m[5] * 0.5f + m[9] * 0.5f + m[13],
      m[2] + m[6] * 0.5f + m[10] * 0.5f + m[14],
    ];

  private sealed class SourceItem : Item, IContainedMeshSource {
    public int Generated;

    public MeshData GenMesh(
      ItemSlot slot,
      ITextureAtlasAPI targetAtlas,
      BlockPos atBlockPos
    ) {
      Generated++;
      return new MeshData(4, 6);
    }

    public string GetMeshCacheKey(ItemSlot slot) =>
      "stage-" + slot.Itemstack.Attributes.GetInt("stage");
  }

  // Fails when the piece mesh is keyed by item code alone (mutant: key by code only).
  [Fact]
  public void Mounted_piece_keys_by_its_mesh_source() {
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    ((ICoreAPI)capi).ObjectCache.Returns([]);
    var item = new SourceItem { Code = new AssetLocation("walk:blank") };
    ItemStack Stage(int stage) {
      var stack = new ItemStack(item);
      stack.Attributes.SetInt("stage", stage);
      return stack;
    }

    MeshData? one = MachineToolRenderer.PieceMesh(capi, null!, Stage(1));
    MeshData? two = MachineToolRenderer.PieceMesh(capi, null!, Stage(2));
    MeshData? oneAgain = MachineToolRenderer.PieceMesh(capi, null!, Stage(1));

    Assert.NotSame(one, two);
    Assert.Same(one, oneAgain);
    Assert.Equal(2, item.Generated);
  }

  // Fails when a hidden element of an item's shape is still meshed (mutant: Build takes the whole item whatever is
  // hidden).
  [Fact]
  public void A_hidden_element_is_left_out_of_the_mounted_mesh() {
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    ((ICoreAPI)capi).ObjectCache.Returns([]);
    var shape = new Shape {
      Elements =
      [
        new ShapeElement { Name = "Body" },
        new ShapeElement { Name = "Lid" },
      ],
      Textures = [],
    };
    var item = new Item {
      Code = new AssetLocation("walk:lidded"),
      Shape = new CompositeShape { Base = new AssetLocation("walk:lidded") },
    };
    capi.TesselatorManager.GetCachedShape(item.Shape.Base).Returns(shape);
    ITesselatorAPI tesselator = Substitute.For<ITesselatorAPI>();

    MachineToolRenderer.PieceMesh(
      capi,
      tesselator,
      new ItemStack(item),
      ["Lid"]
    );

    var drawn = (Shape)
      Assert
        .Single(
          tesselator.ReceivedCalls(),
          c => c.GetMethodInfo().Name == nameof(tesselator.TesselateShape)
        )
        .GetArguments()[1]!;
    Assert.Equal(["Body"], drawn.Elements.Select(e => e.Name));
  }
}
