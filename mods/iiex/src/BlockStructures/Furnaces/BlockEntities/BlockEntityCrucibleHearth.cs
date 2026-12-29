using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;

/// <summary>
/// The crucible furnace's hearth: a fuel bed that also holds four pots, inherited from
/// <see cref="BlockEntityFirebox"/> with four gesture-routed holes added.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCrucibleHearth : BlockEntityFirebox {
  private readonly CrucibleHole[] _holes =
  [
    .. Enumerable
      .Range(0, CrucibleHearthLayout.Holes)
      .Select(_ => new CrucibleHole()),
  ];

  /// <summary>The four holes, in the order the shape numbers them.</summary>
  public IReadOnlyList<CrucibleHole> Holes => _holes;

  #region Gestures

  /// <summary>Stands <paramref name="pot"/> in the first free hole; false if every hole is taken or the stack is not a burned pot.</summary>
  public bool Seat(ItemStack? pot) {
    if (pot?.Block is not BlockSteelCrucible)
      return false;
    if (pot.Collectible.Code?.Path != BlockSteelCrucible.BurnedCode)
      return false;

    CrucibleHole? free = _holes.FirstOrDefault(h => !h.Occupied);
    if (free?.Seat(CrucibleFiring.Of(pot)) != true)
      return false;

    MarkDirty(true);
    return true;
  }

  /// <summary>Feeds crushed blister steel into the first pot that will take it; returns whole items consumed.</summary>
  public new int Charge(ItemStack? blister) {
    int perItem = UnitsPerItem(blister);
    if (perItem <= 0)
      return 0;

    int consumed = 0;
    foreach (CrucibleHole hole in _holes) {
      while (consumed < blister!.StackSize && hole.TakeCharge(perItem) > 0)
        consumed++;
      if (consumed >= blister.StackSize)
        break;
    }
    if (consumed > 0)
      MarkDirty(true);
    return consumed;
  }

  /// <summary>Whether any hole holds a pot; synced, so the client answers as the server does.</summary>
  internal bool HasPot => _holes.Any(h => h.Occupied);

  /// <summary>Pulls the first hole with anything to give: a finished pot before an unfinished one.</summary>
  /// <returns>Null when every hole is empty.</returns>
  public ItemStack? Pull() {
    CrucibleHole? hole =
      _holes.FirstOrDefault(h => h.Molten)
      ?? _holes.FirstOrDefault(h => h.Occupied);
    if (hole is null || Api is null)
      return null;

    ItemStack? pulled = hole.Molten
      ? CruciblePot.Molten(Api!.World, hole.Firings, hole.Metal)
      : CruciblePot.Burned(Api!.World, hole.Firings);
    if (pulled is null)
      return null;

    if (!hole.Molten && hole.Charge > 0)
      Spill(hole.Charge, up: true);

    hole.Clear();
    MarkDirty(true);
    return pulled;
  }

  #endregion

  #region The heat

  /// <summary>One tick of the fire on the holes, <paramref name="hours"/> game hours long; damper shut soaks them gently, open drafts the full heat.</summary>
  public void FireTick(float hours, bool damperOpen) {
    bool cracked = false;
    foreach (CrucibleHole hole in _holes) {
      if (!damperOpen) {
        hole.SoakTick(hours);
        continue;
      }
      if (!hole.CracksInFullDraught)
        continue;

      int spilled = hole.Crack();
      cracked = true;
      if (spilled > 0)
        Spill(spilled, up: false);
    }

    if (cracked)
      ExSounds.Play(Api, Pos, ExSounds.CeramicBreak, range: 32f);
    MarkDirty(true);
  }

  /// <summary>One melt cycle: every charged, preheated pot advances by <paramref name="hours"/> game hours independently.</summary>
  public int MeltStep(float hours) {
    int finished = _holes.Count(h => h.MeltStep(hours));
    MarkDirty(true);
    return finished;
  }

  #endregion

  #region Items

  /// <summary>Whether <paramref name="stack"/> is something a pot takes as charge.</summary>
  public static bool IsBlister(ItemStack? stack) => UnitsPerItem(stack) > 0;

  // Material units one item is worth to a pot; vanilla's bit carries none of its own.
  private static int UnitsPerItem(ItemStack? stack) {
    string? code = stack?.Collectible?.Code?.ToString();
    if (code == BlisterBreaking.ChunkCode)
      return BlisterBreaking.ChunkUnits;
    if (code == BlisterBreaking.BitCode)
      return BlisterBreaking.BitUnits;
    return 0;
  }

  /// <summary>Drops <paramref name="units"/> of blister steel as chunks and bits, above or below the hearth.</summary>
  private void Spill(int units, bool up) {
    if (Api?.Side != EnumAppSide.Server)
      return;

    int chunks = units / BlisterBreaking.ChunkUnits;
    int bits =
      (units - chunks * BlisterBreaking.ChunkUnits) / BlisterBreaking.BitUnits;
    double y = up ? Pos.Y + 1.0 : Pos.Y - 1.0;

    foreach (
      (string code, int count) in new[]
      {
        (BlisterBreaking.ChunkCode, chunks),
        (BlisterBreaking.BitCode, bits),
      }
    ) {
      if (count <= 0)
        continue;
      Item? item = Api.World.GetItem(new AssetLocation(code));
      if (item != null)
        Api.World.SpawnItemEntity(
          new ItemStack(item, count),
          new Vintagestory.API.MathTools.Vec3d(Pos.X + 0.5, y, Pos.Z + 0.5)
        );
    }
  }

  #endregion

  #region Render

  private string _renderHoles = string.Empty;

  protected override void Snapshot() {
    base.Snapshot();
    _renderHoles = string.Concat(
      _holes.Select(h =>
        h.Molten ? 'm'
        : h.Charge > 0 ? 'c'
        : h.Occupied ? 'p'
        : '.'
      )
    );
    if (_holes.Any(h => h.Preheat > 0f))
      _renderHoles += "+";
  }

  protected override string RenderKey(int layers, string texture) =>
    $"{layers}|{texture}|{_renderHoles}";

  protected override List<string> RenderElements(int layers) =>
    [
      .. CrucibleHearthLayout.ElementsFor(
        [.. _holes.Select(Drawn)],
        Bed,
        layers
      ),
    ];

  // Cover goes on once the pot starts taking heat; an idle pot stays visible.
  private static CrucibleHearthLayout.HoleContents Drawn(CrucibleHole hole) =>
    new(
      Pot: hole.Occupied,
      Charge: hole.Charge > 0,
      Slag: hole.Molten,
      Cover: hole.Occupied && hole.Preheat > 0f
    );

  #endregion

  #region Serialization

  // Runs ahead of BlockEntityFirebox's own mesh snapshot; the holes are half of what it draws.
  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "holes",
      tree => {
        for (int i = 0; i < _holes.Length; i++) {
          CrucibleHole hole = _holes[i];
          tree.SetBool($"hole{i}pot", hole.Pot);
          tree.SetInt($"hole{i}firings", hole.Firings);
          tree.SetInt($"hole{i}charge", hole.Charge);
          tree.SetFloat($"hole{i}preheat", hole.Preheat);
          tree.SetFloat($"hole{i}melt", hole.Melt);
          tree.SetInt($"hole{i}metal", hole.Metal);
        }
      },
      (tree, world) => {
        for (int i = 0; i < _holes.Length; i++)
          _holes[i]
            .Restore(
              tree.GetBool($"hole{i}pot"),
              tree.GetInt($"hole{i}firings"),
              tree.GetInt($"hole{i}charge"),
              tree.GetFloat($"hole{i}preheat"),
              tree.GetFloat($"hole{i}melt"),
              tree.GetInt($"hole{i}metal")
            );
      }
    );

  #endregion

  #region Break safety

  /// <summary>Whatever the holes were holding; called by the block alongside the bed's own fuel drops.</summary>
  public IEnumerable<ItemStack> HoleDrops() {
    foreach (CrucibleHole hole in _holes) {
      if (!hole.Occupied)
        continue;
      ItemStack? pot = hole.Molten
        ? CruciblePot.Molten(Api!.World, hole.Firings, hole.Metal)
        : CruciblePot.Burned(Api!.World, hole.Firings);
      if (pot != null)
        yield return pot;
      if (!hole.Molten && hole.Charge > 0)
        foreach (ItemStack stack in BlisterStacks(hole.Charge))
          yield return stack;
      hole.Clear();
    }
  }

  private IEnumerable<ItemStack> BlisterStacks(int units) {
    int chunks = units / BlisterBreaking.ChunkUnits;
    int bits =
      (units - chunks * BlisterBreaking.ChunkUnits) / BlisterBreaking.BitUnits;
    foreach (
      (string code, int count) in new[]
      {
        (BlisterBreaking.ChunkCode, chunks),
        (BlisterBreaking.BitCode, bits),
      }
    ) {
      if (count <= 0)
        continue;
      Item? item = Api?.World.GetItem(new AssetLocation(code));
      if (item != null)
        yield return new ItemStack(item, count);
    }
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);

    for (int i = 0; i < _holes.Length; i++) {
      CrucibleHole hole = _holes[i];
      if (!hole.Occupied)
        continue;

      dsc.AppendLine(
        hole.Molten ? Lang.Get(IiexLang.CrucibleHoleMolten, i + 1, hole.Metal)
        : !hole.Preheated
          ? Lang.Get(
            IiexLang.CrucibleHolePreheating,
            i + 1,
            (int)(hole.PreheatFraction * 100)
          )
        : !hole.Charged
          ? Lang.Get(IiexLang.CrucibleHoleShort, i + 1, hole.Charge)
        : Lang.Get(
          IiexLang.CrucibleHoleMelting,
          i + 1,
          (int)(hole.MeltFraction * 100)
        )
      );
    }
  }

  #endregion
}
