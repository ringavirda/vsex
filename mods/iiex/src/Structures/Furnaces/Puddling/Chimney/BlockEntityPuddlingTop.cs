using System;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using IronIndustryExpanded.Items.Forgings;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;

/// <summary>The puddling chimney's top: the damper's bit, and the chain hung from it to the pull straight
/// below.</summary>
[BlockEntityRegister]
public class BlockEntityPuddlingTop : BlockEntityStackDamper {
  private const string ChainKey = "chain";
  private const string DropKey = "chainDrop";

  private static readonly Vec3i Eye = new(0, 0, 2);

  // Voxels of the top's shape facing north: the middle of the shackle's top bar where it rests in the lever's long eye.
  private static readonly Vector3 EyeRest = new(8f, 13.26f, 36.41f);

  private static readonly AssetLocation LinkShape = new(
    "iiex",
    "shapes/furnace/puddlingchain.json"
  );

  // Voxels: one length of chain item, the mesh's foot above the ring's pivot, the drawn link pitch, and the drawn
  // heights of the shackle's foot and of the middle of its top bar.
  private const float LengthVoxels = 36f;
  private const float FootLift = 3f;
  private const float LinkPitch = 1.55f;
  private const float ShackleFoot = 4.65f;
  private const float ShackleBar = 6.55f;

  private ChainRenderer? _chain;

  /// <summary>Lengths of chain hung; 0 is none.</summary>
  public int Chain { get; private set; }

  /// <summary>Cells from the pull up to this part's principal; read only while <see cref="Chain"/> is over
  /// 0.</summary>
  public int ChainDrop { get; private set; }

  protected override int AnchorScanBelow => 17;

  /// <summary>The cell of the lever's eye, the one the chain hangs from.</summary>
  public BlockPos EyeCell {
    get {
      Vec3i off = ExOrientation.RotateOffset(
        Eye.X,
        Eye.Y,
        Eye.Z,
        ExOrientation.AngleFromSide(Block.Variant["side"])
      );
      return Pos.AddCopy(off.X, off.Y, off.Z);
    }
  }

  // Voxels from the ring to the eye at rest, the eye's principal drop cells over the pull.
  private static float RestLength(int drop) =>
    Vector3.Distance(
      BlockEntityPuddlingPull.RingRest,
      EyeRest + new Vector3(0f, 16f * drop, -16f * Eye.Z)
    );

  /// <summary>Lengths of chain item that reach a pull <paramref name="drop"/> cells below the principal.</summary>
  internal static int LengthsFor(int drop) =>
    (int)MathF.Ceiling(RestLength(drop) / LengthVoxels);

  // A pull loaded with this part may not be initialised yet.
  private BlockEntityPuddlingPull? Pull =>
    Chain > 0
    && Api.World.BlockAccessor.GetBlockEntity(EyeCell.DownCopy(ChainDrop))
      is BlockEntityPuddlingPull { Api: not null } pull
      ? pull
      : null;

  /// <summary>Hangs <paramref name="lengths"/> of chain to the pull <paramref name="drop"/> cells below the
  /// principal; 0 lengths takes it off.</summary>
  internal void Hang(int lengths, int drop) {
    BlockEntityPuddlingPull? was = Pull;
    Chain = lengths;
    ChainDrop = drop;
    MarkDirty(true);
    was?.ShowThrow();
    ApplyPose();
  }

  /// <summary>The chain's lengths as one stack, taking the chain off; null when none hangs.</summary>
  internal ItemStack? TakeChain() {
    if (
      Chain <= 0
      || Api.World.GetItem(
        new AssetLocation("iiex", ChainItemDefinitions.ChainCode)
      )
        is not { } item
    )
      return null;
    var stack = new ItemStack(item, Chain);
    Hang(0, ChainDrop);
    return stack;
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    Pull?.Rest();
    Redraw();
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Redraw();
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Api?.Side == EnumAppSide.Server && TakeChain() is { } chain)
      Api.World.SpawnItemEntity(chain, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    base.OnBlockBroken(byPlayer);
  }

  public override void OnBlockRemoved() {
    BlockEntityPuddlingPull? was =
      Api?.Side == EnumAppSide.Client ? Pull : null;
    Chain = 0;
    was?.ShowThrow();
    Undraw();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    Undraw();
    base.OnBlockUnloaded();
  }

  private void Undraw() {
    _chain?.Dispose();
    _chain = null;
  }

  // The renderer reads both ends each frame, so a pull that loads or is replaced later needs no new one.
  private void Redraw() {
    if (Api is not ICoreClientAPI capi)
      return;
    Undraw();
    if (
      Chain <= 0
      || this.IsOverAir()
      || ChainCells(capi, ChainDrop, out int atlas) is not { } cells
    )
      return;
    _chain = new ChainRenderer(capi, cells, atlas, ChainFoot, EyeNow);
    capi.Event.RegisterRenderer(_chain, EnumRenderStage.Opaque);
  }

