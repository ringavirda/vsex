using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Casting;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Tests;

/// <summary>A placed sand casting cell with a real <see cref="BEBehaviorMoltenCell"/>, a player, a feed canal and captured error codes.</summary>
public sealed class CastingCellScenes {
  private const string Sand = "iiex:" + GreenSandItemDefinitions.Code;

  /// <summary>The pour metal: liquid well below the shipped pour minimum.</summary>
  public const string Metal = "iiex:ingot-castiron";

  private const float MetalMeltingPoint = 950f;

  private static readonly BlockPos At = new(32, 8, 32, 0);

  private readonly DummySlot _hotbar = new();
  private readonly List<string> _errors = [];
  private object[] _errorParams = [];
  private BlockEntityMoltenCanal? _feed;
  private BlockEntityMoltenCanal? _feedRight;
  private readonly Dictionary<int, BlockEntityMoltenCanal> _faceCanals = [];

  private CastingCellScenes(TestWorld world, BlockEntitySandCastingCell cell) {
    World = world;
    Cell = cell;
    Player = BuildPlayer();
  }

  public TestWorld World { get; }

  public BlockEntitySandCastingCell Cell { get; }

  public IPlayer Player { get; }

  /// <summary>The last error code the cell sent, or null if it sent none since the last interaction.</summary>
  public string? LastError => _errors.Count == 0 ? null : _errors[^1];

  /// <summary>The format arguments of the last error the cell sent; empty when it sent none.</summary>
  public object[] LastErrorParams => _errorParams;

  /// <summary>What the player's active slot holds now, null once the held stack is used up.</summary>
  public ItemStack? Held => _hotbar.Itemstack;

  /// <summary>Everything a shake-out produced, in order.</summary>
  public IReadOnlyList<ItemStack> Harvested => World.Drops;

  /// <summary>The item a misrun or short pour of <see cref="Metal"/> comes back as.</summary>
  public string ScrapCode =>
    MetalRegistry.SolidDropOf(new AssetLocation(Metal)).ToString();

  #region Building one

  /// <summary>A cell rammed full of green sand and waiting for a pattern, its <c>side</c> variant <paramref name="side"/>.</summary>
  public static CastingCellScenes RammedFull(string side = "n") =>
    Build(SandStationLevel.Full, side: side);

  /// <summary>A bare brick shell with no sand in it.</summary>
  public static CastingCellScenes Empty() => Build(SandStationLevel.Empty);

  /// <summary>The 2x4 long flask, rammed and waiting for a long flask pattern.</summary>
  public static CastingCellScenes RammedFullLongFlask(string side = "n") =>
    Build(SandStationLevel.Full, longFlask: true, side: side);

  /// <summary>The 2x2 floor flask, rammed and waiting for a floor flask pattern.</summary>
  public static CastingCellScenes RammedFullFloorFlask(string side = "n") =>
    Build(SandStationLevel.Full, floorFlask: true, side: side);

  /// <summary>The 2x2x3 pit flask, rammed and waiting for a pit flask pattern.</summary>
  public static CastingCellScenes RammedFullPitFlask(string side = "n") =>
    Build(SandStationLevel.Full, floorFlask: true, pit: true, side: side);

