using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.CastAnvil;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Stacks saved by a block entity still name their items after a schematic paste into a world whose
/// item ids differ.</summary>
[Collection(IiexWorldCollection.Name)]
public class SchematicPasteTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private Item Item(string name) => _world.RegisterItem($"iiex:paste-{name}");

  private void Stand(BlockEntity entity) {
    var pos = shared.Cell();
    var block = new Block { Code = new AssetLocation("game:air") };
    entity.Pos = pos.Copy();
    entity.Block = block;
    _world.Place(pos, block, entity);
    _world.Attach(entity);
  }

  private BlockEntityCastAnvil Anvil() {
    var anvil = new BlockEntityCastAnvil();
    Stand(anvil);
    return anvil;
  }

  private BlockEntityHopperTop Hopper() {
    var hopper = new BlockEntityHopperTop();
    Stand(hopper);
    return hopper;
  }

  private BlockEntityBellyHelve Helve() {
    var helve = new BlockEntityBellyHelve();
    Stand(helve);
    return helve;
  }

  // Saves from, swaps the two items' ids, then loads and maps into to; a code in lost is renamed to one the
  // world lacks.
  private void Paste(
    BlockEntity from,
    BlockEntity to,
    Item a,
    Item b,
    Item? lost = null
  ) {
    var blocks = new Dictionary<int, AssetLocation>();
    var items = new Dictionary<int, AssetLocation>();
    from.OnStoreCollectibleMappings(blocks, items);
    var saved = new TreeAttribute();
    from.ToTreeAttributes(saved);
    TreeAttribute tree = TreeAttribute.CreateFromBytes(saved.ToBytes());
    if (lost != null) {
      items[lost.ItemId] = new AssetLocation("iiex:paste-nowhere");
      _world.Log.Expect(
        EnumLogType.Warning,
        "Cannot fix itemstack mapping, item code iiex:paste-nowhere"
      );
    }

    var byId =
      (Dictionary<int, Item>)ReflectionHelpers.GetField(_world, "_itemsById")!;
    (a.ItemId, b.ItemId) = (b.ItemId, a.ItemId);
    byId[a.ItemId] = a;
    byId[b.ItemId] = b;

    to.FromTreeAttributes(tree, _world.World);
    to.OnLoadCollectibleMappings(_world.World, blocks, items, 0, true);
  }

  private static string? Code(ItemStack? stack) => stack?.Collectible.Code.Path;

  private const string StampKey = "temperatureLastUpdate";

  // A stack whose temperature was last read far past the destination world's clock.
  private static ItemStack Hot(Item item) {
    var stack = new ItemStack(item);
    stack
      .Attributes.GetOrAddTreeAttribute("temperature")
      .SetDouble(StampKey, 1e6);
    return stack;
  }

  private void AssertRestamped(params ItemStack?[] stacks) =>
    Assert.All(
      stacks,
      s =>
        Assert.Equal(
          _world.World.Calendar.TotalHours,
          s!.Attributes.GetTreeAttribute("temperature")!.GetDouble(StampKey)
        )
    );

  // Fails when the anvil stores or maps none of its plate, key or horn piece.
  [Fact]
  public void The_cast_anvils_plate_key_and_horn_piece_survive_swapped_ids() {
    Item plate = Item("plate"),
      key = Item("key"),
      horn = Item("horn");
    var anvil = Anvil();
    Assert.True(anvil.SeatPlate(new DummySlot(new ItemStack(plate))));
    Assert.True(anvil.InsertKey(new DummySlot(new ItemStack(key))));
    anvil.HornSlot.Itemstack = new ItemStack(horn);
    var pasted = Anvil();

    Paste(anvil, pasted, plate, key);

    Assert.Equal("paste-plate", Code(pasted.Plate));
    Assert.Equal("paste-key", Code(pasted.Key));
    Assert.Equal("paste-horn", Code(pasted.HornSlot.Itemstack));
  }

  // Fails when the horn piece is left out of the stored or the loaded mapping.
  [Fact]
  public void The_cast_anvils_horn_piece_alone_survives_swapped_ids() {
    Item horn = Item("horn-only"),
      other = Item("horn-other");
    var anvil = Anvil();
    anvil.HornSlot.Itemstack = new ItemStack(horn);
    var pasted = Anvil();

    Paste(anvil, pasted, horn, other);

    Assert.Equal("paste-horn-only", Code(pasted.HornSlot.Itemstack));
  }

  // Fails when the anvil maps a stack's id and not what the stack holds, leaving its temperature clock.
  [Fact]
  public void The_cast_anvils_hot_stacks_take_the_new_worlds_clock() {
    Item plate = Item("hot-plate"),
      key = Item("hot-key"),
      horn = Item("hot-horn");
    var anvil = Anvil();
    Assert.True(anvil.SeatPlate(new DummySlot(Hot(plate))));
    Assert.True(anvil.InsertKey(new DummySlot(Hot(key))));
    anvil.HornSlot.Itemstack = Hot(horn);
    var pasted = Anvil();

    Paste(anvil, pasted, plate, key);

    AssertRestamped(pasted.Plate, pasted.Key, pasted.HornSlot.Itemstack);
  }

  // Fails when a stack the world lacks stays on the anvil.
  [Fact]
  public void The_cast_anvil_drops_a_stack_the_world_lacks() {
    Item plate = Item("anvil-lost-plate"),
      key = Item("anvil-lost-key");
    var anvil = Anvil();
    Assert.True(anvil.SeatPlate(new DummySlot(new ItemStack(plate))));
    Assert.True(anvil.InsertKey(new DummySlot(new ItemStack(key))));
    var pasted = Anvil();

    Paste(anvil, pasted, plate, key, lost: plate);

    Assert.Null(pasted.Plate);
    Assert.Equal("paste-anvil-lost-key", Code(pasted.Key));
  }

  // Fails when a queued stack's id is mapped and its temperature clock is left.
  [Fact]
  public void The_hoppers_hot_queue_takes_the_new_worlds_clock() {
    Item tank = Item("hot-tank"),
      first = Item("hot-first"),
      second = Item("hot-second");
    var hopper = Loaded(tank);
    var queue = (List<ItemStack>)ReflectionHelpers.GetField(hopper, "_queue")!;
    queue.AddRange([Hot(first), Hot(second)]);
    var pasted = Hopper();

    Paste(hopper, pasted, first, second);

    AssertRestamped([.. pasted.TankLoads.Skip(1)]);
  }

  private BlockEntityHopperTop Loaded(Item tank, params Item[] queued) {
    var hopper = Hopper();
    ReflectionHelpers.SetField(hopper, "_tank", new ItemStack(tank));
    var queue = (List<ItemStack>)ReflectionHelpers.GetField(hopper, "_queue")!;
    queue.AddRange(queued.Select(i => new ItemStack(i)));
    return hopper;
  }

  // Fails when the hopper's queued stacks are not stored or not mapped.
  [Fact]
  public void The_hoppers_drip_queue_survives_swapped_ids() {
    Item tank = Item("tank"),
      first = Item("first"),
      second = Item("second");
    var pasted = Hopper();

    Paste(Loaded(tank, first, second), pasted, first, second);

    Assert.Equal(
      ["paste-tank", "paste-first", "paste-second"],
      pasted.TankLoads.Select(Code)
    );
  }

  // Fails when a queued stack the world lacks is kept, or when the line does not move up to a tank the paste
  // emptied.
  [Fact]
  public void The_hopper_drops_what_the_world_lacks_and_moves_its_line_up() {
    Item tank = Item("gone-tank"),
      first = Item("gone-first"),
      second = Item("kept");
    var pasted = Hopper();

    Paste(Loaded(tank, first, second), pasted, first, second, lost: tank);

    Assert.Equal(
      ["paste-gone-first", "paste-kept"],
      pasted.TankLoads.Select(Code)
    );

    var thinned = Hopper();
    Paste(Loaded(tank, first, second), thinned, tank, second, lost: first);

    Assert.Equal(
      ["paste-gone-tank", "paste-kept"],
      thinned.TankLoads.Select(Code)
    );
  }

  private BlockEntityBellyHelve Laden(Item work) {
    var helve = Helve();
    ReflectionHelpers.SetProperty(helve.Pad, "Work", new ItemStack(work));
    return helve;
  }

  // Fails when the belly helve stores or maps no id for the piece on its pad.
  [Fact]
  public void The_belly_helves_piece_survives_swapped_ids() {
    Item work = Item("work"),
      other = Item("work-other");
    var pasted = Helve();

    Paste(Laden(work), pasted, work, other);

    Assert.Equal("paste-work", Code(pasted.Pad.Work));
  }

  // Fails when the piece's id is mapped and its temperature clock is left.
  [Fact]
  public void The_belly_helves_hot_piece_takes_the_new_worlds_clock() {
    Item work = Item("hot-work"),
      other = Item("hot-work-other");
    var helve = Helve();
    ReflectionHelpers.SetProperty(helve.Pad, "Work", Hot(work));
    var pasted = Helve();

    Paste(helve, pasted, work, other);

    AssertRestamped(pasted.Pad.Work);
  }

  // Fails when a piece the world lacks stays on the pad, or leaves the pad its kind and voxels.
  [Fact]
  public void The_belly_helve_drops_a_piece_the_world_lacks() {
    Item work = Item("lost-work"),
      other = Item("lost-other");
    var helve = Laden(work);
    ReflectionHelpers.SetProperty(helve.Pad, "Kind", PadWork.Break);
    helve.Pad.Voxels[0, 0, 0] = 1;
    var pasted = Helve();

    Paste(helve, pasted, work, other, lost: work);

    Assert.Null(pasted.Pad.Work);
    Assert.Equal(PadWork.None, pasted.Pad.Kind);
    Assert.Equal(0, pasted.Pad.Voxels[0, 0, 0]);
  }
}
