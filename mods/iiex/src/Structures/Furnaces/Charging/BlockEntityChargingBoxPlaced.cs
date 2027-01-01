using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>
/// The block entity of <c>iiex:chargingbox-placed</c>: the charging box stack standing on the ground, which takes its
/// stock from the hand and is picked up with its load.
/// </summary>
[BlockEntityRegister]
public class BlockEntityChargingBoxPlaced : ExBlockEntity {
  [Persist]
  private ItemStack? _box;

  /// <summary>The box this block stands for, with its load on it; null before <see cref="Set"/>.</summary>
  public ItemStack? Box => _box;

  /// <summary>Stands <paramref name="box"/> in this block.</summary>
  public void Set(ItemStack box) {
    _box = box.Clone();
    MarkDirty(true);
  }

  /// <summary>Applies the player's right-click: an empty main hand takes the box up with its load, or with Shift
  /// held takes the load back as items and leaves the box standing empty, a hand with stock fills the box; server side.
  /// Nothing else is taken.</summary>
  /// <returns>Whether the click was used.</returns>
  public bool Interact(IPlayer byPlayer) {
    if (_box == null || Api == null)
      return false;
    ItemSlot hand = byPlayer.InventoryManager.ActiveHotbarSlot;
    if (hand.Empty)
      return byPlayer.Entity?.Controls.ShiftKey == true
        ? TakeLoadBack(byPlayer)
        : TakeUp(byPlayer);
    if (Api.Side != EnumAppSide.Server)
      return true;
    if (ItemChargingBox.Fill(Api.World, _box, hand, out string? failure) > 0) {
      hand.MarkDirty();
      MarkDirty(true);
      if (ItemChargingBox.LoadOf(Api.World, _box) is { } stocked)
        ExSounds.Play(Api, Pos, ItemChargingBox.FillSound(stocked), 0.7f);
      if (Api.World.BlockAccessor.GetBlock(Pos) is BlockChargingBoxPlaced block)
        block.ShowLoad(Api.World, Pos, _box);
    } else if (failure != null) {
      ItemChargingBox.Refuse(Api.World, _box, byPlayer, failure);
    }
    return true;
  }

  private bool TakeLoadBack(IPlayer byPlayer) {
    if (Api!.Side != EnumAppSide.Server)
      return true;
    if (
      ItemChargingBox.LoadOf(Api.World, _box) is null
      || CellClaims.Barred(Api.World, byPlayer, Pos)
    )
      return true;
    foreach (ItemStack back in ItemChargingBox.LoadsOf(Api.World, _box))
      Api.World.GiveOrDrop(byPlayer, back, Pos.ToVec3d().Add(0.5, 0.2, 0.5));
    ItemChargingBox.Empty(_box!);
    MarkDirty(true);
    if (Api.World.BlockAccessor.GetBlock(Pos) is BlockChargingBoxPlaced block)
      block.ShowEmpty(Api.World, Pos);
    return true;
  }

  private bool TakeUp(IPlayer byPlayer) {
    if (Api!.Side != EnumAppSide.Server)
      return true;
    if (!CellClaims.MayTake(Api.World, byPlayer, Pos))
      return true;
    ItemStack box = _box!.Clone();
    Api.World.GiveOrDrop(byPlayer, box, Pos.ToVec3d().Add(0.5, 0.2, 0.5));
    _box = null;
    Api.World.BlockAccessor.SetBlock(0, Pos);
    return true;
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    PrepareStock();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    PrepareStock();
  }

  private void PrepareStock() {
    if (Api is ICoreClientAPI capi && _box != null)
      ChargingBoxHeap.Prepare(
        capi.BlockTextureAtlas,
        ItemChargingBox.LoadOf(capi.World, _box)
      );
  }

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (
      Api is not ICoreClientAPI capi
      || _box == null
      || ItemChargingBox.LoadOf(capi.World, _box) is not { } load
    )
      return base.OnTesselation(mesher, tesselator);

    int angle = ExOrientation.AngleFromSide(Block.Variant["side"]);
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        $"{ChargingBoxHeap.KeyOf(load)}|{angle}",
        () =>
          ChargingBoxHeap.Mesh(
            capi,
            capi.BlockTextureAtlas,
            tesselator.GetTextureSource(Block),
            load,
            angle
          )
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);
    return true;
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (Api == null || _box == null)
      return;
    if (ItemChargingBox.LoadOf(Api.World, _box) is not { } load) {
      dsc.AppendLine(Lang.Get("iiex:chargingbox-placed-empty"));
      return;
    }
    dsc.AppendLine(ItemChargingBox.HoldsLine(Api.World, _box, load));
  }
}