  private static CastingCellScenes Build(
    SandStationLevel sand,
    bool longFlask = false,
    bool floorFlask = false,
    bool pit = false,
    string side = "n"
  ) {
    var world = new TestWorld();

    Block block =
      floorFlask
        ? TestBlocks.Configure(
          new BlockSandCastingFloorFlask(),
          $"iiex:casting-floorflask-{(pit ? "pit" : "floor")}-{side}",
          143,
          ("depth", pit ? "pit" : "floor"),
          ("side", side)
        )
      : longFlask
        ? TestBlocks.Configure(
          new BlockSandCastingLongFlask(),
          $"iiex:casting-longflask-fire-{side}",
          141,
          ("brick", "fire"),
          ("side", side)
        )
      : TestBlocks.Configure(
        new BlockSandCastingSmallFlask(),
        $"iiex:casting-smallflask-{side}",
        140,
        ("side", side)
      );

    BlockEntitySandCastingCell be =
      floorFlask ? new BlockEntitySandCastingFloorFlask()
      : longFlask ? new BlockEntitySandCastingLongFlask()
      : new BlockEntitySandCastingCell();
    object station =
      floorFlask
        ? (
          BlockSandCastingFloorFlask.SandStationOf(
            pit ? "pitflask" : "floorflask"
          )
        )
      : longFlask ? BlockSandCastingLongFlask.SandStationAttribute
      : (object)
        new {
          station = "smallflask",
          cup = BlockEntitySandCastingCell.SmallFlaskCupVoxels,
        };
    var attributes = JObject.FromObject(new { sandStation = station });
    if (longFlask)
      attributes["fillerOffsets"] = new JArray(
        LongFlaskCells.Drag.Select(c => new JObject {
          ["x"] = c.X,
          ["y"] = c.Y,
          ["z"] = c.Z,
        })
      );
    if (floorFlask)
      attributes["structureTurn"] = ShippedAttributes.FloorFlaskTurn;
    else if (longFlask)
      attributes["structureTurn"] = ShippedAttributes.LongFlaskTurn;
    block.Attributes = new JsonObject(attributes);
    world.Place(At, block, be);
    world.Attach(be);

    var molten = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(molten);
    molten.ConfigureFromFiller(null, null, new JsonObject(JToken.Parse("{}")));

    ReflectionHelpers.SetField(be, "_sand", sand);

    world.RegisterItem(Metal, MetalMeltingPoint);
    world.RegisterItem(
      MetalRegistry.SolidDropOf(new AssetLocation(Metal)).ToString()
    );

    return new CastingCellScenes(world, be);
  }

  #endregion

  #region Stacks

  /// <summary>A pattern item carrying a <see cref="MoldSpec"/> for <paramref name="type"/> at one station:
  /// <paramref name="outputQuantity"/> pieces sharing <paramref name="capacity"/> units.</summary>
  public ItemStack PatternStack(
    string type,
    string size = "smallflask",
    int capacity = 100,
    float minPourTemp = 1300f,
    int outputQuantity = 1,
    string? outputCode = null,
    string fill = "chain",
    string mould = "open",
    int share = 0,
    string? core = null,
    string? box = null
  ) =>
    StationsPatternStack(
      type,
      capacity / outputQuantity,
      [(size, outputQuantity)],
      minPourTemp,
      outputCode,
      fill,
      mould,
      share,
      core,
      box
    );

  /// <summary>The pattern item of <paramref name="type"/> as iiex ships it.</summary>
  /// <param name="code">The pattern item's code; iiex's own when null.</param>
  public ItemStack ShippedPatternStack(string type, string? code = null) {
    JToken mold = CastingJobSpecs.Mold(type);
    string outputCode = (string)mold["output"]!["code"]!;
    return new ItemStack(
      PatternItem(code ?? $"iiex:pattern-{type}", new JObject(), outputCode)
    );
  }

