using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockNetworkMolten.BlockEntities;

/// <summary>The molten-canal start: the network's <see cref="ILiquidMetalSink"/>, feeding poured metal into the run.</summary>
[BlockEntityRegister]
public class BlockEntityMoltenCanalStart
  : BlockEntityMoltenCanal,
    ILiquidMetalSink {
  /// <summary>Twice the capacity of a plain canal cell.</summary>
  public override int MaxUnitCapacity =>
    IiexValues.CanalDefaultUnitCapacity * 2;

  /// <summary>The distance-from-start BFS roots at this cell.</summary>
  public override bool IsFlowSource => true;

  // Throttle for the molten-pour sound as metal enters here.
  private long _lastPourSoundMs;

  // Idle timeout, in ms, for clearing the pour tally.
  private const long PourTallyTimeoutMs = 5000;

  // Set by an offer of the other material of a slag and metal pair; cleared by the next network tick.
  private bool _offered;

  [Persist("pourTally")]
  private int _pourTally;
  private long _lastPourMs;

  public BlockEntityMoltenCanalStart() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnPourTallyTick, 1000));
  }

  private void OnPourTallyTick(float dt) {
    if (
      _pourTally > 0
      && (
        FastForward.Replaying
        || Api.World.ElapsedMilliseconds - _lastPourMs > PourTallyTimeoutMs
      )
    ) {
      _pourTally = 0;
      MarkDirty();
    }
  }

  #region ILiquidMetalSink

  /// <inheritdoc/>
  public bool CanReceiveAny => !Solidified && CellAmount < MaxUnitCapacity;

  /// <inheritdoc/>
  public bool CanReceive(ItemStack metal) =>
    !Solidified
    && CellAmount < MaxUnitCapacity
    && (
      CellAmount <= 0f
      || CellMetalType == metal.Collectible.Code.ToString()
      || MoltenMetal.Displaces(metal.Collectible.Code.ToString(), CellMetalType)
    );

  /// <summary>True while the start stands offered the other material of a slag and metal pair, so
  /// the network hands its whole charge on until the next tick.</summary>
  public override bool Pushed => _offered;

  /// <summary>Offers <paramref name="metal"/> to the start. When the start holds the other material of
  /// a slag and metal pair, it is marked <see cref="Pushed"/> for one network tick and the offer is refused.</summary>
  /// <param name="metal">Molten-item code of the metal on offer, such as "game:ingot-iron".</param>
  /// <returns>True when the start takes it now: not solidified, and empty or holding the same metal,
  /// full or not (a full start soaks the heat). False otherwise.</returns>
  public bool Offer(string metal) {
    if (Solidified)
      return false;
    if (CellAmount <= 0f || CellMetalType == metal)
      return true;
    if (MoltenMetal.Displaces(metal, CellMetalType))
      _offered = true;
    return false;
  }

  /// <inheritdoc/>
  public override void UpdateThermal(IWorldAccessor world) {
    _offered = false;
    base.UpdateThermal(world);
  }

  /// <inheritdoc/>
  public void BeginFill(Vec3d hitPosition) { }

  /// <inheritdoc/>
  public void OnPourOver() { }

  /// <inheritdoc/>
  public void ReceiveLiquidMetal(
    ItemStack metal,
    ref int amount,
    float temperature
  ) {
    if (!Offer(metal.Collectible.Code.ToString()))
      return;

    if (Api?.Side == EnumAppSide.Client) {
      // Show the pour immediately; the server confirms the real fill on next sync.
      ShowPendingFill(amount);
      amount = 0;
      return;
    }

    string type = metal.Collectible.Code.ToString();
    // Use the pour temperature directly (the tap passes the live tap temp).
    int accepted = PushMetalRaw(amount, type, temperature, Api!.World);
    amount -= accepted;

    // Soaks the heat of unaccepted overflow, keeping the cell from plugging.
    bool soaked = amount > 0 && SoakHeat(Api.World, temperature);

    if (accepted > 0) {
      _pourTally += accepted;
      _lastPourMs = Api.World.ElapsedMilliseconds;
      MarkDirty();
    }

    if (accepted > 0 || soaked)
      ExSounds.PlayThrottled(
        Api,
        Pos,
        ExSounds.PourMetal,
        ref _lastPourSoundMs,
        ExSounds.ClipLengthMs(ExSounds.PourMetal),
        0.6f
      );
  }

  #endregion

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);

    // Live feedback while metal is flowing in; the tally self-clears once idle.
    if (_pourTally > 0)
      dsc.AppendLine(Lang.Get("iiex:canalstart-pouredtally", _pourTally));
  }
}
