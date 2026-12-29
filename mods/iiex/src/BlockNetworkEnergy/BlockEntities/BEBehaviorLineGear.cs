using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// The line gear a cast main shaft cell carries: it meshes the wheel with every partner in the side cells across the
/// shaft, through the cell's <see cref="BEBehaviorMpMesh"/>, one mesh per pair, so a wheel between two partners is an
/// idler.
/// </summary>
[BlockEntityBehaviorRegister]
public class BEBehaviorLineGear(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity) {
  private const string DragKey = "lineGearDragNm";
  private const string StrainKey = "lineGearStrain";
  private const int WatchMs = 2000;
  private const float DragStepNm = 10f;

  // N*m the meshes of this wheel put on the line that drives them, to the nearest 10.
  private float _dragNm;

  // Strain this wheel holds apart from its meshes, 0 to 1.
  private float _strain;

  /// <summary>The strain the wheel takes with it, 0 to 1: what it was fitted with or has kept, and the most one of its
  /// meshes has gained on it since.</summary>
  internal float Strain =>
    Math.Min(1f, _strain + Meshes.Select(Gain).DefaultIfEmpty(0f).Max());

  private static float Gain(MpMesh mesh) =>
    Math.Max(0f, mesh.Strain - mesh.StartStrain);

  private IReadOnlyList<MpMesh> Meshes =>
    Blockentity.GetBehavior<BEBehaviorMpMesh>()?.Meshes ?? [];

  private BEBehaviorLineGear? Far(MpMesh mesh) =>
    Blockentity
      .Api?.World.BlockAccessor.GetBlockEntity(mesh.FarCell)
      ?.GetBehavior<BEBehaviorLineGear>();

  /// <summary>Sets the strain of the wheel now on the cell; call before <see cref="Mesh"/>.</summary>
  internal void Keep(float strain) {
    _strain = strain;
    Blockentity.MarkDirty();
  }

  /// <summary>The wheel fitted, 16, 21 or 11; 0 when the cell carries none.</summary>
  public int Wheel =>
    (Blockentity.Block as BlockCastIronLineGearShaft)?.Wheel ?? 0;

  /// <summary>True when a line gear is fitted.</summary>
  public bool Fitted => Wheel != 0;

  /// <summary>The cells of the partners this wheel meshes with: the side cells holding a fitted wheel it meshes with.</summary>
  public IReadOnlyList<BlockPos> Partners =>
    Fitted
    && Blockentity.Api?.World.BlockAccessor is { } accessor
    && (Blockentity.Block as BlockCastIronLineGearShaft)?.Orientation
      is { } orientation
      ? LineGearFit.Partners(accessor, Pos, Wheel, orientation)
      : [];

  /// <summary>Holds a mesh to every partner, replacing one already held to the same cell; the partner keeps the record
  /// of it. Server side; does nothing when no wheel is fitted or none stands beside it.</summary>
  public void Mesh() {
    if (
      !Fitted
      || Blockentity.Api is not { Side: EnumAppSide.Server } api
      || Blockentity.GetBehavior<BEBehaviorMpMesh>() is not { } meshes
    )
      return;
    foreach (BlockPos cell in Partners) {
      if (
        api.World.BlockAccessor.GetBlock(cell)
        is not BlockCastIronLineGearShaft far
      )
        continue;
      meshes.Connect(
        NodeKey.Centre(Pos),
        NodeKey.Centre(cell),
        LineGearMesh.Teeth(Wheel),
        LineGearMesh.Teeth(far.Wheel),
        LineGearMesh.RatingNm(Wheel, far.Wheel),
        LineGearMesh.UltimateNm(Wheel, far.Wheel),
        LineGearMesh.Efficiency
      );
      BlockEntity? partner = api.World.BlockAccessor.GetBlockEntity(cell);
      float brought = Math.Max(
        _strain,
        partner?.GetBehavior<BEBehaviorLineGear>()?._strain ?? 0f
      );
      if (brought > 0f && MeshTo(meshes, cell) is { } mesh) {
        mesh.Strain = brought;
        mesh.StartStrain = brought;
        if (
          partner?.GetBehavior<BEBehaviorMpMesh>() is { } recorded
          && MeshTo(recorded, Pos) is { } record
        )
          record.StartStrain = brought;
      }
    }
  }

  private static MpMesh? MeshTo(BEBehaviorMpMesh meshes, BlockPos cell) =>
    meshes.Meshes.FirstOrDefault(m => m.FarCell.Equals(cell));