  /// <summary>A pattern item for <paramref name="type"/> pressed at each of <paramref name="stations"/>,
  /// every piece worth <paramref name="units"/> and one box of metal in a filling no file holds. Its casting jobs are
  /// filed under a code of its own for each mould.</summary>
  public ItemStack StationsPatternStack(
    string type,
    int units,
    (string Size, int Pieces)[] stations,
    float minPourTemp = 1300f,
    string? outputCode = null,
    string fill = "chain",
    string mould = "open",
    int share = 0,
    string? core = null,
    string? box = null
  ) {
    outputCode ??= $"iiex:cast-{type}";
    // A typed filling stands under its shape's name for the whole process: one box, one name.
    string boxName = box == null ? "" : $"-{(uint)box.GetHashCode():x8}";
    string coreJson = core == null ? "" : $$""", "core": "{{core}}" """;
    box ??= """{ "x1": 3, "y1": 1, "z1": 3, "x2": 13, "y2": 4, "z2": 13 }""";
    string stationJson = string.Join(
      ",",
      stations.Select(st =>
        $$"""{ "size": "{{st.Size}}", "shape": "iiex:casting/{{st.Size}}-filling-{{type}}-typed{{st.Pieces}}{{boxName}}", "pieces": {{st.Pieces}}, "fill": "{{fill}}", "mould": "{{mould}}", "share": {{share}}{{coreJson}}, "cavity": [{{string.Join(",", Enumerable.Repeat(box, st.Pieces))}}] }"""
      )
    );
    var attributes = JToken.Parse(
      $$"""
      {
        "mold": {
          "units": {{units}},
          "output": { "type": "item", "code": "{{outputCode}}" },
          "minPourTemp": {{minPourTemp}},
          "stations": [{{stationJson}}]
        }
      }
      """
    );
    TestFillings.Declare(attributes["mold"]!);
    JToken declared = attributes["mold"]!;
    string code =
      $"iiex:pattern-scene-{type}-{(uint)declared.ToString().GetHashCode():x8}";
    CastingTestJobs.PressOnce(code, declared);
    return new ItemStack(PatternItem(code, attributes, outputCode));
  }

  /// <summary>A pattern item registered under <paramref name="code"/> with <paramref name="outputCode"/> registered alongside.</summary>
  private Item PatternItem(string code, JToken attributes, string outputCode) {
    Item item =
      World.GetItem(new AssetLocation(code)) ?? World.RegisterItem(code);
    item.Attributes = new JsonObject(attributes);
    // Durability must be nonzero: imprint's DamageItem takes a 0-durability stack straight to the break path.
    item.Durability = 64;
    if (World.GetItem(new AssetLocation(outputCode)) == null)
      World.RegisterItem(outputCode);
    return item;
  }

  private static readonly Dictionary<string, JToken?> ShippedCores =
    CoreItemDefinitions
      .Definitions("iiex")
      .ToDictionary(d => $"iiex:{d.Code}", d => d.ToJson()["attributes"]);

  /// <summary>The item registered under <paramref name="code"/>, a core box or core carrying the attributes iiex ships it with.</summary>
  internal static Item ShippedItem(TestWorld world, string code) {
    Item item =
      world.GetItem(new AssetLocation(code)) ?? world.RegisterItem(code);
    if (ShippedCores.TryGetValue(code, out JToken? attributes))
      item.Attributes = attributes is null ? null : new JsonObject(attributes);
    return item;
  }

  /// <summary>A stack of one core item registered under <paramref name="code"/>.</summary>
  public ItemStack CoreStack(string code) => new(ShippedItem(World, code));

  /// <summary>A stack of the green moulding sand the cell is rammed with.</summary>
  public ItemStack SandStack() =>
    new(new Item { Code = new AssetLocation(Sand), ItemId = 901 });

  /// <summary>A pattern a casting job of <paramref name="station"/> names and builds no spec for.</summary>
  public ItemStack SpeclessPatternStack(string station = "iiex:smallflask") {
    string code = $"iiex:pattern-broken-{station.Split(':')[1]}";
    CastingTestJobs.PressUnbuilt(code, station);
    return new(new Item { Code = new AssetLocation(code), ItemId = 902 });
  }

  #endregion

  #region Driving it

  /// <summary>Puts <paramref name="held"/> in the player's active slot and right-clicks the cell.</summary>
  public bool Interact(ItemStack? held) {
    _errors.Clear();
    _errorParams = [];
    _hotbar.Itemstack = held;
    return Cell.OnInteract(Player);
  }

  /// <summary>Puts <paramref name="held"/> in the player's active slot and right-clicks the flask's block, the way the game routes a click to it.</summary>
  public bool Click(ItemStack? held) {
    _errors.Clear();
    _errorParams = [];
    _hotbar.Itemstack = held;
    return Cell.Block.OnBlockInteractStart(
      World.World,
      Player,
      new BlockSelection { Position = Cell.Pos.Copy() }
    );
  }

