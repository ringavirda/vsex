using System;
using System.Collections.Generic;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>A motion renderer on a render API that counts and allocates nothing, the camera by the origin looking
/// north.</summary>
internal sealed class MotionCostRig {
  private static readonly EnumRenderStage[] Stages =
  [
    EnumRenderStage.Before,
    EnumRenderStage.ShadowFar,
    EnumRenderStage.ShadowNear,
    EnumRenderStage.Opaque,
  ];

  private readonly Quiet<ICoreClientAPI> _capi = new();
  private readonly FrustumCulling _culler = new();
  private readonly Vec3d _eye = new(0.5, 1.5, 0.5);

  public Quiet<IRenderAPI> Render { get; } = new();

  public Quiet<IBlockAccessor> Blocks { get; } = new();

  public MotionRenderer Renderer { get; }

  /// <summary>Made before the twins that are to be taken: their parts read light through this rig.</summary>
  public MotionCostRig(TestWorld world) {
    var shader = new Quiet<IShaderProgram>();
    var shaders = new Quiet<IShaderAPI>().Answer(
      "GetProgramByName",
      shader.Object
    );
    var player = new Quiet<IClientPlayer>()
      .Answer("PlayerUID", Guid.NewGuid().ToString())
      .Answer("Entity", new EntityPlayer { CameraPos = _eye });
    var client = new Quiet<IClientWorldAccessor>().Answer(
      "Player",
      player.Object
    );
    _culler.UpdateViewDistance(128);
    Render
      .Answer("DefaultFrustumCuller", _culler)
      .Answer("CurrentActiveShader", shader.Object)
      .Answer("CurrentProjectionMatrix", Mat4f.Create())
      .Answer("CurrentModelviewMatrix", Mat4f.Create())
      .Answer("CameraMatrixOriginf", Mat4f.Create())
      .Answer("UploadMesh", new Ref());
    Blocks.Answer("GetBlock", new Block()).Answer("GetLightRGBs", new Vec4f());
    client.Answer("BlockAccessor", Blocks.Object);
    _capi
      .Answer("Render", Render.Object)
      .Answer("World", client.Object)
      .Answer("Shader", shaders.Object)
      .Answer("ObjectCache", new Dictionary<string, object>())
      .Answer("Event", new Quiet<IClientEventAPI>().Object)
      .Answer("BlockTextureAtlas", world.ClientApi.BlockTextureAtlas);
    world.ClientApi.ObjectCache["exlib-motion-view"] = MotionView.For(
      _capi.Object
    );
    Renderer = MotionRenderer.For(_capi.Object);
    // The world's own renderer culls through this view too.
    Look(shadow: false);
  }

  /// <summary>Meshes, texture meshes and instance buffers uploaded so far.</summary>
  public int Uploads =>
    Render.Calls(nameof(IRenderAPI.UploadMesh))
    + Render.Calls(nameof(IRenderAPI.UpdateMesh))
    + Render.Calls(nameof(IRenderAPI.UploadMultiTextureMesh));

  /// <summary>Takes a client twin's parts and step into <see cref="Renderer"/> and gives it an api that allocates
  /// nothing, reading blocks through <paramref name="blocks"/>.</summary>
  public void Take(
    TestWorld world,
    BlockEntity twin,
    Quiet<IBlockAccessor> blocks
  ) {
    BEBehaviorMotion motion = twin.GetBehavior<BEBehaviorMotion>()!;
    motion.OnTesselation(
      NSubstitute.Substitute.For<ITerrainMeshPool>(),
      world.DrawTesselator
    );
    MotionRenderer
      .For(world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);
    foreach (MotionPart part in motion.Parts)
      Renderer.Add(part);
    Renderer.Stepped +=
      (Action<float>)
        Delegate.CreateDelegate(typeof(Action<float>), motion, "Step");
    // The world's own api is a substitute, which allocates on every call.
    blocks.Answer("GetBlock", twin.Block);
    twin.Api = new Quiet<ICoreClientAPI>()
      .Answer("Side", EnumAppSide.Client)
      .Answer("ModLoader", new Quiet<IModLoader>().Object)
      .Answer("Assets", world.ClientApi.Assets)
      .Answer("Logger", world.ClientApi.Logger)
      .Answer(
        "World",
        new Quiet<IClientWorldAccessor>()
          .Answer("BlockAccessor", blocks.Object)
          .Answer("Logger", world.ClientApi.Logger)
          .Answer(
            "GetItem",
            (object? code) => world.World.GetItem((AssetLocation)code!)
          )
          .Answer(
            "GetBlock",
            (object? code) => world.World.GetBlock((AssetLocation)code!)
          )
          .Object
      )
      .Answer("Render", Render.Object)
      .Answer("Event", new Quiet<IClientEventAPI>().Object)
      .Object;
  }

  private void Look(bool shadow) {
    _culler.CalcFrustumEquations(
      new BlockPos(0, 1, 0),
      shadow ? Wide : Ahead,
      Place
    );
    _culler.shadowRangeX = _culler.shadowRangeZ = 60;
  }

  /// <summary>One frame of every stage.</summary>
  /// <param name="stepped">Run after the renderer's first stage, as a machine's own frame listener.</param>
  /// <returns>Bytes allocated by the renderer and <paramref name="stepped"/>, not by the culler's setup between the
  /// stages.</returns>
  public long Frame(Action? stepped = null) {
    long bytes = 0;
    foreach (EnumRenderStage stage in Stages) {
      Look(stage is EnumRenderStage.ShadowFar or EnumRenderStage.ShadowNear);
      long before = GC.GetAllocatedBytesForCurrentThread();
      Renderer.OnRenderFrame(0.016f, stage);
      if (stage == EnumRenderStage.Before)
        stepped?.Invoke();
      bytes += GC.GetAllocatedBytesForCurrentThread() - before;
    }
    return bytes;
  }

  private static readonly double[] Wide =
  [
    0.001,
    0,
    0,
    0,
    0,
    0.001,
    0,
    0,
    0,
    0,
    0.001,
    0,
    0,
    0,
    0,
    1,
  ];

  // A view 90 degrees wide and high, looking north.
  private static readonly double[] Ahead =
  [
    1,
    0,
    0,
    0,
    0,
    1,
    0,
    0,
    0,
    0,
    -1.0002,
    -1,
    0,
    0,
    -0.20002,
    0,
  ];

  private static readonly double[] Place =
  [
    1,
    0,
    0,
    0,
    0,
    1,
    0,
    0,
    0,
    0,
    1,
    0,
    -0.5,
    -1.5,
    -0.5,
    1,
  ];

  private sealed class Ref : MeshRef {
    public override bool Initialized => true;
  }
}