  // The chain to a pull drop cells below, its foot at the origin and the shackle's bar in this block's turn; null
  // without the link's shape.
  private MeshData[]? ChainCells(ICoreClientAPI capi, int drop, out int atlas) {
    atlas = 0;
    if (ExMeshCache.SharedShape(capi, LinkShape) is not { } shape)
      return null;
    var textures = new ShapeTextureSource(capi, shape, LinkShape.ToString());
    atlas = textures["iron5"].atlasTextureId;
    MeshData Part(string name) {
      capi.Tesselator.TesselateShape(
        "puddlingchain",
        shape,
        out MeshData mesh,
        textures,
        selectiveElements: [name + "/*"]
      );
      return mesh;
    }
    float length = RestLength(drop) - FootLift - (ShackleBar - ShackleFoot);
    MeshData[] cells = ChainMesh.Build(Part("Pair"), length, LinkPitch);
    cells[^1]
      .AddMeshData(
        Part("Shackle").Translate(0f, (length - ShackleFoot) / 16f, 0f)
      );
    // The renderer only tips the mesh, so the shackle's bar takes the block's turn here.
    float turn =
      ExOrientation.AngleFromSide(Block.Variant["side"]) * GameMath.DEG2RAD;
    foreach (MeshData cell in cells)
      cell.Rotate(new Vec3f(), 0f, turn, 0f);
    return cells;
  }

  private (Vec3d Eye, BlockPos Pull, int Block, MeshData Mesh)? _ghost;

  /// <summary>The chain as it would hang from the lever to the pull at <paramref name="pull"/>, in block units
  /// from that cell's corner; the same instance while neither end moves. Client side only.</summary>
  /// <returns>Null when the chain's shape is absent or the lever has no motion.</returns>
  internal MeshData? ChainGhost(BlockPos pull) {
    if (Api is not ICoreClientAPI capi || EyeNow() is not { } eye)
      return null;
    if (
      _ghost is { } kept
      && kept.Eye.Equals(eye)
      && kept.Pull.Equals(pull)
      && kept.Block == Block.Id
    )
      return kept.Mesh;
    if (ChainCells(capi, Pos.Y - pull.Y, out _) is not { } cells)
      return null;
    MeshData mesh = cells[0];
    foreach (MeshData cell in cells[1..])
      mesh.AddMeshData(cell);

    // The ring moves with the lever, so the chain keeps the line it has with both at rest.
    Vec3d ring = InWorld(pull, BlockEntityPuddlingPull.RingRest);
    Vec3d up = InWorld(Pos, EyeRest).Sub(ring);
    double length = up.Length();
    Vec3d foot = eye.SubCopy(up.X, up.Y, up.Z);
    double lift = FootLift / 16.0 / length;
    mesh.MatrixTransform(
      new Matrixf()
        .Identity()
        .Translate(
          foot.X + up.X * lift - pull.X,
          foot.Y + up.Y * lift - pull.Y,
          foot.Z + up.Z * lift - pull.Z
        )
        .RotateX((float)Math.Atan2(up.Z, up.Y))
        .RotateZ(-(float)Math.Asin(up.X / length))
        .Values
    );
    _ghost = (eye, pull.Copy(), Block.Id, mesh);
    return mesh;
  }

  private Vec3d? EyeNow() =>
    GetBehavior<BEBehaviorMotion>() is { } motion
      ? InWorld(Pos, Vector3.Transform(EyeRest, motion.PoseOf("Lever")))
      : null;

  private Vec3d? ChainFoot() {
    if (
      Pull is not { } pull
      || pull.Block.Variant["side"] != Block.Variant["side"]
      || pull.GetBehavior<BEBehaviorMotion>() is not { } motion
      || EyeNow() is not { } eye
    )
      return null;
    Vec3d ring = InWorld(
      pull.Pos,
      Vector3.Transform(BlockEntityPuddlingPull.RingRest, motion.PoseOf("Ring"))
    );
    Vec3d up = eye.SubCopy(ring.X, ring.Y, ring.Z);
    double lift = FootLift / 16.0 / up.Length();
    return ring.Add(up.X * lift, up.Y * lift, up.Z * lift);
  }

  // A point in voxels of a north shape, as the block at pos turned as this one draws it.
  private Vec3d InWorld(BlockPos pos, Vector3 point) {
    var (x, z) = ExOrientation.RotateXZ(
      point.X / 16.0 - 0.5,
      point.Z / 16.0 - 0.5,
      ExOrientation.AngleFromSide(Block.Variant["side"])
    );
    return new Vec3d(pos.X + 0.5 + x, pos.Y + point.Y / 16.0, pos.Z + 0.5 + z);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (IsConstructed)
      dsc.AppendLine(ChainLine(Chain));
  }

  /// <summary>The info line for <paramref name="lengths"/> of chain hung, 0 for none.</summary>
  internal static string ChainLine(int lengths) =>
    lengths > 0
      ? Lang.Get(IiexLang.PuddlingChainHung, lengths)
      : Lang.Get(IiexLang.PuddlingChainNone);

  protected override void ApplyPose() {
    base.ApplyPose();
    Pull?.ShowThrow();
  }

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state.Int(ChainKey, () => Chain, v => Chain = v);
    state.Int(DropKey, () => ChainDrop, v => ChainDrop = v);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    int chain = Chain;
    int drop = ChainDrop;
    BlockEntityPuddlingPull? was =
      Api?.Side == EnumAppSide.Client ? Pull : null;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side == EnumAppSide.Client && chain != Chain) {
      was?.ShowThrow();
      Pull?.ShowThrow();
    }
    if (
      Api?.Side == EnumAppSide.Client
      && (chain != Chain || drop != ChainDrop)
    )
      Redraw();
  }
}