  /// <summary>Puts <paramref name="held"/> in the player's active slot and right-clicks the filler at <paramref name="clicked"/>, one cell east of the principal when null.</summary>
  public bool InteractFiller(ItemStack? held, BlockPos? clicked = null) {
    _errors.Clear();
    _hotbar.Itemstack = held;
    var target = (IFillerInteractionTarget)Cell.Block;
    return target.OnFillerInteractStart(
      World.World,
      Player,
      new BlockSelection { Position = Cell.Pos.Copy() },
      clicked ?? Cell.Pos.EastCopy()
    );
  }

  /// <summary>Right-clicks with an empty hand, the shake-out gesture.</summary>
  public bool InteractEmptyHanded() => Interact(null);

  /// <summary>One server tick of the cell: pull from the launder, then cool.</summary>
  public CastingCellScenes Tick() {
    ReflectionHelpers.Invoke(Cell, "OnServerTick", 1f);
    return this;
  }

  /// <summary>Feeds the impression from a canal cell holding <paramref name="metal"/>, <see cref="Metal"/> when null, at <paramref name="temp"/> until it is full.</summary>
  public CastingCellScenes PourUntilFull(float temp, string? metal = null) {
    metal ??= Metal;
    if (World.GetItem(new AssetLocation(metal)) == null)
      World.RegisterItem(metal, MetalMeltingPoint);
    BlockEntityMoltenCanal feed = FeedCanal();
    BEBehaviorMoltenCell cell = Cell.GetBehavior<BEBehaviorMoltenCell>()!;
    for (
      int tick = 0;
      tick < 400 && cell.CellAmount < cell.MaxUnitCapacity;
      tick++
    ) {
      feed.PushMetalRaw(
        feed.MaxUnitCapacity - feed.CellAmount,
        metal,
        temp,
        World.World
      );
      Tick();
    }
    return this;
  }

  /// <summary>Feeds <paramref name="units"/> of <see cref="Metal"/> at <paramref name="temp"/> through the launder and ticks until the canal has given all of it, short of full or not.</summary>
  public CastingCellScenes PourThroughLaunder(int units, float temp) {
    BlockEntityMoltenCanal feed = FeedCanal();
    int left = units;
    for (int tick = 0; tick < 400 && (left > 0 || feed.CellAmount > 0); tick++) {
      if (left > 0)
        left -= feed.PushMetalRaw(
          Math.Min(left, feed.MaxUnitCapacity - feed.CellAmount),
          Metal,
          temp,
          World.World
        );
      Tick();
    }
    return this;
  }

  /// <summary>Puts <paramref name="units"/> of <see cref="Metal"/> at <paramref name="temp"/> into the feed canal and runs one tick of the cell; with 0 units the tick only drains what the canal still holds.</summary>
  public CastingCellScenes FeedOneTick(int units, float temp) {
    BlockEntityMoltenCanal feed = FeedCanal();
    if (units > 0)
      feed.PushMetalRaw(units, Metal, temp, World.World);
    return Tick();
  }

  /// <summary>Pours <paramref name="units"/> of <see cref="Metal"/> at <paramref name="temp"/> straight into the cavity, short of full or not.</summary>
  public CastingCellScenes Pour(int units, float temp) {
    Cell.GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(units, Metal, temp, World.World);
    return this;
  }

  /// <summary>Lets the cast stand until it has hardened, jumping the calendar forward between ticks.</summary>
  public CastingCellScenes CoolToHardened() {
    Tick();
    World.AdvanceHours(200);
    return Tick();
  }

