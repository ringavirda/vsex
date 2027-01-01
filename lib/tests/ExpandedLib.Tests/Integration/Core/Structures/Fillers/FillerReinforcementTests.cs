using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A reinforcement and a padlock set at any cell of a structure that lies over a chunk border: the principal at
/// x 30 and its fillers at 31 to 33.</summary>
[Collection(ExHarmonyCollection.Name)]
public sealed class FillerReinforcementTests : IDisposable {
  private const string Key = "reinforcements";

  private static readonly BlockPos Principal = new(30, 4, 5);

  private readonly HarmonyFixture _patches = new(
    "exlibtest.fillerreinforcement",
    typeof(BlockStructureFiller).Assembly
  );
  private readonly TestWorld _world = new();
  private readonly ModSystemBlockReinforcement _system;
  private readonly Dictionary<(int, int, int), IWorldChunk> _chunks = [];
  private readonly HashSet<(int, int, int)> _unloaded = [];

  public FillerReinforcementTests() {
    _system = _world.StartModSystem<ModSystemBlockReinforcement>();
    var groups = Substitute.For<IGroupManager>();
    groups.PlayerGroupsById.Returns(new Dictionary<int, PlayerGroup>());
    _world.Api.Groups.Returns(groups);
    _world
      .Accessor.GetChunkAtBlockPos(Arg.Any<BlockPos>())
      .Returns(c => {
        BlockPos at = c.Arg<BlockPos>();
        return Chunk(at.X / 32, at.Y / 32, at.Z / 32);
      });
    _world
      .Accessor.GetChunk(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>())
      .Returns(c => Chunk(c.ArgAt<int>(0), c.ArgAt<int>(1), c.ArgAt<int>(2)));

    _world.Place(
      Principal,
      Protectable(TestBlocks.Configure(new Host(), "exlibtest:host", 40))
    );
    Block filler = Protectable(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        41
      )
    );
    for (int x = 1; x <= 3; x++) {
      var cell = new BlockEntityStructureFiller {
        Principal = Principal.Copy(),
      };
      _world.Place(Cell(x), filler, cell);
      _world.Attach(cell);
    }
  }

  public void Dispose() => _patches.Dispose();

  // Red while the game's calls keep the cell they were given (mutant: ToRecord returns at once).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(3)]
  public void A_reinforcement_at_any_cell_is_the_whole_structures(int cell) {
    Assert.True(_system.StrengthenBlock(Cell(cell), Player("owner"), 5));

    Assert.Equal([(0, "owner", 5)], Records());
    for (int x = 0; x <= 3; x++) {
      Assert.Equal(5, _system.GetReinforcment(Cell(x)).Strength);
      Assert.False(_system.StrengthenBlock(Cell(x), Player("other"), 5));
    }
  }

  // Red with ToRecord a no-op: the struck filler has no record and the structure goes at the first hit.
  [Fact]
  public void Every_hit_at_any_cell_spends_the_one_strength() {
    _system.StrengthenBlock(Cell(2), Player("owner"), 2);

    Break(3);
    Assert.Equal([(0, "owner", 1)], Records());
    Break(0);
    Assert.Empty(Records());
    Assert.NotEqual(0, _world.GetBlock(Principal).Id);

    Break(1);
    Assert.Equal(0, _world.GetBlock(Principal).Id);
  }

  // Red when a blast spends strength for each cell, or lets the last cells through once the strength is gone (mutant:
  // OncePerStructure answers true).
  [Theory]
  [InlineData(5, 3)]
  [InlineData(1, 0)]
  public void One_blast_takes_its_strength_once(int before, int after) {
    _system.StrengthenBlock(Cell(1), Player("owner"), before);

    Blast();

    Assert.Equal(after, _system.GetReinforcment(Principal)?.Strength ?? 0);
    for (int x = 0; x <= 3; x++)
      Assert.NotEqual(0, _world.GetBlock(Cell(x)).Id);
  }

  // Red when a later blast is taken for the first one, from its own centre or from the same (mutants: the held structures
  // kept past their blast; reached.Add taken as always true).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_second_blast_takes_its_own_strength(bool sameCentre) {
    _system.StrengthenBlock(Cell(1), Player("owner"), 5);
    BlockPos centre = Cell(5);

    Blast(centre);
    Blast(sameCentre ? centre : centre.Copy());

    Assert.Equal(1, _system.GetReinforcment(Principal).Strength);
  }

  // Red when the old records are left on the fillers, or their strength is lost or counted twice (mutants: RecordCell
  // returns the principal; the strays are not removed).
  [Fact]
  public void Old_filler_records_of_one_owner_become_the_principals() {
    Old((1, "owner", 3), (3, "owner", 4));

    Assert.Equal(7, _system.GetReinforcment(Cell(2)).Strength);
    Assert.Equal(7, _system.GetReinforcment(Cell(2)).Strength);

    Assert.Equal([(0, "owner", 7)], Records());
  }

  // Red when the strongest record's owner takes a principal that has its own.
  [Fact]
  public void The_principals_own_record_keeps_its_owner() {
    Old((0, "owner", 1), (1, "other", 9));

    Assert.True(_system.IsReinforced(Cell(3)));

    Assert.Equal([(0, "owner", 10)], Records());
  }

  // Red when one of several owners is handed the others' strength (mutant: oneOwner true).
  [Fact]
  public void Old_records_of_several_owners_stay_and_the_strongest_answers() {
    Old((1, "one", 3), (3, "two", 4));

    for (int x = 0; x <= 3; x++)
      Assert.Equal("two", _system.GetReinforcment(Cell(x)).PlayerUID);
    Assert.False(_system.StrengthenBlock(Principal, Player("three"), 5));
    Assert.Equal([(1, "one", 3), (3, "two", 4)], Records());

    string error = "";
    Assert.False(
      _system.TryRemoveReinforcement(Cell(1), Player("one"), ref error)
    );
    Assert.True(
      _system.TryRemoveReinforcement(Cell(1), Player("two"), ref error)
    );
    Assert.Equal("one", _system.GetReinforcment(Principal).PlayerUID);
    Assert.Equal([(0, "one", 3)], Records());
  }

  // Red when what is gathered does not wait for the cells it cannot read (mutant: allLoaded not asked).
  [Fact]
  public void Old_records_wait_until_every_chunk_is_loaded() {
    Old((1, "one", 3), (3, "two", 4));
    _unloaded.Add((1, 0, 0));

    Assert.Equal("one", _system.GetReinforcment(Principal).PlayerUID);
    _unloaded.Clear();

    Assert.Equal([(1, "one", 3), (3, "two", 4)], Records());
  }

  // Red while the padlock asks the filler itself, which can never be locked (mutant: FillerPadlockPatch returns at once).
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void A_padlock_used_on_any_cell_locks_the_whole_structure(int cell) {
    _system.StrengthenBlock(Principal, Player("owner"), 5);
    var padlock = new ItemPadlock { Code = new("game:padlock-iron") };
    ReflectionHelpers.SetField(padlock, "api", _world.Api);
    var slot = new DummySlot(new ItemStack(padlock, 2));
    var handling = EnumHandHandling.NotHandled;
    var aim = new BlockSelection {
      Position = Cell(cell),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

    padlock.OnHeldInteractStart(
      slot,
      Player("owner").Entity,
      aim,
      null,
      true,
      ref handling
    );

    Assert.Equal(1, slot.StackSize);
    Assert.Equal(Cell(cell), aim.Position);
    for (int x = 0; x <= 3; x++) {
      Assert.True(_system.IsLockedForInteract(Cell(x), Player("other")));
      Assert.False(_system.IsLockedForInteract(Cell(x), Player("owner")));
    }
  }

  // Red while the finished machine takes the click (mutant: ExRightClickConstructable does not ask HoldsProtection).
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void A_plumb_and_square_clicked_on_any_cell_reinforces_the_finished_machine(
    int cell
  ) {
    Machine(finished: true);
    TestPlayer owner = Owner(out ItemSlot nails);

    Click(
      owner,
      cell,
      Tool(new ItemPlumbAndSquare { Code = new("game:plumbandsquare") })
    );

    Assert.Equal([(0, "owner", 5)], Records());
    Assert.Equal(1, nails.StackSize);
    using (RealLang.Use("en"))
      for (int x = 0; x <= 3; x++)
        Assert.Contains(
          "Strength: 5",
          new BlockBehaviorReinforcable(
            _world.GetBlock(Cell(x))
          ).GetPlacedBlockInfo(_world.World, Cell(x), owner.Player)
        );

    Click(owner, 3);

    Assert.Equal([(0, "owner", 5)], Records());
    Assert.Equal(1, nails.StackSize);
  }

  // Red when an unfinished machine leaves its stage's click to the item (mutant: IsFinished not asked).
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void An_unfinished_machine_keeps_the_click_of_a_plumb_and_square(
    int cell
  ) {
    ExRightClickConstructable building = Machine(finished: false);
    TestPlayer owner = Owner(out ItemSlot nails);

    Assert.True(
      Click(
        owner,
        cell,
        Tool(new ItemPlumbAndSquare { Code = new("game:plumbandsquare") })
      )
    );

    Assert.Empty(Records());
    Assert.Equal(2, nails.StackSize);
    Assert.Equal(1, building.Construction.CurrentCompletedStage);
  }

  // Red when the click reaches the item round the claim (mutant: the record laid by the block itself).
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void Another_players_claim_refuses_the_plumb_and_square(int cell) {
    Machine(finished: true);
    TestPlayer owner = Owner(out ItemSlot nails);
    _world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(false);

    Click(
      owner,
      cell,
      Tool(new ItemPlumbAndSquare { Code = new("game:plumbandsquare") })
    );

    Assert.Empty(Records());
    Assert.Equal(2, nails.StackSize);
  }

  // Red while the finished machine takes the padlock's click (mutant: HoldsProtection answers for the plumb and square
  // alone).
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void A_padlock_clicked_on_a_reinforced_machine_keeps_others_off(
    int cell
  ) {
    Machine(finished: true);
    _system.StrengthenBlock(Principal, Player("owner"), 5);

    TestPlayer owner = Owner(out _);
    Click(
      owner,
      cell,
      Tool(new ItemPadlock { Code = new("game:padlock-iron") })
    );

    Assert.True(owner.ActiveSlot.Empty);
    for (int x = 0; x <= 3; x++) {
      Assert.True(_system.IsLockedForInteract(Cell(x), Player("other")));
      Assert.False(_system.IsLockedForInteract(Cell(x), Player("owner")));
    }

    TestPlayer other = Carrying("other", out ItemSlot nails);
    Click(
      other,
      cell,
      Tool(new ItemPlumbAndSquare { Code = new("game:plumbandsquare") })
    );

    Assert.Equal([(0, "owner", 5)], Records());
    Assert.Equal(2, nails.StackSize);
  }

  private ExRightClickConstructable Machine(bool finished) {
    var block = (Host)_world.GetBlock(Principal);
    block.CollectibleBehaviors = block.BlockBehaviors = [
      .. block.BlockBehaviors,
      new BlockBehaviorBlockEntityInteract(block),
    ];
    var entity = new Stub { Block = block };
    var construction = new ExRightClickConstructable(entity);
    entity.Behaviors.Add(construction);
    _world.Place(Principal, block, entity);
    construction.Initialize(
      _world.Api,
      new JsonObject(
        new Definitions.ConstructionStages()
          .Stage("placed", _ => { })
          .Stage("first", _ => { })
          .Stage("last", _ => { })
          .Build()
      )
    );
    construction.Construction.CurrentCompletedStage = finished ? 2 : 0;
    return construction;
  }

  // A right click in the order the game asks the block and the held item.
  private static bool Click(TestPlayer player, int cell, ItemStack? held = null) {
    if (held != null)
      player.Hold(held);
    return player.Click(
      InteractionLaw.Selection(Cell(cell)),
      false,
      false,
      false,
      0f,
      null
    );
  }

  private ItemStack Tool(Item item) {
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return new ItemStack(item);
  }

  private TestPlayer Owner(out ItemSlot nails) => Carrying("owner", out nails);

  // The player with two sets of nails of strength 5 in a bag the game's search reads.
  private TestPlayer Carrying(string who, out ItemSlot nails) {
    Player(who);
    TestPlayer player = _world.Player(who);
    player.GameMode = EnumGameMode.Survival;
    var bag = new Bag(who, _world.Api);
    nails = bag[0];
    nails.Itemstack = new ItemStack(
      new Item {
        Code = new("game:nails"),
        Attributes = new JsonObject(
          JToken.Parse("{\"reinforcementStrength\":5}")
        ),
      },
      2
    );
    player
      .Entity.When(e => e.WalkInventory(Arg.Any<OnInventorySlot>()))
      .Do(c => c.Arg<OnInventorySlot>()(bag[0]));
    return player;
  }

  private static BlockPos Cell(int x) => Principal.AddCopy(x, 0, 0);

  private static Block Protectable(Block block) {
    BlockBehavior reinforcable = new BlockBehaviorReinforcable(block);
    block.BlockBehaviors =
      block is BlockStructureFiller
        ? [reinforcable]
        : [new BlockBehaviorLockable(block), reinforcable];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    return block;
  }

  private IServerPlayer Player(string who) {
    TestPlayer player = _world.Player(who);
    player.GameMode = EnumGameMode.Survival;
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    return (IServerPlayer)player.Player;
  }

  private void Break(int x) =>
    _world
      .GetBlock(Cell(x))
      .OnBlockBroken(_world.World, Cell(x), Player("other"));

  private void Blast(BlockPos? centre = null) {
    centre ??= Cell(5);
    for (int x = 3; x >= 0; x--)
      _world
        .GetBlock(Cell(x))
        .OnBlockExploded(
          _world.World,
          Cell(x),
          centre,
          EnumBlastType.RockBlast,
          null!
        );
    _world.World.BulkBlockAccessor.Commit();
  }

  private void Old(params (int Cell, string Owner, int Strength)[] records) {
    foreach (var (cell, owner, strength) in records) {
      IWorldChunk chunk = _world.Accessor.GetChunkAtBlockPos(Cell(cell));
      var held = Read(chunk);
      held[Index(Cell(cell))] = new BlockReinforcement {
        PlayerUID = Player(owner).PlayerUID,
        LastPlayername = owner,
        Strength = strength,
      };
      chunk.SetModdata(Key, SerializerUtil.Serialize(held));
    }
  }

  // The stored records by cell, as the chunks keep them.
  private List<(int Cell, string Owner, int Strength)> Records() {
    var found = new List<(int, string, int)>();
    for (int x = 0; x <= 3; x++)
      if (
        Read(_world.Accessor.GetChunkAtBlockPos(Cell(x)))
          .TryGetValue(Index(Cell(x)), out var record)
      )
        found.Add((x, record.PlayerUID, record.Strength));
    return found;
  }

  private static Dictionary<int, BlockReinforcement> Read(IWorldChunk chunk) =>
    chunk.GetModdata(Key) is { } data
      ? SerializerUtil.Deserialize<Dictionary<int, BlockReinforcement>>(data)
      : [];

  private static int Index(BlockPos pos) =>
    (pos.Y % 32 << 16) | (pos.Z % 32 << 8) | (pos.X % 32);

  private IWorldChunk? Chunk(int x, int y, int z) {
    if (_unloaded.Contains((x, y, z)))
      return null;
    if (_chunks.TryGetValue((x, y, z), out IWorldChunk? known))
      return known;
    byte[]? stored = null;
    var chunk = Substitute.For<IWorldChunk>();
    chunk.GetModdata(Key).Returns(_ => stored);
    chunk
      .When(c => c.SetModdata(Key, Arg.Any<byte[]>()))
      .Do(c => stored = c.Arg<byte[]>());
    return _chunks[(x, y, z)] = chunk;
  }

  private sealed class Stub : BlockEntity { }

  private sealed class Bag : InventoryBasePlayer {
    private readonly ItemSlot _slot;

    public Bag(string uid, ICoreAPI api)
      : base("bag", uid, api) => _slot = new ItemSlot(this);

    public override int Count => 1;

    public override ItemSlot this[int slotId] {
      get => _slot;
      set { }
    }

    public override void FromTreeAttributes(ITreeAttribute tree) { }

    public override void ToTreeAttributes(ITreeAttribute tree) { }
  }

  private sealed class Host : Block, IFillerHost {
    public JsonObject FillerOffsets { get; } =
      new(
        JToken.Parse(
          "[{\"x\":1,\"y\":0,\"z\":0},{\"x\":2,\"y\":0,\"z\":0},{\"x\":3,\"y\":0,\"z\":0}]"
        )
      );
  }
}
