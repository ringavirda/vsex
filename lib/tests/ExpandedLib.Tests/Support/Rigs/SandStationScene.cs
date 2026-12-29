using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExpandedLib.Tests.Casting;

/// <summary>A placed sand station on a hand-built block with a real <see cref="BEBehaviorMoltenCell"/>, a
/// player, a launder cell and captured error codes. Registers its stations into
/// <see cref="JobRegistry.Shared"/> and files its patterns' jobs; the owning test class resets both
/// registries.</summary>
internal sealed class SandStationScene {
  public const string Station = "test:boxflask";
  public const string OtherStation = "test:otherflask";
  public const string SandCode = "game:sand-granite";
  public const string Metal = "game:ingot-bronze";
  public const string PartCode = "test:cast-part";

  private const string Stations = """
    {
      "schema": 1,
      "stations": [
        { "code": "test:boxflask", "moulds": ["open", "closed"],
          "name": "test:station", "block": "test:flask", "surface": "exlib:casting/filling",
          "sand": { "base": "test:casting/base", "half": "test:casting/half", "item": "game:sand-*" } },
        { "code": "test:otherflask", "moulds": ["open"],
          "name": "test:station", "block": "test:flask", "surface": "exlib:casting/filling",
          "sand": { "base": "test:casting/base", "half": "test:casting/half", "item": "game:sand-*" } }
      ]
    }
    """;

  private static readonly BlockPos At = new(32, 8, 32, 0);

  private readonly DummySlot _hotbar = new();
  private readonly List<string> _errors = [];
  private readonly List<object[]> _errorArgs = [];
  private readonly Dictionary<(BlockFacing, Vec3i), LaunderCell> _launders = [];

  /// <summary>The launder cell's block entity: holds metal a station drains.</summary>
  public sealed class LaunderCell : BlockEntity, IMoltenCell {
    public int CellAmount { get; set; }
    public string CellMetalType { get; set; } = "";
    public float CellTemperature { get; set; }
    public int MaxUnitCapacity => 1000;
    public bool Sealed => false;
    public bool Solidified => false;
    public bool IsFlowSource => false;
    public bool AcceptsSubMinimumFlow => false;
    public bool Plated { get; set; }

    public bool IsPlatedAt(BlockFacing face) => Plated;

    public void EnsureMetalStack(IWorldAccessor world) { }

    public int PushMetalRaw(
      int amount,
      string metalType,
      float temperature,
      IWorldAccessor world
    ) => 0;

    public int DrainMetal(int amount) {
      int taken = Math.Min(amount, CellAmount);
      CellAmount -= taken;
      return taken;
    }

    public void UpdateThermal(IWorldAccessor world) { }
  }

  private SandStationScene(
    TestWorld world,
    BlockEntitySandStation station,
    BEBehaviorMoltenCell molten
  ) {
    World = world;
    Entity = station;
    Molten = molten;
    Player = BuildPlayer();
  }

  public TestWorld World { get; }

  public BlockEntitySandStation Entity { get; }

  public BEBehaviorMoltenCell Molten { get; }

  public IPlayer Player { get; }

  public string? LastError => _errors.Count == 0 ? null : _errors[^1];

  public object[]? LastErrorArgs =>
    _errorArgs.Count == 0 ? null : _errorArgs[^1];

  public ItemStack? Held => _hotbar.Itemstack;

  public IReadOnlyList<ItemStack> Harvested => World.Drops;

  public string ScrapCode =>
    MetalRegistry.SolidDropOf(new AssetLocation(Metal)).ToString();