  /// <summary>Puts the feed canal on a molten network with a canal start one cell behind it, and returns the start.</summary>
  public BlockEntityMoltenCanalStart JoinMoltenRun() {
    World.RegisterNetwork("molten", s => new MoltenNetwork(s));
    BlockEntityMoltenCanal feed = FeedCanal();
    World.AddNode(feed.Pos, "molten");

    BlockPos pos = feed.Pos.AddCopy(Cell.LaunderFaces[0].Facing);
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanalStart()),
      "iiex:molten-canal-start-n",
      144,
      ("type", "start"),
      ("orientation", "n")
    );
    block.SetNetworkTypeForTest("start");
    block.ApplyOrientationForTest("n");
    var start = new BlockEntityMoltenCanalStart {
      Pos = pos.Copy(),
      Block = block,
    };
    World.Place(pos, block, start);
    World.AddNode(pos, "molten");
    World.Initialize(start);
    return start;
  }

  /// <summary>The canal cell on the launder face the cell drains, placed on first use.</summary>
  private BlockEntityMoltenCanal FeedCanal() => CanalAt(FeedSide.Left);

  /// <summary>The position of the cell a canal on the first launder face stands at: the face's own cell on the left, the cell beside it on the right.</summary>
  public BlockPos FaceCell(FeedSide side) {
    IReadOnlyList<LaunderFace> faces = BlockEntitySandStation.LaunderFacesOf(
      Cell.Block
    );
    LaunderFace face =
      side == FeedSide.Left ? faces[0] : faces.First(f => f.Side == side);
    return Cell
      .Pos.AddCopy(face.Offset.X, face.Offset.Y, face.Offset.Z)
      .Add(face.Facing);
  }

  /// <summary>A canal block placed at <paramref name="pos"/>.</summary>
  public BlockEntityMoltenCanal PlaceCanal(BlockPos pos) {
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:molten-canal-straight-ns",
      142,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    var canal = new BlockEntityMoltenCanal { Pos = pos.Copy(), Block = block };
    World.Place(pos, block, canal);
    World.Attach(canal);
    return canal;
  }

  /// <summary>The canal across the launder face at <paramref name="face"/> (its index in the cell's launder faces), placed on first use.</summary>
  public BlockEntityMoltenCanal CanalAtFace(int face) {
    if (face == 0)
      return FeedCanal();
    LaunderFace across = Cell.LaunderFaces[face];
    if (!_faceCanals.TryGetValue(face, out BlockEntityMoltenCanal? canal))
      _faceCanals[face] = canal = PlaceCanal(
        Cell.Pos.AddCopy(across.Offset.X, across.Offset.Y, across.Offset.Z)
          .Add(across.Facing)
      );
    return canal;
  }

  /// <summary>Puts <paramref name="units"/> of <see cref="Metal"/> at <paramref name="temp"/> into the canal across the launder face at <paramref name="face"/>, without a tick.</summary>
  public CastingCellScenes Feed(int face, int units, float temp) {
    CanalAtFace(face).PushMetalRaw(units, Metal, temp, World.World);
    return this;
  }

  /// <summary>The canal at the cell of <paramref name="side"/> of the first launder face, placed on first use.</summary>
  public BlockEntityMoltenCanal CanalAt(FeedSide side) =>
    side == FeedSide.Left
      ? _feed ??= PlaceCanal(FaceCell(side))
      : _feedRight ??= PlaceCanal(FaceCell(side));

  #endregion

  #region Wiring

  private IPlayer BuildPlayer() {
    var player = Substitute.For<IServerPlayer>();
    var inventory = Substitute.For<IPlayerInventoryManager>();
    inventory.ActiveHotbarSlot.Returns(_hotbar);
    player.InventoryManager.Returns(inventory);

    var data = Substitute.For<IWorldPlayerData>();
    data.CurrentGameMode.Returns(EnumGameMode.Survival);
    player.WorldData.Returns(data);

    var entity = Substitute.For<EntityPlayer>();
    entity.Pos.SetPos(At.X + 0.5, At.Y + 0.5, At.Z + 1.5);
    entity.SelectionBox = new Cuboidf(0, 0, 0, 0.6f, 1.8f, 0.6f);
    player.Entity.Returns(entity);

    player
      .When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => {
        _errors.Add(ci.ArgAt<string>(0));
        _errorParams = ci.ArgAt<object[]>(2);
      });

    return player;
  }

  #endregion
}
