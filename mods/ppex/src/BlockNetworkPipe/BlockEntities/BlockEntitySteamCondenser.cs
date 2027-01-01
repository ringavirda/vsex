using System;
using ExpandedLib;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using PipesAndPowerExpanded.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;

/// <summary>
/// The steam condenser's logic. Each tick it passes water through its W/E faces - the side filled to
/// the larger share of its capacity is the inlet, the other the outlet - and condenses steam drawn
/// from the north line into that through-flow. A brim-full inlet passes all the outlet has room
/// for, any other only what brings the two to one level. While it passes water on and leaves the outlet brim-full it holds the outlet at
/// the inlet's <see cref="WaterLine.Pressure"/>. An unplumbed face leaks: no outlet sprays the
/// backed-up water (plus condensate) out, no water line at all vents drawn steam as gas.
/// </summary>
[BlockEntityRegister]
public class BlockEntitySteamCondenser : BlockEntity {
  private long _tickId;

  // Client-display mirror, synced via the tree.
  private bool _condensing;

  /// <summary>True when steam stood at the inlet on the last tick and the outlet run had no room
  /// for its water; synced.</summary>
  private bool _outletFull;

  private BlockSteamCondenser? CondenserBlock => Block as BlockSteamCondenser;

  /// <summary>The pipe network across one of the condenser's connector faces, or <c>null</c> when
  /// the adjacent pipe has no connector facing back.</summary>
  private PipeNetwork? ConnectedNetwork(BlockFacing connectorFace) =>
    this.ConnectedNetwork<PipeNetwork>(connectorFace);

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side == EnumAppSide.Server) {
      _tickId = RegisterGameTickListener(OnTick, 1000);
    }
  }

  private void OnTick(float dt) {
    dt = StalledTick.Cap(dt);
    WaterLine.Hold(this, null, 0f);
    if (CondenserBlock == null)
      return;

    var ba = Api.World.BlockAccessor;

    PipeNetwork? steamNet = ConnectedNetwork(CondenserBlock.SteamInletFace);
    BlockFacing faceA = CondenserBlock.SideAFace;
    BlockFacing faceB = CondenserBlock.SideBFace;
    PipeNetwork? netA = ConnectedNetwork(faceA);
    PipeNetwork? netB = ConnectedNetwork(faceB);

    bool wasFull = _outletFull;
    bool condensing = Process(steamNet, netA, faceA, netB, faceB, dt, ba);

    if (condensing != _condensing || wasFull != _outletFull) {
      _condensing = condensing;
      MarkDirty(true);
    }
  }

  /// <summary>
  /// Runs the water line through the W and E faces (fuller side = inlet) and condenses steam from
  /// the north line into that through-flow, holding the outlet at the inlet's pressure. Returns
  /// <c>true</c> if any steam was condensed this tick (for the HUD).
  /// </summary>
  private bool Process(
    PipeNetwork? steamNet,
    PipeNetwork? netA,
    BlockFacing faceA,
    PipeNetwork? netB,
    BlockFacing faceB,
    float dt,
    IBlockAccessor ba
  ) {
    _outletFull = false;

    // Only water-capable sides count for the water line; a gas run is unplumbed for water.
    PipeNetwork? wa = CanTakeWater(netA) ? netA : null;
    PipeNetwork? wb = CanTakeWater(netB) ? netB : null;

    bool steam = HasSteam(steamNet);
    float steamTemp = steam
      ? steamNet!.State!.Temperature
      : PpexValues.BoilingPoint;

    // Both water faces on the same run (a loop): nothing to pass, just drop in condensate.
    if (wa != null && ReferenceEquals(wa, wb)) {
      if (!steam)
        return false;
      float looped =
        steamNet!.TryConsumeGas(SteamFor(WaterLine.Room(wa), dt), ba)
        / PpexValues.SteamExpansionFactor;
      if (looped <= 0f) {
        _outletFull = WaterLine.IsFull(wa);
        return false;
      }
      InjectWater(wa, looped, steamTemp, wa.State?.Pressure ?? 0f, ba);
      return true;
    }

    // Inlet = the fuller water side; outlet = the other (each paired with its face).
    PipeNetwork? inNet,
      outNet;
    BlockFacing outFace;
    if (FillOf(wa) >= FillOf(wb))
      (inNet, outNet, outFace) = (wa, wb, faceB);
    else
      (inNet, outNet, outFace) = (wb, wa, faceA);

    // No water line plumbed on either side - there is nowhere to condense steam into, so any
    // steam drawn just vents out of the condenser as gas (capped at the pipe-leak rate).
    if (inNet == null && outNet == null) {
      if (!steam)
        return false;
      float ventGas = steamNet!.TryConsumeGas(
        Math.Min(
          PpexValues.CondenserSteamPerSecond * dt,
          IndustryValues.GasLeakRate
        ),
        ba
      );
      if (ventGas > 0f) {
        ExParticles.GasVent(
          Api.World,
          Pos,
          outFace,
          steamNet.State!.MediumType
        );
        ExSounds.PlayAt(
          Api.World,
          Pos,
          ExSounds.Swoosh,
          range: 24f,
          volume: 0.6f
        );
      }
      return false;
    }

    // Steam condenses into its (much smaller) hot-water volume, merged into the line below.
    float condensed = 0f;
    if (steam) {
      float used = steamNet!.TryConsumeGas(
        outNet == null
          ? PpexValues.CondenserSteamPerSecond * dt
          : SteamFor(WaterLine.Room(outNet), dt),
        ba
      );
      condensed = used / PpexValues.SteamExpansionFactor;
      _outletFull = condensed <= 0f && WaterLine.IsFull(outNet);
    }

    // No outlet piped: the water line backs up and leaks out the open outlet face. Drain
    // what the open end can shed from the inlet, add the condensate, and spray it all out
    // (the water is lost). Capped at the pipe water-leak rate like any open-ended run.
    if (outNet == null) {
      float drained =
        inNet != null
          ? inNet.TryConsumeLiquid(IndustryValues.LiquidLeakRate * dt, ba)
          : 0f;
      if (drained + condensed <= 0f)
        return false;
      ExParticles.WaterJet(Api.World, Pos, outFace);
      ExSounds.SplashSound(Api.World, Pos);
      return condensed > 0f;
    }

    // Reserve outlet space for the condensate first, then move as much through-flow as fits.
    float outFree = WaterLine.Room(outNet);
    float condIn = Math.Min(condensed, outFree);
    float passSpace = outFree - condIn;

    float inTemp = inNet?.State?.Temperature ?? 20f;
    float inPress = inNet != null ? WaterLine.Pressure(inNet) : 0f;
    float move =
      inNet != null && passSpace > 0f
        ? inNet.TryConsumeLiquid(
          Math.Min(
            PpexValues.CondenserWaterThroughput * dt,
            WaterLine.IsFull(inNet)
              ? passSpace
              : Math.Min(passSpace, LevellingFlow(inNet, outNet, condIn))
          ),
          ba
        )
        : 0f;

    float total = condIn + move;
    if (total > 0f) {
      float mixedTemp = (move * inTemp + condIn * steamTemp) / total;
      mixedTemp = Math.Clamp(mixedTemp, 20f, PpexValues.BoilingPoint - 1f);
      outNet.TryProduceLiquid(total, mixedTemp, inPress, ba);
    }
    WaterLine.Hold(this, inNet != null ? outNet : null, inPress);
    return condIn > 0f;
  }

  /// <summary>Litres of steam to draw in <paramref name="dt"/> seconds for an outlet with
  /// <paramref name="room"/> litres to spare: no more than the water of which fits.</summary>
  private static float SteamFor(float room, float dt) =>
    Math.Min(
      PpexValues.CondenserSteamPerSecond * dt,
      room * PpexValues.SteamExpansionFactor
    );

  /// <summary>Adds water to a network as hot (sub-boiling) liquid at the given pressure.</summary>
  private static void InjectWater(
    PipeNetwork net,
    float amount,
    float temp,
    float pressure,
    IBlockAccessor ba
  ) {
    net.TryProduceLiquid(
      amount,
      Math.Clamp(temp, 20f, PpexValues.BoilingPoint - 1f),
      pressure,
      ba
    );
  }

  /// <summary>Litres of water in <paramref name="net"/>, or 0 if it carries gas / is empty.</summary>
  private static float LiquidVolumeOf(PipeNetwork? net) =>
    net?.State is { IsLiquid: true } s ? s.Volume : 0f;

  private static float CapacityOf(PipeNetwork net) =>
    net.Nodes.Count * IndustryValues.LitresPerPipe;

  /// <summary>The share of its capacity <paramref name="net"/> holds as water (0..1), 0 for a gas
  /// run or none.</summary>
  private static float FillOf(PipeNetwork? net) =>
    net == null || net.Nodes.Count == 0
      ? 0f
      : LiquidVolumeOf(net) / CapacityOf(net);

  /// <summary>Litres to move from <paramref name="from"/> to <paramref name="to"/> for both to
  /// stand at one fill once <paramref name="added"/> litres of condensate are in
  /// <paramref name="to"/>; 0 when that leaves <paramref name="to"/> the fuller.</summary>
  private static float LevellingFlow(
    PipeNetwork from,
    PipeNetwork to,
    float added
  ) {
    float fromCapacity = CapacityOf(from);
    float toCapacity = CapacityOf(to);
    return Math.Max(
      0f,
      (
        LiquidVolumeOf(from) * toCapacity
        - (LiquidVolumeOf(to) + added) * fromCapacity
      ) / (fromCapacity + toCapacity)
    );
  }

  /// <summary>Whether <paramref name="net"/> can receive water - a water run or one that
  /// hasn't claimed a medium yet (a gas run would reject it).</summary>
  private static bool CanTakeWater(PipeNetwork? net) =>
    net != null
    && (
      net.State == null
      || net.State.IsLiquid
      || net.State.MediumType.Length == 0
    );

  private static bool HasSteam(PipeNetwork? net) =>
    net?.State != null
    && net.State.MediumType == "Steam"
    && net.State.Volume > 0f;

  public override void OnBlockRemoved() {
    if (_tickId != 0)
      UnregisterGameTickListener(_tickId);
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    if (_tickId != 0)
      UnregisterGameTickListener(_tickId);
    base.OnBlockUnloaded();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetBool("condensing", _condensing);
    tree.SetBool("outletFull", _outletFull);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _condensing = tree.GetBool("condensing");
    _outletFull = tree.GetBool("outletFull");
  }

  public override void GetBlockInfo(
    IPlayer forPlayer,
    System.Text.StringBuilder dsc
  ) {
    base.GetBlockInfo(forPlayer, dsc);
    dsc.AppendLine(
      Lang.Get(
        _outletFull ? "ppex:condenser-info-full"
        : _condensing ? "ppex:condenser-info-condensing"
        : "ppex:condenser-info-idle"
      )
    );
  }
}