  /// <summary>Takes off every mesh of this wheel, held or recorded, leaving the partners keyed and idle. This wheel
  /// keeps <see cref="Strain"/>; each partner keeps what the mesh taken off it has gained on it.</summary>
  public void Unmesh() {
    float strain = Strain;
    foreach (MpMesh mesh in Meshes)
      Far(mesh)?.Release(Pos);
    Blockentity.GetBehavior<BEBehaviorMpMesh>()?.Disconnect();
    if (strain > _strain)
      Keep(strain);
  }

  /// <summary>Takes the meshes of a stripped wheel off with its strain. Each partner keeps what its mesh has gained on
  /// it, but for the one in <paramref name="failed"/>, the cell of the mesh that broke; null when none did.</summary>
  internal void Spend(BlockPos? failed) {
    foreach (MpMesh mesh in Meshes)
      if (!mesh.FarCell.Equals(failed))
        Far(mesh)?.Release(Pos);
    Blockentity.GetBehavior<BEBehaviorMpMesh>()?.Disconnect();
    Keep(0f);
  }

  // Moves what the mesh to the cell has gained into the wheel's own strain before it comes off; the meshes left
  // standing count only what they gain past that.
  private void Release(BlockPos cell) {
    float gain = Meshes
      .Where(m => m.FarCell.Equals(cell))
      .Select(Gain)
      .DefaultIfEmpty(0f)
      .Max();
    if (gain <= 0f)
      return;
    foreach (MpMesh mesh in Meshes)
      if (!mesh.FarCell.Equals(cell))
        mesh.StartStrain += gain;
    Keep(Math.Min(1f, _strain + gain));
  }

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    if (
      api.Side != EnumAppSide.Server
      || Blockentity.GetBehavior<BEBehaviorMpMesh>() is not { } meshes
    )
      return;
    meshes.Stripped -= OnStripped;
    meshes.Stripped += OnStripped;
    Blockentity.RegisterGameTickListener(_ => WatchDrag(), WatchMs);
  }

  /// <summary>Reads the torque the meshes of this wheel put on the line that drives them from the run and marks the
  /// block dirty when its shown figure changes. Server side.</summary>
  public void WatchDrag() {
    float drag =
      System.MathF.Round(
        MpRun.DragNm(
          (Blockentity as BlockEntityNetworkNode)?.NetworkSystem,
          Pos
        ) / DragStepNm
      ) * DragStepNm;
    if (drag == _dragNm)
      return;
    _dragNm = drag;
    Blockentity.MarkDirty();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetFloat(DragKey, _dragNm);
    if (_strain > 0f)
      tree.SetFloat(StrainKey, _strain);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldAccessForResolve
  ) {
    base.FromTreeAttributes(tree, worldAccessForResolve);
    _dragNm = tree.GetFloat(DragKey);
    _strain = tree.GetFloat(StrainKey);
  }

  /// <summary>Appends a line per mesh naming the partner wheel, its side and the ratio, or that no gear is meshed, then
  /// the highest strain of the wheel and of the meshes it holds or is recorded in, once it has begun.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!Fitted)
      return;
    IReadOnlyList<MpMesh> meshes = Meshes;
    IBlockAccessor? accessor = Blockentity.Api?.World.BlockAccessor;
    foreach (MpMesh mesh in meshes) {
      if (
        accessor?.GetBlock(mesh.FarCell) is not BlockCastIronLineGearShaft far
      )
        continue;
      dsc.AppendLine(
        Lang.Get(
          "iiex:linegear-meshed",
          far.Wheel,
          LineGearFit.Side(Pos, mesh.FarCell),
          System.MathF.Round(
            LineGearMesh.Teeth(Wheel) / (float)LineGearMesh.Teeth(far.Wheel),
            2
          )
        )
      );
    }
    if (meshes.Count == 0)
      dsc.AppendLine(Lang.Get("iiex:linegear-unmeshed"));
    if (meshes.Count > 0 && _dragNm > 0f)
      dsc.AppendLine(Lang.Get("iiex:linegear-drag", _dragNm));
    float strain = meshes.Select(m => m.Strain).Append(_strain).Max();
    if (strain > 0f)
      dsc.AppendLine(
        Lang.Get("iiex:linegear-strain", System.MathF.Round(strain * 100f))
      );
  }

  private void OnStripped(MpMesh broken, NodeKey driven) {
    if (Blockentity.Api?.World is not { } world)
      return;
    BlockPos far = broken.FarCell;
    BlockPos lost = LineGearMesh.Lost(
      Pos,
      Wheel,
      far,
      (world.BlockAccessor.GetBlock(far) as BlockCastIronLineGearShaft)?.Wheel
        ?? 0,
      driven.Pos
    );
    if (world.BlockAccessor.GetBlock(lost) is BlockCastIronLineGearShaft gear)
      gear.Strip(world, lost, lost.Equals(Pos) ? far : Pos);
  }
}