  public static SandStationScene Build(
    string side = "n",
    SandStationLevel sand = SandStationLevel.Full,
    Func<BlockEntitySandStation>? make = null,
    string? cup = null,
    string? launderFaces = null,
    bool feedSides = false,
    int launderCourse = 0
  ) {
    JobRegistry.Shared.Clear();
    CastingTestData.Declare(JobRegistry.Shared, Stations);

    var world = new TestWorld();
    world.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        139
      )
    );
    var block = TestBlocks.Configure(
      new BlockSandStation(),
      "test:station-" + side,
      140,
      side == "" ? [] : [("side", side)]
    );
    block.Attributes = new JsonObject(
      JToken.Parse(
        $$"""{ "sandStation": { "station": "{{Station}}"{{(
          cup == null ? "" : $", \"cup\": {cup}"
        )}}{{(
          launderFaces == null ? "" : $", \"launderFaces\": {launderFaces}"
        )}}{{(feedSides ? ", \"feedSides\": true" : "")}}{{(
          launderCourse == 0 ? "" : $", \"launderCourse\": {launderCourse}"
        )}} } }"""
      )
    );
    BlockEntitySandStation be = make?.Invoke() ?? new BlockEntitySandStation();
    world.Place(At, block, be);
    world.Attach(be);

    var molten = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(molten);
    molten.ConfigureFromFiller(null, null, new JsonObject(JToken.Parse("{}")));

    ReflectionHelpers.SetField(be, "_sand", sand);
    world.RegisterItem(Metal, 950f);
    world.RegisterItem(
      MetalRegistry.SolidDropOf(new AssetLocation(Metal)).ToString()
    );
    return new SandStationScene(world, be, molten);
  }

  /// <summary>The <c>mold</c> of a pattern of <paramref name="type"/>, its typed fillings stood; no job is
  /// filed.</summary>
  public static JToken Mold(
    string type,
    int units = 100,
    int pieces = 1,
    float minPourTemp = 1000f,
    string mould = "open",
    int share = 0,
    string? cavityJson = null,
    string? core = null,
    float exposure = 0f,
    JArray? feeds = null,
    JObject? right = null,
    string[]? metals = null,
    params string[] stations
  ) {
    stations = stations.Length == 0 ? [Station] : stations;
    string cavity =
      cavityJson
      ?? string.Join(
        ",",
        Enumerable.Repeat(
          "{ \"x1\": 3, \"y1\": 1, \"z1\": 3, \"x2\": 13, \"y2\": 4, \"z2\": 13 }",
          pieces
        )
      );
    string stationJson = string.Join(
      ",",
      stations.Select(s =>
        $$"""{ "size": "{{s}}", "shape": "test:casting/{{type}}", "pieces": {{pieces}}, "mould": "{{mould}}", "share": {{share}}, "exposure": {{exposure}}{{(
          core == null ? "" : $", \"core\": \"{core}\""
        )}}, "cavity": [{{cavity}}] }"""
      )
    );
    var mold = JToken.Parse(
      $$"""
      {
        "units": {{units}},
        "output": { "type": "item", "code": "{{PartCode}}" },
        "minPourTemp": {{minPourTemp}},
        "stations": [{{stationJson}}]
      }
      """
    );
    foreach (JToken entry in mold["stations"]!) {
      if (feeds != null)
        entry["feeds"] = feeds.DeepClone();
      if (right != null)
        entry["right"] = right.DeepClone();
    }
    if (metals != null)
      mold["metals"] = new JArray(metals);
    return TestFillings.Declare(mold);
  }

  public ItemStack PatternStack(
    string type,
    int units = 100,
    int pieces = 1,
    float minPourTemp = 1000f,
    string mould = "open",
    int share = 0,
    string? cavityJson = null,
    string? core = null,
    float exposure = 0f,
    JArray? feeds = null,
    JObject? right = null,
    string[]? metals = null,
    params string[] stations
  ) {
    JToken mold = Mold(
      type,
      units,
      pieces,
      minPourTemp,
      mould,
      share,
      cavityJson,
      core,
      exposure,
      feeds,
      right,
      metals,
      stations
    );
    string code = $"test:pattern-{type}";
    Item item =
      World.GetItem(new AssetLocation(code)) ?? World.RegisterItem(code);
    CastingTestJobs.Press(code, mold);
    item.Durability = 64;
    if (World.GetItem(new AssetLocation(PartCode)) == null)
      World.RegisterItem(PartCode);
    return new ItemStack(item);
  }

  public ItemStack SandStack(string code = SandCode) =>
    new(World.GetItem(new AssetLocation(code)) ?? World.RegisterItem(code));

  public bool Interact(ItemStack? held) {
    _errors.Clear();
    _errorArgs.Clear();
    _hotbar.Itemstack = held;
    return Entity.OnInteract(Player);
  }

  public SandStationScene Tick() {
    ReflectionHelpers.Invoke(Entity, "OnServerTick", 1f);
    return this;
  }

  public SandStationScene Pour(int units, float temp, string metal = Metal) {
    if (metal != Metal) {
      World.RegisterItem(metal, 950f);
      World.RegisterItem(
        MetalRegistry.SolidDropOf(new AssetLocation(metal)).ToString()
      );
    }
    Molten.PushMetalRaw(units, metal, temp, World.World);
    return this;
  }

  /// <summary>Pours <paramref name="units"/> from a canal at the first launder face, ticking until it is drained or
  /// no more goes in.</summary>
  public SandStationScene Feed(int units, float temp) {
    LaunderCell launder = Launder(units, temp);
    int before;
    do {
      before = launder.CellAmount;
      Tick();
    } while (launder.CellAmount > 0 && launder.CellAmount < before);
    return this;
  }

  /// <summary>Empties <paramref name="units"/> from a ladle held over the middle of the station.</summary>
  public SandStationScene HandPour(int units, float temp) {
    Entity.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    var metal = new ItemStack(World.World.GetItem(new AssetLocation(Metal)));
    Entity.ReceiveLiquidMetal(metal, ref units, temp);
    Entity.OnPourOver();
    return this;
  }

  public SandStationScene CoolToHardened() {
    Tick();
    World.AdvanceHours(200);
    return Tick();
  }

  public LaunderCell Launder(
    int units,
    float temp,
    BlockFacing? face = null,
    Vec3i? cell = null
  ) {
    face ??= BlockFacing.SOUTH;
    cell ??= new Vec3i(0, 0, 0);
    if (!_launders.TryGetValue((face, cell), out LaunderCell? launder)) {
      BlockPos pos = Entity.Pos.AddCopy(cell.X, cell.Y, cell.Z).Add(face);
      var block = TestBlocks.Configure(new Block(), "test:launder", 150);
      launder = new LaunderCell();
      World.Place(pos, block, launder);
      World.Attach(launder);
      _launders[(face, cell)] = launder;
    }
    launder.CellAmount = units;
    launder.CellMetalType = Metal;
    launder.CellTemperature = temp;
    return launder;
  }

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
        _errorArgs.Add(ci.ArgAt<object[]>(2));
      });
    return player;
  }
}
